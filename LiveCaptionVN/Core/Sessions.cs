namespace LiveCaptionVN;

public abstract class CaptionSession
{
    public bool ReadbackRequested { get; set; }
    public virtual AzureSpeechSettings? SpeechSettings => null;
    public virtual bool IsConnecting => false;
    public virtual Task<string?> PrepareReadingAsync() => Task.FromResult<string?>("Phiên này không hỗ trợ loại tiếng đọc khỏi nguồn thu.");
    public event Action<CaptionUpdate>? Caption;
    public event Action<double>? Level;
    public event Action<string>? Info;
    public event Action<string>? Failed;
    protected void Emit(CaptionUpdate value) => Caption?.Invoke(value);
    protected void Meter(double value) => Level?.Invoke(value);
    protected void Describe(string value) => Info?.Invoke(value);
    protected void Fail(string value) => Failed?.Invoke(value);
    public abstract Task StartAsync();
    public virtual void RequestStop() { }
    public abstract Task StopAsync();
}

public sealed class MockSession : CaptionSession
{
    public override Task<string?> PrepareReadingAsync() => Task.FromResult<string?>(null); // No capture in mock mode.
    private CancellationTokenSource? cancellation;
    private Task? worker;
    public override Task StartAsync()
    {
        if (cancellation is not null) throw new UserMessageException("Phiên mô phỏng đang chạy.");
        cancellation = new CancellationTokenSource();
        Describe("Mô phỏng • không thu âm • nếu bật đọc, văn bản Việt được gửi tới Azure TTS");
        worker = RunAsync(cancellation.Token);
        return Task.CompletedTask;
    }

    private async Task RunAsync(CancellationToken token)
    {
        (string En, string Vi)[] examples = [
            ("Welcome to LiveCaptionVN.", "Chào mừng bạn đến với LiveCaptionVN."),
            ("We are learning how to build a desktop application.", "Chúng ta đang học cách xây dựng ứng dụng desktop."),
            ("The subtitles update while the speaker is talking.", "Phụ đề cập nhật khi người nói đang nói."),
            ("You can stop and start a new session at any time.", "Bạn có thể dừng và bắt đầu phiên mới bất cứ lúc nào.")
        ];
        try
        {
            for (int index = 0; ; index++)
            {
                var pair = examples[index % examples.Length];
                string id = $"mock-{index}";
                await Task.Delay(600, token);
                Emit(new(id, pair.En[..(pair.En.Length / 2)], pair.Vi[..(pair.Vi.Length / 2)], false));
                await Task.Delay(700, token);
                Emit(new(id, pair.En, pair.Vi, false));
                await Task.Delay(700, token);
                Emit(new(id, pair.En, pair.Vi, true));
                await Task.Delay(900, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    public override async Task StopAsync()
    {
        if (cancellation is null) return;
        cancellation.Cancel();
        if (worker is not null) await worker.ConfigureAwait(false);
        cancellation.Dispose(); cancellation = null; worker = null;
    }
}

public sealed class SystemAudioSession(bool useAzure) : CaptionSession
{
    private AzureSpeechSettings? speechSettings;
    public override AzureSpeechSettings? SpeechSettings => speechSettings;
    public override bool IsConnecting => useAzure && azure?.IsConnected != true;
    private LoopbackAudio? audio;
    private AzureTranslation? azure;
    private volatile bool stopping;
    private int failed;
    private string? initialReadingFailure;

    public static (string Key, string Region) ReadConfiguration() => AzureTranslation.ReadConfiguration();

    private void ReportFailure(string message)
    {
        if (!stopping && Interlocked.Exchange(ref failed, 1) == 0) Fail(message);
    }

    public override async Task StartAsync()
    {
        if (useAzure)
        {
            speechSettings = AzureSpeechSettings.Load();
            azure = new AzureTranslation(speechSettings);
            azure.Caption += Emit;
            azure.Failed += ReportFailure;
            await azure.StartAsync().ConfigureAwait(false);
        }
        if (Volatile.Read(ref failed) != 0) throw new UserMessageException("Azure không mở được phiên. Kiểm tra cấu hình và kết nối.");
        if (ReadbackRequested) initialReadingFailure = await StartProtectedAudioAsync().ConfigureAwait(false);
        else await StartAudioAsync(false).ConfigureAwait(false);
    }

    private async Task StartAudioAsync(bool excludeOwnProcess)
    {
        audio = new LoopbackAudio();
        audio.Level += Meter;
        audio.Failed += ReportFailure;
        audio.Pcm += WritePcm;
        string device = await audio.StartAsync(excludeOwnProcess).ConfigureAwait(false);
        Describe($"{device} → PCM 16-bit • mono • 16 kHz" + (useAzure ? " • đang gửi âm thanh tới Azure" : " • chỉ kiểm tra tại máy"));
    }

    public override async Task<string?> PrepareReadingAsync()
    {
        if (initialReadingFailure is not null)
        {
            string reason = initialReadingFailure;
            initialReadingFailure = null; // A later explicit toggle can retry isolation.
            return reason;
        }
        if (audio?.ExcludesOwnProcess == true) return null;
        if (stopping || audio is null) return "Phiên thu âm đã dừng.";
        await StopAudioAsync().ConfigureAwait(false);
        return await StartProtectedAudioAsync().ConfigureAwait(false);
    }

    private async Task<string?> StartProtectedAudioAsync()
    {
        try
        {
            await StartAudioAsync(true).ConfigureAwait(false);
            return null;
        }
        catch (Exception ex)
        {
            await StopAudioAsync().ConfigureAwait(false);
            string reason = ex is UserMessageException ? ex.Message : $"Windows không thiết lập được process loopback (0x{ex.HResult:X8}).";
            try { await StartAudioAsync(false).ConfigureAwait(false); }
            catch { ReportFailure("Không thể khôi phục nguồn thu âm thanh. Kiểm tra thiết bị rồi Bắt đầu lại."); }
            return "Đọc tự động không khả dụng: " + reason + " Tiếp tục hiển thị phụ đề, không phát giọng đọc.";
        }
    }

    private async Task StopAudioAsync()
    {
        if (audio is null) return;
        audio.Level -= Meter;
        audio.Failed -= ReportFailure;
        try { await audio.StopAsync().ConfigureAwait(false); }
        finally { audio.Pcm -= WritePcm; audio = null; }
    }

    private void WritePcm(byte[] bytes) => azure?.Write(bytes);

    public override async Task StopAsync()
    {
        stopping = true;
        try
        {
            await StopAudioAsync().ConfigureAwait(false);
        }
        finally
        {
            // No writes can race Close or Dispose after the producer has joined.
            if (azure is not null)
            {
                azure.Caption -= Emit;
                azure.Failed -= ReportFailure;
                try { await azure.StopAsync().ConfigureAwait(false); }
                finally { azure = null; speechSettings = null; }
            }
        }
    }
}

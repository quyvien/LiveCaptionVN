namespace LiveCaptionVN;

public abstract class CaptionSession
{
    public virtual bool IsConnecting => false;
    public event Action<CaptionUpdate>? Caption;
    public event Action<double>? Level;
    public event Action<string>? Info;
    public event Action<string>? Failed;
    protected void Emit(CaptionUpdate value) => Caption?.Invoke(value);
    protected void Meter(double value) => Level?.Invoke(value);
    protected void Describe(string value) => Info?.Invoke(value);
    protected void Fail(string value) => Failed?.Invoke(value);
    public abstract Task StartAsync();
    public abstract Task StopAsync();
}

public sealed class MockSession : CaptionSession
{
    private CancellationTokenSource? cancellation;
    private Task? worker;
    public override Task StartAsync()
    {
        if (cancellation is not null) throw new UserMessageException("Phiên mô phỏng đang chạy.");
        cancellation = new CancellationTokenSource();
        Describe("Mô phỏng • không thu âm • không gửi dữ liệu ra mạng");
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
    public override bool IsConnecting => useAzure && azure?.IsConnected != true;
    private LoopbackAudio? audio;
    private AzureTranslation? azure;
    private volatile bool stopping;
    private int failed;

    public static (string Key, string Region) ReadConfiguration() => AzureTranslation.ReadConfiguration();

    private void ReportFailure(string message)
    {
        if (!stopping && Interlocked.Exchange(ref failed, 1) == 0) Fail(message);
    }

    public override async Task StartAsync()
    {
        if (useAzure)
        {
            azure = new AzureTranslation();
            azure.Caption += Emit;
            azure.Failed += ReportFailure;
            await azure.StartAsync().ConfigureAwait(false);
        }
        if (Volatile.Read(ref failed) != 0) throw new UserMessageException("Azure không mở được phiên. Kiểm tra cấu hình và kết nối.");
        audio = new LoopbackAudio();
        audio.Level += Meter;
        audio.Failed += ReportFailure;
        audio.Pcm += WritePcm;
        string device = audio.Start();
        Describe($"{device} → PCM 16-bit • mono • 16 kHz" + (useAzure ? " • đang gửi âm thanh tới Azure" : " • chỉ kiểm tra tại máy"));
    }

    private void WritePcm(byte[] bytes) => azure?.Write(bytes);

    public override async Task StopAsync()
    {
        stopping = true;
        try
        {
            if (audio is not null)
            {
                audio.Level -= Meter;
                audio.Failed -= ReportFailure;
                // Keep the PCM consumer attached until its producer has stopped.
                try { await audio.StopAsync().ConfigureAwait(false); }
                finally { audio.Pcm -= WritePcm; audio = null; }
            }
        }
        finally
        {
            // No writes can race Close or Dispose after the producer has joined.
            if (azure is not null)
            {
                azure.Caption -= Emit;
                azure.Failed -= ReportFailure;
                try { await azure.StopAsync().ConfigureAwait(false); }
                finally { azure = null; }
            }
        }
    }
}

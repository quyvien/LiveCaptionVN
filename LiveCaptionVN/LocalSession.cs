using System.Threading.Channels;

namespace LiveCaptionVN;

public sealed class LocalSession(LocalModels? configuredModels = null) : CaptionSession
{
    private readonly LocalModels models = configuredModels ?? LocalModels.Discover();
    private readonly CancellationTokenSource cancellation = new();
    private readonly LocalSegmenter segmenter = new();
    private readonly LocalSpeechEngine speech = new();
    private readonly Channel<float[]> chunks = Channel.CreateBounded<float[]>(new BoundedChannelOptions(2)
    {
        SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.DropOldest
    });
    private LoopbackAudio? audio;
    private LocalWorker? worker;
    private Task? inference;
    private int stopRequested;
    private int failed;
    private bool disposed;
    private string? initialIsolationFailure;
    public LocalWorker Worker => worker ?? throw new UserMessageException("Model trên máy chưa sẵn sàng.");
    public override async Task StartAsync()
    {
        models.Validate();
        Describe("Đang nạp Whisper, NLLB-200 và Piper trên CPU; không cần khóa API…");
        speech.Load(models);
        cancellation.Token.ThrowIfCancellationRequested();
        worker = new LocalWorker(models);
        await worker.StartAsync(cancellation.Token).ConfigureAwait(false);
        cancellation.Token.ThrowIfCancellationRequested();
        segmenter.Segment += OnSegment;
        inference = Task.Run(ProcessChunksAsync);
        if (ReadbackRequested) initialIsolationFailure = await StartProtectedAudioAsync().ConfigureAwait(false);
        else await StartAudioAsync(false).ConfigureAwait(false);
    }
    private void OnSegment(float[] samples) => chunks.Writer.TryWrite(samples);
    private async Task ProcessChunksAsync()
    {
        var token = cancellation.Token;
        int index = 0;
        try
        {
            await foreach (var samples in chunks.Reader.ReadAllAsync(token).ConfigureAwait(false))
            {
                string english = await speech.TranscribeAsync(samples, token).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(english)) continue;
                string id = "local-" + index++;
                Emit(new(id, english, "", false));
                using var translated = await Worker.RequestAsync("translate", english, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                string vietnamese = translated.RootElement.GetProperty("text").GetString() ?? "";
                Emit(new(id, english, vietnamese, true));
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested) ReportFailure(ex is UserMessageException ? ex.Message : "Whisper/NLLB trên máy gặp lỗi. Kiểm tra runtime và model rồi Bắt đầu lại.");
        }
    }
    private void ReportFailure(string message)
    {
        if (Volatile.Read(ref stopRequested) == 0 && Interlocked.Exchange(ref failed, 1) == 0) Fail(message);
    }
    private async Task StartAudioAsync(bool exclude)
    {
        cancellation.Token.ThrowIfCancellationRequested();
        audio = new LoopbackAudio();
        audio.Level += Meter; audio.Failed += ReportFailure; audio.Pcm += OnPcm;
        string source = await audio.StartAsync(exclude).ConfigureAwait(false);
        Describe(source + " • Whisper base.en → NLLB eng_Latn/vie_Latn → Piper • trên máy");
    }
    private void OnPcm(byte[] pcm) { if (Volatile.Read(ref stopRequested) == 0) segmenter.Accept(pcm); }
    private async Task StopAudioAsync()
    {
        if (audio is null) return;
        audio.Level -= Meter; audio.Failed -= ReportFailure;
        try { await audio.StopAsync().ConfigureAwait(false); }
        finally { audio.Pcm -= OnPcm; audio = null; }
    }
    private async Task<string?> StartProtectedAudioAsync()
    {
        try { await StartAudioAsync(true).ConfigureAwait(false); return null; }
        catch (Exception ex) when (!cancellation.IsCancellationRequested)
        {
            await StopAudioAsync().ConfigureAwait(false);
            string reason = ex is UserMessageException ? ex.Message : $"Windows không mở được process loopback (0x{ex.HResult:X8}).";
            await StartAudioAsync(false).ConfigureAwait(false);
            return "Không bật đọc trên máy: " + reason + " Giữ phụ đề; không phát Piper để tránh thu lại tiếng đọc.";
        }
    }
    public override async Task<string?> PrepareReadingAsync()
    {
        if (initialIsolationFailure is not null)
        {
            string reason = initialIsolationFailure; initialIsolationFailure = null; return reason;
        }
        if (audio?.ExcludesOwnProcess == true) return null;
        if (audio is null || cancellation.IsCancellationRequested) return "Phiên trên máy đã dừng.";
        await StopAudioAsync().ConfigureAwait(false);
        return await StartProtectedAudioAsync().ConfigureAwait(false);
    }
    public override void RequestStop()
    {
        if (Interlocked.Exchange(ref stopRequested, 1) != 0) return;
        cancellation.Cancel(); chunks.Writer.TryComplete(); worker?.Abort();
    }
    public override async Task StopAsync()
    {
        RequestStop();
        try { await StopAudioAsync().ConfigureAwait(false); }
        finally
        {
            if (inference is not null) await inference.ConfigureAwait(false);
            segmenter.Segment -= OnSegment; segmenter.Clear();
            await speech.DisposeAsync().ConfigureAwait(false);
            if (worker is not null) { await worker.DisposeAsync().ConfigureAwait(false); worker = null; }
            if (!disposed) { cancellation.Dispose(); disposed = true; }
        }
    }
}

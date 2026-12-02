using System.Threading.Channels;

namespace LiveCaptionVN;

public sealed class LocalSession(LocalModels? configuredModels = null, string? sourceLanguage = null) : CaptionSession
{
    private readonly LocalModels models = configuredModels ?? LocalModels.Discover();
    private readonly string language = sourceLanguage ?? SourceLanguages.Selected;
    private readonly CancellationTokenSource cancellation = new();
    private readonly LocalSegmenter segmenter = new();
    private readonly LocalSpeechEngine speech = new();
    private sealed record LocalChunk(string Id, float[] Samples);
    private int segmentIndex;
    private readonly Channel<LocalChunk> chunks = Channel.CreateBounded<LocalChunk>(new BoundedChannelOptions(2)
    {
        SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.DropOldest
    }, dropped => Diagnostics.Mark("asr_dropped_before_recognition", dropped.Id));
    private LoopbackAudio? audio;
    private LocalWorker? worker;
    private LocalWorker? piper;
    private Task? piperReady;
    private Task? inference;
    private int stopRequested;
    private int failed;
    private bool disposed;
    private string? initialIsolationFailure;
    private bool firstPcm;
    public override async Task StartAsync()
    {
        models.Validate();
        Describe((LocalSpeechEngine.NeedsMultilingual(language) ? "Đang nạp Whisper đa ngôn ngữ" : "Đang nạp Whisper") + " và NLLB-200 trên CPU; không cần khóa API…");
        var translation = worker = new LocalWorker(models, LocalWorkerMode.LiveTranslation);
        await Task.WhenAll(Task.Run(() => speech.Load(models, language), cancellation.Token), translation.StartAsync(cancellation.Token)).ConfigureAwait(false);
        cancellation.Token.ThrowIfCancellationRequested();
        segmenter.Segment += OnSegment;
        inference = Task.Run(() => ProcessChunksAsync(translation));
        if (ReadbackRequested) initialIsolationFailure = await StartProtectedAudioAsync().ConfigureAwait(false);
        else await StartAudioAsync(false).ConfigureAwait(false);
    }
    internal PiperReadbackAudio GetPiperAudio()
    {
        if (piper is null)
        {
            piper = new LocalWorker(models, LocalWorkerMode.Piper);
            piperReady = piper.StartAsync(cancellation.Token);
        }
        return new(piper, piperReady!);
    }
    private void OnSegment(float[] samples)
    {
        string id = "local-" + Interlocked.Increment(ref segmentIndex);
        Diagnostics.Mark("asr_segment", id, new { samples = samples.Length });
        chunks.Writer.TryWrite(new(id, samples));
    }
    private async Task ProcessChunksAsync(LocalWorker translation)
    {
        using var pipeline = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token);
        var token = pipeline.Token;
        var recognized = Channel.CreateBounded<(string Id, Transcript Heard)>(new BoundedChannelOptions(1)
        {
            SingleReader = true, SingleWriter = true
        });
        var recognition = RecognizeAsync();
        try
        {
            await foreach (var (id, heard) in recognized.Reader.ReadAllAsync(token).ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                string english = heard.Text;
                Emit(new(id, english, "", false));
                // Auto-detection can hear Vietnamese (nothing to translate) or a language outside the list.
                if (SourceLanguages.IsVietnamese(heard.Language)) { Emit(new(id, english, english, true)); continue; }
                // Guess from the text only when Whisper named no language: a language it did name stays unsupported.
                var source = heard.Language is null ? SourceLanguages.Guess(english) : SourceLanguages.Find(heard.Language);
                if (source is null)
                {
                    Emit(new(id, english, $"(Chưa hỗ trợ dịch ngôn ngữ “{heard.Language}”.)", true));
                    continue;
                }
                Diagnostics.Mark("translation_request", id);
                using var translated = await translation.RequestAsync("translate", english, token, source: source.Nllb).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                string vietnamese = translated.RootElement.GetProperty("text").GetString() ?? "";
                Diagnostics.Mark("translation_ready", id);
                Emit(new(id, english, vietnamese, true));
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested) ReportFailure(ex is UserMessageException ? ex.Message : "Whisper/NLLB trên máy gặp lỗi. Kiểm tra runtime và model rồi Bắt đầu lại.");
        }
        finally
        {
            pipeline.Cancel();
            await recognition.ConfigureAwait(false);
        }

        async Task RecognizeAsync()
        {
            try
            {
                await foreach (var chunk in chunks.Reader.ReadAllAsync(token).ConfigureAwait(false))
                {
                    token.ThrowIfCancellationRequested();
                    Diagnostics.Mark("asr_request", chunk.Id);
                    var heard = await speech.TranscribeAsync(chunk.Samples, token).ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(heard.Text)) continue;
                    Diagnostics.Mark("asr_final", chunk.Id);
                    await recognized.Writer.WriteAsync((chunk.Id, heard), token).ConfigureAwait(false);
                }
                recognized.Writer.TryComplete();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { recognized.Writer.TryComplete(); }
            catch (Exception ex) { recognized.Writer.TryComplete(ex); }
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
        var chosen = SourceLanguages.Find(language);
        Describe(source + (chosen?.IsEnglish == true ? " • Whisper base.en → NLLB eng_Latn/vie_Latn"
            : $" • Whisper small ({chosen?.Name ?? SourceLanguages.AutoName}) → NLLB → vie_Latn") + " • trên máy");
    }
    private void OnPcm(byte[] pcm) { if (!firstPcm) { firstPcm = true; Diagnostics.Mark("pcm_first"); } if (Volatile.Read(ref stopRequested) == 0) segmenter.Accept(pcm); }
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
            return "Không bật đọc trên máy: " + reason + " Giữ phụ đề; không phát giọng để tránh thu lại tiếng đọc.";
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
        cancellation.Cancel(); chunks.Writer.TryComplete(); worker?.Abort(); piper?.Abort();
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
            if (piper is not null)
            {
                try { await piperReady!.ConfigureAwait(false); }
                catch { /* Startup failures surface when requesting audio. */ }
                await piper.DisposeAsync().ConfigureAwait(false);
                piper = null;
            }
            if (!disposed) { cancellation.Dispose(); disposed = true; }
        }
    }
}

namespace LiveCaptionVN;

internal sealed class YouTubeLocalBackend(LocalModels models) : ITempoReadbackAudio, IAsyncDisposable
{
    private readonly LocalWorker translation = new(models, "translate");
    private readonly VieNeuReadbackAudio speech = new(models);
    private readonly CancellationTokenSource lifetime = new();
    private Task? translationReady;
    // OPUS-MT only knows English; captions in other languages go to NLLB-200 from the live pack, started on first use.
    private LocalWorker? multilingual;
    private Task? multilingualReady;

    public async Task WarmUpAsync(bool reading)
    {
        translationReady ??= translation.StartAsync(lifetime.Token);
        await Task.WhenAll(translationReady, reading ? speech.WarmUpAsync() : Task.CompletedTask).ConfigureAwait(false);
    }

    public async Task<string> TranslateAsync(SubtitleCue cue, CancellationToken token)
    {
        var source = SourceLanguages.Resolve(cue.Language, cue.English);
        if (!source.IsEnglish) return await TranslateOtherAsync(cue, source, token).ConfigureAwait(false);
        translationReady ??= translation.StartAsync(lifetime.Token);
        await translationReady.WaitAsync(token).ConfigureAwait(false);
        using var response = await translation.RequestAsync("translate", cue.English, token).ConfigureAwait(false);
        return response.RootElement.GetProperty("text").GetString() is { Length: > 0 } text
            ? text : throw new UserMessageException("OPUS-MT trả về bản dịch trống.");
    }

    private async Task<string> TranslateOtherAsync(SubtitleCue cue, SourceLanguage source, CancellationToken token)
    {
        if (multilingual is null)
        {
            if (!models.HasLivePack)
                throw new UserMessageException($"Dịch phụ đề {source.Phrase} trên máy cần mô hình NLLB-200 của gói Nghe trực tiếp. Mở trang Nghe trực tiếp và bấm “Tải và cài đặt”.");
            multilingual = new LocalWorker(models, LocalWorkerMode.LiveTranslation);
            multilingualReady = multilingual.StartAsync(lifetime.Token);
        }
        await multilingualReady!.WaitAsync(token).ConfigureAwait(false);
        using var response = await multilingual.RequestAsync("translate", cue.English, token, source: source.Nllb).ConfigureAwait(false);
        return response.RootElement.GetProperty("text").GetString() is { Length: > 0 } text
            ? text : throw new UserMessageException("NLLB-200 trả về bản dịch trống.");
    }

    public Task<byte[]> SynthesizeAsync(string text, string voice, CancellationToken token)
        => speech.SynthesizeAsync(text, voice, token);

    public Task PlayAsync(byte[] audio, CancellationToken token) => speech.PlayAsync(audio, token);
    public Task PlayAsync(byte[] audio, double tempo, CancellationToken token) => speech.PlayAsync(audio, tempo, token);

    public void Abort() { lifetime.Cancel(); translation.Abort(); multilingual?.Abort(); speech.Abort(); }

    public async ValueTask DisposeAsync()
    {
        Abort();
        foreach (var ready in new[] { translationReady, multilingualReady })
            if (ready is not null)
                try { await ready.ConfigureAwait(false); } catch { /* Startup errors are reported to the caller. */ }
        await translation.DisposeAsync();
        if (multilingual is not null) await multilingual.DisposeAsync();
        await speech.DisposeAsync();
        lifetime.Dispose();
    }
}

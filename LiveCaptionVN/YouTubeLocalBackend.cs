namespace LiveCaptionVN;

internal sealed class YouTubeLocalBackend(LocalModels models) : ITempoReadbackAudio, IAsyncDisposable
{
    private readonly LocalWorker translation = new(models, "translate");
    private readonly VieNeuReadbackAudio speech = new(models);
    private readonly CancellationTokenSource lifetime = new();
    private Task? translationReady;

    public async Task WarmUpAsync(bool reading)
    {
        translationReady ??= translation.StartAsync(lifetime.Token);
        await Task.WhenAll(translationReady, reading ? speech.WarmUpAsync() : Task.CompletedTask).ConfigureAwait(false);
    }

    public async Task<string> TranslateAsync(SubtitleCue cue, CancellationToken token)
    {
        translationReady ??= translation.StartAsync(lifetime.Token);
        await translationReady.WaitAsync(token).ConfigureAwait(false);
        using var response = await translation.RequestAsync("translate", cue.English, token).ConfigureAwait(false);
        return response.RootElement.GetProperty("text").GetString() is { Length: > 0 } text
            ? text : throw new UserMessageException("OPUS-MT trả về bản dịch trống.");
    }

    public Task<byte[]> SynthesizeAsync(string text, string voice, CancellationToken token)
        => speech.SynthesizeAsync(text, voice, token);

    public Task PlayAsync(byte[] audio, CancellationToken token) => speech.PlayAsync(audio, token);
    public Task PlayAsync(byte[] audio, double tempo, CancellationToken token) => speech.PlayAsync(audio, tempo, token);

    public void Abort() { lifetime.Cancel(); translation.Abort(); speech.Abort(); }

    public async ValueTask DisposeAsync()
    {
        Abort();
        if (translationReady is not null)
            try { await translationReady.ConfigureAwait(false); } catch { /* Startup errors are reported to the caller. */ }
        await translation.DisposeAsync();
        await speech.DisposeAsync();
        lifetime.Dispose();
    }
}

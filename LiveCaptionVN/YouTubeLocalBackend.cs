namespace LiveCaptionVN;

internal sealed class YouTubeLocalBackend(LocalModels models) : IReadbackAudio, IAsyncDisposable
{
    private readonly LocalWorker translation = new(models, "translate");
    private readonly LocalWorker speech = new(models, "synthesize");
    private readonly CancellationTokenSource lifetime = new();
    private Task? translationReady, speechReady;

    public async Task WarmUpAsync(bool reading)
    {
        translationReady ??= translation.StartAsync(lifetime.Token);
        if (reading) speechReady ??= speech.StartAsync(lifetime.Token);
        await Task.WhenAll(translationReady, speechReady ?? Task.CompletedTask).ConfigureAwait(false);
    }

    public async Task<string> TranslateAsync(SubtitleCue cue, CancellationToken token)
    {
        translationReady ??= translation.StartAsync(lifetime.Token);
        await translationReady.WaitAsync(token).ConfigureAwait(false);
        using var response = await translation.RequestAsync("translate", cue.English, token).ConfigureAwait(false);
        return response.RootElement.GetProperty("text").GetString() is { Length: > 0 } text
            ? text : throw new UserMessageException("OPUS-MT trả về bản dịch trống.");
    }

    public async Task<byte[]> SynthesizeAsync(string text, string voice, CancellationToken token)
    {
        speechReady ??= speech.StartAsync(lifetime.Token);
        await speechReady.WaitAsync(token).ConfigureAwait(false);
        using var response = await speech.RequestAsync("synthesize", text, token).ConfigureAwait(false);
        return response.RootElement.GetProperty("wav").GetBytesFromBase64();
    }

    public Task PlayAsync(byte[] audio, CancellationToken token) => MemoryAudioPlayer.PlayWaveAsync(audio, token);

    public void Abort() { lifetime.Cancel(); translation.Abort(); speech.Abort(); }

    public async ValueTask DisposeAsync()
    {
        Abort();
        foreach (var startup in new[] { translationReady, speechReady })
            if (startup is not null)
                try { await startup.ConfigureAwait(false); } catch { /* Startup errors are reported to the caller. */ }
        await translation.DisposeAsync();
        await speech.DisposeAsync();
        lifetime.Dispose();
    }
}

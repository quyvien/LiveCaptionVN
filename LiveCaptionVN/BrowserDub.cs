namespace LiveCaptionVN;

// Called on the window dispatcher. Translation and speech have separate bounded queues.
internal sealed class BrowserDub(
    Func<SubtitleCue, CancellationToken, Task<string>> translate, IReadbackAudio audio,
    Action<CaptionUpdate> caption, Action<string, string> progress, Action<string> error, Func<string> voice)
{
    private readonly Queue<(SubtitleCue Cue, DateTimeOffset Received)> pending = [];
    private CancellationTokenSource epoch = new();
    private SpeechReadback? speech;
    private Task translation = Task.CompletedTask, speechStopped = Task.CompletedTask;
    private bool play, read;
    private long playbackRevision;

    public void Add(SubtitleCue cue, DateTimeOffset received)
    {
        if (pending.Count >= 8)
            Diagnostics.Mark("youtube_translation_dropped", pending.Dequeue().Cue.Id);
        pending.Enqueue((cue, received));
        Pump();
    }

    public void SetPlayback(bool playing, bool reading)
    {
        if (play != playing || read != reading) playbackRevision++;
        play = playing;
        read = reading;
        if (!play || !read) StopSpeech();
    }

    public void Reset()
    {
        while (pending.TryDequeue(out var item))
            Diagnostics.Mark("youtube_translation_canceled", item.Cue.Id);
        epoch.Cancel();
        epoch.Dispose();
        epoch = new();
        StopSpeech();
    }

    public async Task StopAsync()
    {
        Reset();
        epoch.Dispose();
        await Task.WhenAll(translation, speechStopped);
    }

    private void StopSpeech()
    {
        if (speech is null) return;
        speechStopped = speech.StopAsync();
        speech = null;
    }

    private void Pump()
    {
        if (translation.IsCompleted) translation = TranslateAsync(epoch.Token);
    }

    private async Task TranslateAsync(CancellationToken token)
    {
        // Yield before callbacks so the processing task is assigned even with synchronous backends.
        await Task.Yield();
        try
        {
            while (!token.IsCancellationRequested && pending.TryDequeue(out var item))
            {
                try
                {
                    long revision = playbackRevision;
                    Diagnostics.Mark("youtube_translate_request", item.Cue.Id, new { item.Cue.Start, item.Cue.End });
                    string vi = await translate(item.Cue, token);
                    if (token.IsCancellationRequested) return;
                    Diagnostics.Mark("youtube_translation_final", item.Cue.Id,
                        Diagnostics.CaptureYouTube ? new { vietnamese = vi } : null);
                    var update = new CaptionUpdate(item.Cue.Id, item.Cue.English, vi, true);
                    caption(update);
                    Diagnostics.Mark("youtube_caption_assigned", item.Cue.Id);
                    if (!play || !read || revision != playbackRevision)
                    {
                        progress(item.Cue.Id, "Bỏ đọc • tạm dừng hoặc đã tắt giọng");
                        Diagnostics.Mark("youtube_read_dropped", item.Cue.Id);
                        continue;
                    }
                    await speechStopped;
                    if (token.IsCancellationRequested || !play || !read || revision != playbackRevision) continue;
                    if (speech is null)
                    {
                        var current = new SpeechReadback(audio, clock: () => DateTimeOffset.UtcNow, traceYouTube: true);
                        current.Progress += (id, text) =>
                        {
                            if (text.StartsWith("Bỏ đọc", StringComparison.Ordinal))
                                Diagnostics.Mark("youtube_read_dropped", id);
                            if (!token.IsCancellationRequested) progress(id, text);
                        };
                        current.Status += text => { if (current.IsFaulted && !token.IsCancellationRequested) error(text); };
                        current.Start();
                        speech = current;
                    }
                    if (!speech.Enqueue(update, voice(), item.Received))
                    {
                        progress(item.Cue.Id, "Bỏ đọc • giọng đọc đang lỗi");
                        Diagnostics.Mark("youtube_read_dropped", item.Cue.Id);
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                catch (Exception ex)
                {
                    if (!token.IsCancellationRequested)
                        error(ex is UserMessageException ? ex.Message : "OPUS-MT trả về dữ liệu không hợp lệ.");
                }
            }
        }
        finally
        {
            // A reset can enqueue captions for the new position while the worker drains an old request.
            if (token.IsCancellationRequested && pending.Count > 0)
                translation = TranslateAsync(epoch.Token);
        }
    }
}

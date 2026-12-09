namespace LiveCaptionVN;

// Called on the window dispatcher. Translation and speech have separate bounded queues.
internal sealed class BrowserDub(
    Func<SubtitleCue, CancellationToken, Task<string>> translate, IReadbackAudio audio,
    Action<CaptionUpdate> caption, Action<string, string> progress, Action<string> error, Func<SubtitleCue, string> voice)
{
    private readonly Queue<(SubtitleCue Cue, DateTimeOffset Received)> pending = [];
    private sealed class Segment(string englishText)
    {
        public string English { get; } = englishText;
        public bool Started, Replaced;
    }
    private readonly object playbackGate = new();
    private readonly Dictionary<string, Segment> segments = [];
    private CancellationTokenSource epoch = new();
    private SpeechReadback? speech;
    private Task translation = Task.CompletedTask, speechStopped = Task.CompletedTask;
    private bool play, read;
    private long playbackRevision;

    public void Add(SubtitleCue cue, DateTimeOffset received, string? continues = null)
    {
        lock (playbackGate)
        {
            if (continues is not null && segments.TryGetValue(continues, out var prefix) && !prefix.Started)
            {
                prefix.Replaced = true;
                cue = cue with { English = prefix.English + " " + cue.English };
            }
            segments.Add(cue.Id, new(cue.English));
        }
        if (pending.Count >= 8)
            Diagnostics.Mark("youtube_translation_dropped", pending.Dequeue().Cue.Id);
        pending.Enqueue((cue, received));
        Pump();
    }

    private bool TryStartPlayback(string id)
    {
        lock (playbackGate)
        {
            if (!segments.TryGetValue(id, out var segment) || segment.Replaced || segment.Started) return false;
            segment.Started = true;
            return true;
        }
    }

    private bool IsReplaced(string id)
    {
        lock (playbackGate) return !segments.TryGetValue(id, out var segment) || segment.Replaced;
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
        lock (playbackGate) segments.Clear();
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
                    if (IsReplaced(item.Cue.Id)) continue;
                    long revision = playbackRevision;
                    Diagnostics.Mark("youtube_translate_request", item.Cue.Id, new { item.Cue.Start, item.Cue.End,
                        english = Diagnostics.CaptureYouTube ? item.Cue.English : null });
                    string vi = await translate(item.Cue, token);
                    if (token.IsCancellationRequested) return;
                    if (IsReplaced(item.Cue.Id)) continue;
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
                        var current = new SpeechReadback(audio, clock: () => DateTimeOffset.UtcNow, traceYouTube: true,
                            localTempo: () => 0, beforePlayback: TryStartPlayback, beforeSynthesis: id => !IsReplaced(id));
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
                    if (!speech.Enqueue(update, voice(item.Cue), item.Received))
                    {
                        progress(item.Cue.Id, "Bỏ đọc • giọng đọc đang lỗi");
                        Diagnostics.Mark("youtube_read_dropped", item.Cue.Id);
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                catch (Exception ex)
                {
                    if (!token.IsCancellationRequested)
                        error(ex is UserMessageException ? ex.Message : "Bộ dịch trên máy trả về dữ liệu không hợp lệ.");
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

using System.Collections.Concurrent;

namespace LiveCaptionVN;

// The host calls Tick on the UI dispatcher using the actual media clock.
// Preparation is bounded, sequential and independent of playback; no wall-clock schedule.
public sealed class VideoDubEngine(IVideoPreparation backend) : IAsyncDisposable
{
    private IReadOnlyList<SubtitleCue> cues = [];
    private readonly ConcurrentDictionary<string, PreparedCue> prepared = new();
    private readonly HashSet<string> attempted = [];
    private readonly HashSet<string> announced = [];
    private readonly HashSet<string> errors = [];
    private readonly ConcurrentDictionary<string, string> preparationErrors = new();
    // Text-only translations for the whole source, kept across seeks; audio stays in the small window.
    private readonly ConcurrentDictionary<string, string> translations = new();
    private readonly ConcurrentDictionary<string, bool> translationErrors = new();
    private CancellationTokenSource lifetime = new(), epoch = new(), playback = new();
    private Task prepareTask = Task.CompletedTask, translateTask = Task.CompletedTask, playTask = Task.CompletedTask;
    private SubtitleCue? active;
    private double lastRate = 1;
    private bool disposed;
    private long playbackRevision;
    public bool Reading { get; private set; } = true;
    // The voice upcoming cues should use. Audio made with another voice (the speaker changed after
    // it was made) is made again, nearest first, but the old audio stays and is read if the new one
    // is not ready in time: a voice change never costs a sentence. Cues due within RevoiceLead
    // seconds keep their audio, since a new one could not be ready before they start.
    public Func<string?>? CurrentVoice { get; set; }
    // Per sentence, when speakers take different voices (dialogue); wins over CurrentVoice.
    public Func<SubtitleCue, string?>? CueVoice { get; set; }
    private string? VoiceFor(SubtitleCue cue) => CueVoice is { } perCue ? perCue(cue) : CurrentVoice?.Invoke();
    internal const double RevoiceLead = 5;
    private readonly ConcurrentDictionary<string, bool> revoiceFailed = new(); // "cue|voice", tried once.
    public int Revoiced { get; private set; }
    public int ReadyCount => prepared.Count;
    public int CueCount => cues.Count;
    public int TranslatedCount => translations.Count;
    public async Task WaitForOpeningCueAsync(double position, CancellationToken token)
    {
        var first = cues.FirstOrDefault(x => x.End > position && x.Start <= position + 45);
        if (first is null) return;
        while (!disposed && !prepared.ContainsKey(first.Id) && !preparationErrors.ContainsKey(first.Id))
            await Task.Delay(25, token);
    }
    public event Action<string>? Status;
    public event Action<CaptionUpdate>? Caption;
    public event Action<string, string>? Progress;
    public event Action<PreparedCue>? Prepared;
    public void Load(IReadOnlyList<SubtitleCue> source)
    {
        Interrupt("Đã hủy • đổi nguồn");
        epoch.Cancel(); epoch.Dispose(); epoch = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        cues = source.OrderBy(x => x.Start).ToArray(); prepared.Clear(); preparationErrors.Clear();
        attempted.Clear(); announced.Clear(); errors.Clear(); translations.Clear(); translationErrors.Clear(); revoiceFailed.Clear();
        Diagnostics.Mark("video_load", detail: new { count = cues.Count });
    }
    public void SetReading(bool enabled)
    {
        Reading = enabled;
        if (!enabled) Interrupt("Đã tắt giọng đọc");
    }
    public void Tick(double position, bool playing, double rate, bool discontinuity = false)
    {
        if (disposed || !double.IsFinite(position) || position < 0 || !double.IsFinite(rate) || rate <= 0) return;
        if (playTask.IsCompleted) active = null;
        if (discontinuity)
        {
            Interrupt("Đã hủy • tua video");
            epoch.Cancel(); epoch.Dispose(); epoch = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            attempted.Clear(); announced.Clear(); errors.Clear();
            preparationErrors.Clear(); translationErrors.Clear(); revoiceFailed.Clear();
            Diagnostics.Mark("video_seek", detail: new { position });
        }
        if (!playing || rate != lastRate)
        {
            if (active is not null) attempted.Remove(active.Id); // Resume may restart the current cue, never stale audio.
            Interrupt(!playing ? "Tạm dừng" : "Đổi tốc độ • chuẩn bị lại lịch");
        }
        if (active is not null && (position >= PlaybackBoundary(active) || position < active.Start))
            Interrupt("Cắt giọng • hết khoảng phát, tránh chồng đoạn sau");
        lastRate = rate;
        // Keep at most the small look-ahead window (8 cues, 45 video seconds) in RAM.
        var window = cues.Where(x => x.End > position && x.Start <= position + 45).Take(8).ToArray();
        var keep = window.Select(x => x.Id).ToHashSet();
        foreach (var id in prepared.Keys.Where(x => !keep.Contains(x))) prepared.TryRemove(id, out _);
        var redo = window.Where(x => x.Start >= position + RevoiceLead && VoiceFor(x) is string voice
                && prepared.TryGetValue(x.Id, out var made) && made.Voice is not null && made.Voice != voice
                && !revoiceFailed.ContainsKey(x.Id + "|" + voice))
            .Select(x => x.Id).ToHashSet();
        if (backend is IStagedVideoPreparation staged && translateTask.IsCompleted)
        {
            // Translation and speech run in separate workers: translate nearest-first to the end of
            // the source in short batches, in parallel with audio preparation for the window.
            var ahead = cues.Where(x => x.End > position && !translations.ContainsKey(x.Id) && !translationErrors.ContainsKey(x.Id))
                .Take(staged is IBatchTranslation ? AheadBatch : 4).ToArray();
            if (ahead.Length > 0) translateTask = TranslateAheadAsync(staged, ahead, epoch.Token);
        }
        if (prepareTask.IsCompleted && (redo.Count > 0
            || window.Any(x => !prepared.ContainsKey(x.Id) && !preparationErrors.ContainsKey(x.Id) && Translated(x))))
        {
            var token = epoch.Token;
            prepareTask = PrepareAsync(window, redo, token);
        }
        foreach (var cue in cues.Where(x => x.End <= position && x.End > position - 2 && !attempted.Contains(x.Id)))
        {
            attempted.Add(cue.Id);
            Progress?.Invoke(cue.Id, "Bỏ đọc • đoạn đã qua/chưa chuẩn bị kịp");
            Diagnostics.Mark("video_skipped", cue.Id);
        }
        var current = cues.LastOrDefault(x => x.Start <= position && position < x.End);
        if (current is null)
        {
            Caption?.Invoke(new("gap", "", "", false));
            Status?.Invoke($"Đang chuẩn bị: {prepared.Count}/{window.Length} đoạn phía trước{TranslatedStatus()}"); return;
        }
        prepared.TryGetValue(current.Id, out var ready);
        string? vietnamese = ready?.Vietnamese ?? translations.GetValueOrDefault(current.Id);
        Caption?.Invoke(new(current.Id, current.English, vietnamese ?? "Đang chuẩn bị bản dịch…", vietnamese is not null));
        if (preparationErrors.TryGetValue(current.Id, out var error) && errors.Add(current.Id))
            Progress?.Invoke(current.Id, "Lỗi chuẩn bị • " + error);
        if (vietnamese is not null && announced.Add(current.Id)) Diagnostics.Mark("video_caption_assigned", current.Id, new { position, audio = ready is not null });
        Status?.Invoke($"Đã chuẩn bị {prepared.Count}/{window.Length} đoạn{TranslatedStatus()} • {position:0.00}s • {rate:0.##}×");
        if (!playing || !Reading || ready is null || attempted.Contains(current.Id) || !playTask.IsCompleted) return;
        attempted.Add(current.Id); active = current;
        playback.Dispose(); playback = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        // Hard deadline also covers stalled UI/bridge clocks. Media clock cancels earlier on seek/pause.
        playback.CancelAfter(TimeSpan.FromSeconds(Math.Max(.01, (PlaybackBoundary(current) - position) / rate)));
        Diagnostics.Mark("video_play_request", current.Id, new { position, sourceStart = current.Start, offset = position - current.Start });
        Progress?.Invoke(current.Id, $"Đang đọc • lệch lịch {position - current.Start:+0.000;-0.000;0.000}s (chưa gồm thiết bị)");
        playTask = PlayAsync(ready, (PlaybackBoundary(current) - position) / rate, playback.Token, Interlocked.Increment(ref playbackRevision));
    }
    // Staged audio waits for the look-ahead translation; a failed translation is retried here so its error surfaces.
    private bool Translated(SubtitleCue cue) => backend is not IStagedVideoPreparation
        || translations.ContainsKey(cue.Id) || translationErrors.ContainsKey(cue.Id);
    private string TranslatedStatus() => backend is IStagedVideoPreparation ? $" • đã dịch trước {translations.Count}/{cues.Count}" : "";
    private double PlaybackBoundary(SubtitleCue cue) => Math.Min(cue.End,
        cues.Where(x => x.Start > cue.Start).Select(x => x.Start).DefaultIfEmpty(cue.End).Min());
    private async Task PrepareAsync(SubtitleCue[] window, HashSet<string> redo, CancellationToken token)
    {
        foreach (var cue in window)
        {
            if (token.IsCancellationRequested) return;
            bool again = redo.Contains(cue.Id);
            if (prepared.ContainsKey(cue.Id) && !again || preparationErrors.ContainsKey(cue.Id) || !Translated(cue)) continue;
            // A cue that started playing meanwhile keeps the audio it is reading.
            if (again && (attempted.Contains(cue.Id) || active?.Id == cue.Id)) continue;
            try
            {
                PreparedCue result;
                if (backend is IStagedVideoPreparation staged)
                {
                    if (!translations.TryGetValue(cue.Id, out var vietnamese))
                        translations[cue.Id] = vietnamese = await staged.TranslateAsync(cue, token).ConfigureAwait(false);
                    result = await staged.PrepareAsync(cue, vietnamese, token).ConfigureAwait(false);
                }
                else result = await backend.PrepareAsync(cue, token).ConfigureAwait(false);
                if (token.IsCancellationRequested) return;
                // Swap in the new voice only if the cue has not started reading the old audio.
                if (again && (attempted.Contains(cue.Id) || active?.Id == cue.Id)) continue;
                if (again && prepared.TryGetValue(cue.Id, out var old))
                {
                    Revoiced++;
                    Diagnostics.Mark("video_revoice", cue.Id, new { from = old.Voice, to = result.Voice });
                }
                prepared[cue.Id] = result; Prepared?.Invoke(result);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            // A failed re-voice keeps the old audio; only a cue with no audio reports an error.
            catch (Exception ex) when (again)
            {
                if (VoiceFor(cue) is string failedVoice) revoiceFailed[cue.Id + "|" + failedVoice] = true;
                Diagnostics.Mark("video_revoice_failed", cue.Id, new { error = ex.GetType().Name });
            }
            catch (Exception ex) { if (!token.IsCancellationRequested) preparationErrors[cue.Id] = ex is UserMessageException ? ex.Message : "Kiểm tra model/runtime trên máy"; }
        }
    }
    // Sentences per look-ahead pass when the translator takes several at once: one model pass for eight
    // costs about what two single sentences do.
    internal const int AheadBatch = 8;
    private async Task TranslateAheadAsync(IStagedVideoPreparation staged, SubtitleCue[] batch, CancellationToken token)
    {
        if (staged is IBatchTranslation many && batch.Length > 1)
        {
            try
            {
                var texts = await many.TranslateManyAsync(batch, token).ConfigureAwait(false);
                if (token.IsCancellationRequested) return;
                if (texts.Count == batch.Length)
                {
                    for (int i = 0; i < batch.Length; i++)
                    {
                        translations[batch[i].Id] = texts[i];
                        Diagnostics.Mark("video_translated_ahead", batch[i].Id);
                    }
                    return;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch { /* One bad sentence must not fail its neighbours: go one by one below. */ }
        }
        foreach (var cue in batch)
        {
            if (token.IsCancellationRequested) return;
            if (translations.ContainsKey(cue.Id)) continue;
            try
            {
                string vietnamese = await staged.TranslateAsync(cue, token).ConfigureAwait(false);
                if (!token.IsCancellationRequested) translations[cue.Id] = vietnamese;
                Diagnostics.Mark("video_translated_ahead", cue.Id);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch { if (!token.IsCancellationRequested) translationErrors[cue.Id] = true; } // Window preparation retries and reports it.
        }
    }
    private async Task PlayAsync(PreparedCue cue, double slotSeconds, CancellationToken token, long revision)
    {
        try
        {
            if (backend is IStagedVideoPreparation staged) await staged.PlayAsync(cue.Audio, slotSeconds, token).ConfigureAwait(false);
            else await backend.PlayAsync(cue.Audio, token).ConfigureAwait(false);
            if (revision == Interlocked.Read(ref playbackRevision)) Progress?.Invoke(cue.Cue.Id, "Đã đọc");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { if (revision == Interlocked.Read(ref playbackRevision)) Progress?.Invoke(cue.Cue.Id, "Cắt giọng • hết khoảng phát"); }
        catch { if (revision == Interlocked.Read(ref playbackRevision)) Progress?.Invoke(cue.Cue.Id, "Lỗi thiết bị phát"); }
    }
    private void Interrupt(string reason)
    {
        Interlocked.Increment(ref playbackRevision);
        playback.Cancel();
        if (active is not null) Progress?.Invoke(active.Id, reason);
        active = null;
    }
    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true; Interrupt("Đã dừng"); lifetime.Cancel(); epoch.Cancel();
        await Task.WhenAll(prepareTask, translateTask, playTask).ConfigureAwait(false);
        epoch.Dispose(); playback.Dispose(); lifetime.Dispose(); prepared.Clear();
    }
}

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
    private CancellationTokenSource lifetime = new(), epoch = new(), playback = new();
    private Task prepareTask = Task.CompletedTask, playTask = Task.CompletedTask;
    private SubtitleCue? active;
    private double lastRate = 1;
    private bool disposed;
    private long playbackRevision;
    public bool Reading { get; private set; } = true;
    public int ReadyCount => prepared.Count;
    public int CueCount => cues.Count;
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
        attempted.Clear(); announced.Clear(); errors.Clear();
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
            preparationErrors.Clear();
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
        if (prepareTask.IsCompleted && window.Any(x => !prepared.ContainsKey(x.Id) && !preparationErrors.ContainsKey(x.Id)))
        {
            var token = epoch.Token;
            prepareTask = PrepareAsync(window, token);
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
            Status?.Invoke($"Đang chuẩn bị: {prepared.Count}/{window.Length} đoạn phía trước"); return;
        }
        prepared.TryGetValue(current.Id, out var ready);
        Caption?.Invoke(new(current.Id, current.English, ready?.Vietnamese ?? "Đang chuẩn bị bản dịch…", ready is not null));
        if (preparationErrors.TryGetValue(current.Id, out var error) && errors.Add(current.Id))
            Progress?.Invoke(current.Id, "Lỗi chuẩn bị • " + error);
        if (ready is not null && announced.Add(current.Id)) Diagnostics.Mark("video_caption_assigned", current.Id, new { position });
        Status?.Invoke($"Đã chuẩn bị {prepared.Count}/{window.Length} đoạn • {position:0.00}s • {rate:0.##}×");
        if (!playing || !Reading || ready is null || attempted.Contains(current.Id) || !playTask.IsCompleted) return;
        attempted.Add(current.Id); active = current;
        playback.Dispose(); playback = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        // Hard deadline also covers stalled UI/bridge clocks. Media clock cancels earlier on seek/pause.
        playback.CancelAfter(TimeSpan.FromSeconds(Math.Max(.01, (PlaybackBoundary(current) - position) / rate)));
        Diagnostics.Mark("video_play_request", current.Id, new { position, sourceStart = current.Start, offset = position - current.Start });
        Progress?.Invoke(current.Id, $"Đang đọc • lệch lịch {position - current.Start:+0.000;-0.000;0.000}s (chưa gồm thiết bị)");
        playTask = PlayAsync(ready, playback.Token, Interlocked.Increment(ref playbackRevision));
    }
    private double PlaybackBoundary(SubtitleCue cue) => Math.Min(cue.End,
        cues.Where(x => x.Start > cue.Start).Select(x => x.Start).DefaultIfEmpty(cue.End).Min());
    private async Task PrepareAsync(SubtitleCue[] window, CancellationToken token)
    {
        foreach (var cue in window)
        {
            if (token.IsCancellationRequested) return;
            if (prepared.ContainsKey(cue.Id) || preparationErrors.ContainsKey(cue.Id)) continue;
            try
            {
                var result = await backend.PrepareAsync(cue, token).ConfigureAwait(false);
                if (!token.IsCancellationRequested) { prepared[cue.Id] = result; Prepared?.Invoke(result); }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (Exception ex) { if (!token.IsCancellationRequested) preparationErrors[cue.Id] = ex is UserMessageException ? ex.Message : "Kiểm tra model/runtime trên máy"; }
        }
    }
    private async Task PlayAsync(PreparedCue cue, CancellationToken token, long revision)
    {
        try { await backend.PlayAsync(cue.Audio, token).ConfigureAwait(false); if (revision == Interlocked.Read(ref playbackRevision)) Progress?.Invoke(cue.Cue.Id, "Đã đọc"); }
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
        await Task.WhenAll(prepareTask, playTask).ConfigureAwait(false);
        epoch.Dispose(); playback.Dispose(); lifetime.Dispose(); prepared.Clear();
    }
}

using System.Threading.Channels;

namespace LiveCaptionVN;

public sealed record ReadbackItem(string Id, string Text, string Voice, DateTimeOffset AddedAt);

// The caption history is independent of this intentionally lossy playback queue.
public sealed class ReadbackQueue(int capacity = 3, TimeSpan? maxAge = null)
{
    private readonly Queue<ReadbackItem> pending = [];
    private readonly HashSet<string> seen = [];
    private readonly TimeSpan ageLimit = maxAge ?? TimeSpan.FromSeconds(8);
    private readonly object gate = new();
    public int Dropped { get; private set; }
    public event Action<string, string>? Skipped;
    public int Count { get { lock (gate) return pending.Count; } }
    public bool Enqueue(ReadbackItem item)
    {
        lock (gate)
        {
            if (capacity < 1 || string.IsNullOrWhiteSpace(item.Text) || !seen.Add(item.Id)) return false;
            while (pending.Count >= capacity) { var old = pending.Dequeue(); Dropped++; Skipped?.Invoke(old.Id, "Bỏ đọc • hàng đợi đầy"); }
            pending.Enqueue(item);
            return true;
        }
    }
    public bool IsExpired(ReadbackItem item, DateTimeOffset now) => now - item.AddedAt > ageLimit;
    public bool TryTake(DateTimeOffset now, out ReadbackItem? item)
    {
        lock (gate)
        {
            while (pending.TryDequeue(out item))
            {
                if (!IsExpired(item, now)) return true;
                Dropped++;
                Skipped?.Invoke(item!.Id, "Bỏ đọc • quá 8 giây");
            }
            item = null; return false;
        }
    }
    public void Clear() { lock (gate) { while (pending.TryDequeue(out var item)) Skipped?.Invoke(item.Id, "Đã hủy đọc"); } }
    public void MarkSkipped() { lock (gate) Dropped++; }
}

public interface IReadbackAudio
{
    Task<byte[]> SynthesizeAsync(string text, string voice, CancellationToken token);
    Task PlayAsync(byte[] pcm, CancellationToken token);
}

public sealed class SpeechReadback
{
    private readonly IReadbackAudio audio;
    private readonly ReadbackQueue queue;
    private readonly Func<DateTimeOffset> clock;
    private readonly CancellationTokenSource cancellation = new();
    private readonly Channel<bool> wake = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    {
        SingleReader = true, FullMode = BoundedChannelFullMode.DropWrite
    });
    private Task? worker;
    private readonly object lifecycle = new();
    private bool disposed;
    private volatile bool stopped;
    private readonly bool traceYouTube;
    public bool IsFaulted { get; private set; }
    public event Action<string>? Status;
    public event Action<string, string>? Progress;

    public SpeechReadback(IReadbackAudio audio, ReadbackQueue? queue = null, Func<DateTimeOffset>? clock = null,
        bool traceYouTube = false)
    {
        this.audio = audio; this.queue = queue ?? new(); this.traceYouTube = traceYouTube;
        var origin = DateTimeOffset.UtcNow;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        this.clock = clock ?? (() => origin + timer.Elapsed);
        this.queue.Skipped += (id, reason) => Progress?.Invoke(id, reason);
    }
    public void Start() { lock (lifecycle) { if (!stopped) worker ??= Task.Run(RunAsync); } }
    public bool Enqueue(CaptionUpdate update, string voice, DateTimeOffset? receivedAt = null)
    {
        lock (lifecycle)
        {
            if (stopped || IsFaulted || !update.IsFinal || string.IsNullOrWhiteSpace(update.Vietnamese)) return false;
            if (!queue.Enqueue(new(update.Id, update.Vietnamese, voice, receivedAt ?? clock()))) return false;
            Progress?.Invoke(update.Id, "Đang chờ đọc");
            wake.Writer.TryWrite(true);
            return true;
        }
    }
    public void Cancel()
    {
        lock (lifecycle)
        {
            if (stopped) return;
            stopped = true; queue.Clear(); cancellation.Cancel(); wake.Writer.TryComplete();
        }
    }
    public async Task StopAsync()
    {
        Cancel();
        if (worker is not null) await worker.ConfigureAwait(false);
        lock (lifecycle) { if (!disposed) { cancellation.Dispose(); disposed = true; } }
    }
    private void Report(string text) => Status?.Invoke(text + (queue.Dropped > 0 ? $" • Đã bỏ {queue.Dropped} đoạn chờ để bắt kịp." : ""));
    private async Task RunAsync()
    {
        var token = cancellation.Token;
        string? active = null;
        try
        {
            while (await wake.Reader.WaitToReadAsync(token).ConfigureAwait(false))
            {
                wake.Reader.TryRead(out _);
                while (queue.TryTake(clock(), out var item))
                {
                    token.ThrowIfCancellationRequested();
                    active = item!.Id;
                    Progress?.Invoke(active, "Đang tạo giọng");
                    Diagnostics.Mark("tts_request", active,
                        traceYouTube && Diagnostics.CaptureYouTube ? new { text = item.Text } : null);
                    Report("Đang tổng hợp giọng đọc…");
                    byte[] pcm = await audio.SynthesizeAsync(item!.Text, item.Voice, token).ConfigureAwait(false);
                    Diagnostics.Mark("tts_audio_complete", active);
                    if (traceYouTube) Diagnostics.SaveYouTubeWave(active, pcm);
                    token.ThrowIfCancellationRequested();
                    // Synthesis itself may have taken too long; do not play a stale utterance.
                    if (queue.IsExpired(item, clock())) { queue.MarkSkipped(); Progress?.Invoke(active, "Bỏ đọc • tổng hợp quá lâu"); active = null; Report("Bỏ đoạn đã trễ trước khi phát."); continue; }
                    Report("Đang đọc bản dịch…");
                    Progress?.Invoke(active, "Đang đọc");
                    Diagnostics.Mark("playback_request", active);
                    await audio.PlayAsync(pcm, token).ConfigureAwait(false);
                    Diagnostics.Mark("playback_complete", active);
                    Progress?.Invoke(active, "Đã đọc"); active = null;
                    token.ThrowIfCancellationRequested();
                }
                Report("Đọc bản dịch bật — chờ câu tiếng Việt đã chốt.");
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { if (active is not null) Progress?.Invoke(active, "Đã hủy đọc"); }
        catch (UserMessageException ex)
        {
            if (active is not null) Progress?.Invoke(active, "Lỗi đọc");
            lock (lifecycle) { IsFaulted = true; queue.Clear(); }
            Report($"Lỗi đọc giọng AI: {ex.Message} Phụ đề tiếp tục; tắt rồi bật Đọc bản dịch để thử lại.");
        }
        catch
        {
            if (active is not null) Progress?.Invoke(active, "Lỗi đọc");
            lock (lifecycle) { IsFaulted = true; queue.Clear(); }
            Report("Lỗi đọc giọng AI. Kiểm tra bộ đọc và thiết bị phát. Phụ đề tiếp tục; tắt rồi bật Đọc bản dịch để thử lại.");
        }
    }
}

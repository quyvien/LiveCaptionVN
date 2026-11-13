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
    public int Count { get { lock (gate) return pending.Count; } }
    public bool Enqueue(ReadbackItem item)
    {
        lock (gate)
        {
            if (capacity < 1 || string.IsNullOrWhiteSpace(item.Text) || !seen.Add(item.Id)) return false;
            while (pending.Count >= capacity) { pending.Dequeue(); Dropped++; }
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
            }
            item = null; return false;
        }
    }
    public void Clear() { lock (gate) pending.Clear(); }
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
    public bool IsFaulted { get; private set; }
    public event Action<string>? Status;

    public SpeechReadback(IReadbackAudio audio, ReadbackQueue? queue = null, Func<DateTimeOffset>? clock = null)
    {
        this.audio = audio; this.queue = queue ?? new(); this.clock = clock ?? (() => DateTimeOffset.UtcNow);
    }
    public void Start() { lock (lifecycle) { if (!stopped) worker ??= Task.Run(RunAsync); } }
    public bool Enqueue(CaptionUpdate update, string voice, DateTimeOffset? receivedAt = null)
    {
        lock (lifecycle)
        {
            if (stopped || IsFaulted || !update.IsFinal || string.IsNullOrWhiteSpace(update.Vietnamese)) return false;
            if (!queue.Enqueue(new(update.Id, update.Vietnamese, voice, receivedAt ?? clock()))) return false;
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
        try
        {
            while (await wake.Reader.WaitToReadAsync(token).ConfigureAwait(false))
            {
                wake.Reader.TryRead(out _);
                while (queue.TryTake(clock(), out var item))
                {
                    token.ThrowIfCancellationRequested();
                    Report("Đang tổng hợp giọng đọc…");
                    byte[] pcm = await audio.SynthesizeAsync(item!.Text, item.Voice, token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    // Synthesis itself may have taken too long; do not play a stale utterance.
                    if (queue.IsExpired(item, clock())) { queue.MarkSkipped(); Report("Bỏ đoạn đã trễ trước khi phát."); continue; }
                    Report("Đang đọc bản dịch…");
                    await audio.PlayAsync(pcm, token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                }
                Report("Đọc bản dịch bật — chờ câu tiếng Việt đã chốt.");
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (UserMessageException ex)
        {
            lock (lifecycle) { IsFaulted = true; queue.Clear(); }
            Report($"Lỗi đọc giọng AI: {ex.Message} Phụ đề tiếp tục; tắt rồi bật Đọc bản dịch để thử lại.");
        }
        catch
        {
            lock (lifecycle) { IsFaulted = true; queue.Clear(); }
            Report("Lỗi đọc giọng AI. Kiểm tra bộ đọc và thiết bị phát. Phụ đề tiếp tục; tắt rồi bật Đọc bản dịch để thử lại.");
        }
    }
}

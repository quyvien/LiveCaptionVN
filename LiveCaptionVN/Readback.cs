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

internal interface ITempoReadbackAudio : IReadbackAudio
{
    Task PlayAsync(byte[] pcm, double tempo, CancellationToken token);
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
    private readonly Func<double>? localTempo;
    private readonly Func<string, bool>? beforePlayback;
    private readonly Func<string, bool>? beforeSynthesis;
    public bool IsFaulted { get; private set; }
    public event Action<string>? Status;
    public event Action<string, string>? Progress;

    public SpeechReadback(IReadbackAudio audio, ReadbackQueue? queue = null, Func<DateTimeOffset>? clock = null,
        bool traceYouTube = false, Func<double>? localTempo = null, Func<string, bool>? beforePlayback = null,
        Func<string, bool>? beforeSynthesis = null)
    {
        this.audio = audio; this.queue = queue ?? new(); this.traceYouTube = traceYouTube; this.localTempo = localTempo;
        this.beforePlayback = beforePlayback;
        this.beforeSynthesis = beforeSynthesis;
        var origin = DateTimeOffset.UtcNow;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        this.clock = clock ?? (() => origin + timer.Elapsed);
        this.queue.Skipped += (id, reason) => Progress?.Invoke(id, reason);
    }
    public void Start() { lock (lifecycle) { if (!stopped) worker ??= Task.Run(localTempo is not null ? RunPipelinedAsync : RunAsync); } }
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

    // One slot covers both in-flight synthesis and prepared audio, in addition to playback.
    private async Task RunPipelinedAsync()
    {
        using var pipeline = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token);
        using var slot = new SemaphoreSlim(1, 1);
        var ready = Channel.CreateBounded<(ReadbackItem Item, byte[] Audio)>(1);
        var token = pipeline.Token;
        var producer = ProduceAsync();
        string? active = null;
        try
        {
            await foreach (var next in ready.Reader.ReadAllAsync(token).ConfigureAwait(false))
            {
                active = next.Item.Id;
                int waiting = queue.Count;
                slot.Release();
                token.ThrowIfCancellationRequested();
                if (queue.IsExpired(next.Item, clock()))
                {
                    queue.MarkSkipped();
                    Progress?.Invoke(active, "Bỏ đọc • đoạn đã trễ trước khi phát");
                    active = null;
                    continue;
                }
                if (beforePlayback is not null && !beforePlayback(active))
                {
                    Progress?.Invoke(active, "Đã thay bằng phụ đề cập nhật");
                    active = null;
                    continue;
                }
                double tempo = localTempo!();
                if (tempo == 0) tempo = waiting >= 2 ? 1.25 : waiting == 1 ? 1.15 : 1;
                Progress?.Invoke(active, "Đang đọc");
                Report($"Đang đọc bản dịch • {tempo:0.##}×");
                Diagnostics.Mark("playback_request", active, new { tempo, waiting });
                if (audio is ITempoReadbackAudio adjustable)
                    await adjustable.PlayAsync(next.Audio, tempo, token).ConfigureAwait(false);
                else await audio.PlayAsync(next.Audio, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                Diagnostics.Mark("playback_complete", active);
                Progress?.Invoke(active, "Đã đọc");
                active = null;
                if (queue.Count == 0 && slot.CurrentCount > 0) Report("Đọc bản dịch bật — chờ câu tiếng Việt đã chốt.");
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (active is not null) Progress?.Invoke(active, "Đã hủy đọc");
        }
        catch (Exception ex)
        {
            if (active is not null) Progress?.Invoke(active, "Lỗi đọc");
            lock (lifecycle) { IsFaulted = true; queue.Clear(); }
            Report("Lỗi đọc giọng AI. " + (ex is UserMessageException ? ex.Message : "Kiểm tra bộ đọc và thiết bị phát.") + " Phụ đề tiếp tục; tắt rồi bật Đọc bản dịch để thử lại.");
        }
        finally
        {
            pipeline.Cancel();
            await producer.ConfigureAwait(false);
            while (ready.Reader.TryRead(out var pendingAudio)) Progress?.Invoke(pendingAudio.Item.Id, "Đã hủy đọc");
        }

        async Task ProduceAsync()
        {
            string? preparing = null;
            try
            {
                while (await wake.Reader.WaitToReadAsync(token).ConfigureAwait(false))
                {
                    wake.Reader.TryRead(out _);
                    while (true)
                    {
                        await slot.WaitAsync(token).ConfigureAwait(false);
                        if (!queue.TryTake(clock(), out var item))
                        {
                            slot.Release();
                            break;
                        }
                        preparing = item!.Id;
                        if (beforeSynthesis is not null && !beforeSynthesis(preparing))
                        {
                            Progress?.Invoke(preparing, "Đã thay bằng phụ đề cập nhật");
                            preparing = null;
                            slot.Release();
                            continue;
                        }
                        Progress?.Invoke(preparing, "Đang tạo giọng");
                        Diagnostics.Mark("tts_request", preparing,
                            traceYouTube && Diagnostics.CaptureYouTube ? new { text = item.Text } : null);
                        var bytes = await audio.SynthesizeAsync(item.Text, item.Voice, token).ConfigureAwait(false);
                        Diagnostics.Mark("tts_audio_complete", preparing);
                        if (traceYouTube) Diagnostics.SaveYouTubeWave(preparing, bytes);
                        token.ThrowIfCancellationRequested();
                        await ready.Writer.WriteAsync((item, bytes), token).ConfigureAwait(false);
                        preparing = null;
                    }
                }
                ready.Writer.TryComplete();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                if (preparing is not null) Progress?.Invoke(preparing, "Đã hủy đọc");
                ready.Writer.TryComplete();
            }
            catch (Exception ex)
            {
                if (preparing is not null) Progress?.Invoke(preparing, "Lỗi đọc");
                ready.Writer.TryComplete(ex);
            }
        }
    }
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
                    if (beforeSynthesis is not null && !beforeSynthesis(active))
                    {
                        Progress?.Invoke(active, "Đã thay bằng phụ đề cập nhật");
                        active = null;
                        continue;
                    }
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
                    if (beforePlayback is not null && !beforePlayback(active))
                    {
                        Progress?.Invoke(active, "Đã thay bằng phụ đề cập nhật");
                        active = null;
                        continue;
                    }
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

using System.Collections.Concurrent;
using System.Text;
using System.Threading.Channels;
using LiveCaptionVN;

internal static class ReadbackChecks
{
    internal static async Task Until(Func<bool> predicate)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!predicate()) await Task.Delay(10, timeout.Token);
    }
    public static async Task RunAsync(Action<bool, string> check)
    {
        var now = DateTimeOffset.UtcNow;
        var queue = new ReadbackQueue();
        ReadbackItem Item(string id) => new(id, id, AzureReadbackAudio.HoaiMy, now);
        check(queue.Enqueue(Item("a")) && !queue.Enqueue(Item("a")), "Readback queue accepts each result ID once");
        queue.Enqueue(Item("b")); queue.Enqueue(Item("c")); queue.Enqueue(Item("d"));
        check(queue.Count == 3 && queue.Dropped == 1, "Readback queue bounded to three pending items");
        var ids = new List<string>();
        while (queue.TryTake(now, out var item)) ids.Add(item!.Id);
        check(string.Join(",", ids) == "b,c,d", "Oldest pending item dropped; remaining items retain FIFO order");
        check(!queue.Enqueue(Item("a")), "Discarded item cannot be queued a second time");
        queue.Enqueue(Item("old"));
        check(!queue.TryTake(now.AddSeconds(9), out _) && queue.Count == 0, "Expired pending speech skipped before synthesis");
        var state = new CaptionState();
        for (int i = 0; i < 600; i++) state.Apply(new(i.ToString(), "English", "Tieng Viet", true));
        check(!state.Apply(new("0", "English", "Tieng Viet", true)) && state.History.Count == 600,
            "Full caption history and dedup survive more than 512 final results");

        queue = new ReadbackQueue();
        var fake = new FakeReadbackAudio();
        var reader = new SpeechReadback(fake, queue, () => now);
        check(!reader.Enqueue(new("partial", "En", "Vi", false), AzureReadbackAudio.HoaiMy), "Partial result never enters speech queue");
        check(!reader.Enqueue(new("empty", "En", " ", true), AzureReadbackAudio.HoaiMy), "Empty translation never enters speech queue");
        CaptionUpdate Final(string id) => new(id, "English", id, true);
        reader.Enqueue(Final("a"), AzureReadbackAudio.HoaiMy); reader.Start();
        await Until(() => fake.Played.Count == 1);
        foreach (string id in new[] { "b", "c", "d", "e" }) reader.Enqueue(Final(id), AzureReadbackAudio.NamMinh);
        check(queue.Count == 3 && queue.Dropped == 1 && fake.Played.Count == 1, "Slow playback bounds backlog without overlapping audio");
        fake.Release(); await Until(() => fake.Played.Count == 2);
        fake.Release(); await Until(() => fake.Played.Count == 3);
        fake.Release(); await Until(() => fake.Played.Count == 4);
        check(string.Join(",", fake.Played) == "a,c,d,e" && fake.MaxActive == 1, "Serial playback catches up by skipping oldest unplayed caption");
        check(fake.Voices.Last() == AzureReadbackAudio.NamMinh, "Selected neural voice is passed with each queued segment");
        reader.Enqueue(Final("pending"), AzureReadbackAudio.HoaiMy);
        await reader.StopAsync().WaitAsync(TimeSpan.FromSeconds(2));
        check(fake.PlayCanceled && queue.Count == 0 && fake.Active == 0, "Stop cancels active playback and clears pending captions");
        check(!reader.Enqueue(Final("late"), AzureReadbackAudio.HoaiMy), "Stopped reader rejects late final result");
        await reader.StopAsync();

        var synthesisGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fake = new FakeReadbackAudio { OnSynthesize = token => synthesisGate.Task.WaitAsync(token) };
        queue = new ReadbackQueue(); reader = new SpeechReadback(fake, queue);
        reader.Enqueue(Final("synthesizing"), AzureReadbackAudio.HoaiMy); reader.Start();
        await Until(() => fake.Synthesized.Count == 1);
        reader.Enqueue(Final("waiting"), AzureReadbackAudio.HoaiMy);
        await reader.StopAsync().WaitAsync(TimeSpan.FromSeconds(2));
        check(fake.SynthesisCanceled && fake.Played.IsEmpty && queue.Count == 0, "Stop during synthesis cancels request and prevents later playback");

        synthesisGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fake = new FakeReadbackAudio { OnSynthesize = token => synthesisGate.Task.WaitAsync(token) };
        queue = new ReadbackQueue(); reader = new SpeechReadback(fake, queue, () => now);
        reader.Enqueue(Final("stale"), AzureReadbackAudio.HoaiMy); reader.Start();
        await Until(() => fake.Synthesized.Count == 1);
        now = now.AddSeconds(9); synthesisGate.SetResult();
        reader.Enqueue(Final("fresh"), AzureReadbackAudio.NamMinh);
        await Until(() => fake.Played.Count == 1);
        check(fake.Played.Single() == "fresh" && queue.Dropped == 1, "Caption that became stale during synthesis is skipped and counted");
        await reader.StopAsync();

        fake = new FakeReadbackAudio { ThrowOnSynthesis = true };
        queue = new ReadbackQueue(); reader = new SpeechReadback(fake, queue);
        var messages = new ConcurrentQueue<string>(); reader.Status += messages.Enqueue;
        reader.Enqueue(Final("failure"), AzureReadbackAudio.HoaiMy); reader.Start();
        await Until(() => reader.IsFaulted);
        check(queue.Count == 0 && fake.Played.IsEmpty && !reader.Enqueue(Final("after-failure"), AzureReadbackAudio.HoaiMy), "TTS failure clears playback and suspends reader only");
        await reader.StopAsync();
        check(messages.Any(x => x.Contains("Phụ đề tiếp tục")), "TTS error is reported without raw SDK or credential details");

        fake = new FakeReadbackAudio();
        reader = new SpeechReadback(fake, localTempo: () => 0);
        reader.Enqueue(Final("first"), "local");
        reader.Enqueue(Final("second"), "local");
        reader.Enqueue(Final("third"), "local");
        reader.Start();
        await Until(() => fake.Played.Count == 1 && fake.Synthesized.Count == 2);
        check(fake.Tempos.Single() == 1.25 && fake.Played.Single() == "first",
            "Local readback prepares one next cue during playback and increases tempo when two cues wait");
        fake.Release();
        await Until(() => fake.Played.Count == 2 && fake.Synthesized.Count == 3);
        fake.Release();
        await Until(() => fake.Played.Count == 3);
        check(fake.Played.SequenceEqual(["first", "second", "third"]) && fake.MaxActive == 1 && fake.Tempos.Last() == 1,
            "Pipelined audio keeps FIFO and returns to natural tempo when caught up");
        await reader.StopAsync().WaitAsync(TimeSpan.FromSeconds(2));

        int calls = 0;
        fake = new FakeReadbackAudio
        {
            OnSynthesize = token => Interlocked.Increment(ref calls) == 1 ? Task.CompletedTask : Task.Delay(Timeout.Infinite, token)
        };
        reader = new SpeechReadback(fake, localTempo: () => 1.15);
        reader.Enqueue(Final("playing"), "local");
        reader.Enqueue(Final("preparing"), "local");
        reader.Start();
        await Until(() => fake.Played.Count == 1 && fake.Synthesized.Count == 2);
        await reader.StopAsync().WaitAsync(TimeSpan.FromSeconds(2));
        check(fake.PlayCanceled && fake.SynthesisCanceled && fake.Played.Count == 1 && fake.Tempos.Single() == 1.15,
            "Stop cancels both concurrent stages, without playing the prefetched cue");

        const int sampleRate = 48000;
        var sine = Enumerable.Range(0, sampleRate).Select(i => (float)Math.Sin(2 * Math.PI * 220 * i / sampleRate)).ToArray();
        var compressed = SpeechTempo.Compress(sine, sampleRate, 1.25, default);
        int crossings = compressed.Zip(compressed.Skip(1)).Count(pair => pair.First <= 0 && pair.Second > 0);
        double frequency = crossings * sampleRate / (double)compressed.Length;
        check(compressed.Length == 38400 && Math.Abs(frequency - 220) < 3,
            "Waveform overlap shortens speech-rate audio by 20% at 1.25x and preserves a 220 Hz test tone");
    }
}

internal sealed class FakeReadbackAudio : ITempoReadbackAudio
{
    public ConcurrentQueue<string> Synthesized { get; } = new();
    public ConcurrentQueue<string> Played { get; } = new();
    public ConcurrentQueue<string> Voices { get; } = new();
    public ConcurrentQueue<double> Tempos { get; } = new();
    private readonly Channel<bool> releases = Channel.CreateUnbounded<bool>();
    public Func<CancellationToken, Task>? OnSynthesize { get; init; }
    public bool ThrowOnSynthesis { get; set; }
    public Exception? SynthesisFailure { get; init; }
    public bool PlayCanceled { get; private set; }
    public bool SynthesisCanceled { get; private set; }
    public int Active;
    public int MaxActive;
    public void Release() => releases.Writer.TryWrite(true);
    public async Task<byte[]> SynthesizeAsync(string text, string voice, CancellationToken token)
    {
        Synthesized.Enqueue(text); Voices.Enqueue(voice);
        if (SynthesisFailure is not null) throw SynthesisFailure;
        if (ThrowOnSynthesis) throw new Exception("simulated TTS error");
        try { if (OnSynthesize is not null) await OnSynthesize(token); }
        catch (OperationCanceledException) { SynthesisCanceled = true; throw; }
        return Encoding.UTF8.GetBytes(text);
    }
    public async Task PlayAsync(byte[] pcm, CancellationToken token)
    {
        Interlocked.Increment(ref Active); MaxActive = Math.Max(MaxActive, Active);
        Played.Enqueue(Encoding.UTF8.GetString(pcm));
        try { await releases.Reader.ReadAsync(token); }
        catch (OperationCanceledException) { PlayCanceled = true; throw; }
        finally { Interlocked.Decrement(ref Active); }
    }
    public Task PlayAsync(byte[] pcm, double tempo, CancellationToken token)
    {
        Tempos.Enqueue(tempo);
        return PlayAsync(pcm, token);
    }
}

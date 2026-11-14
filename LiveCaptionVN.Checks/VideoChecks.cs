using System.Collections.Concurrent;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using LiveCaptionVN;

internal static class VideoChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        var parsed = TimedSubtitles.ParseSrt("\uFEFF2\r\n00:00:05,500 --> 00:00:07,000\r\n<b>Hello</b> &amp; welcome.\r\n\r\n1\r\n00:00:01.000 --> 00:00:03.000\r\nFirst line\r\nsecond line.");
        check(parsed.Count == 2 && parsed[0].Start == 1 && parsed[1].Start == 5.5 && parsed[1].English == "Hello & welcome." && parsed[0].English.Contains("second line"), "SRT parses BOM/CRLF, sorts timestamps and decodes formatting");
        bool rejected = false;
        try { TimedSubtitles.ParseSrt("1\n00:00:05,000 --> 00:00:01,000\nWrong"); } catch (FormatException) { rejected = true; }
        check(rejected, "SRT rejects inverted intervals");
        rejected = false;
        try { TimedSubtitles.ParseSrt("1\n00:80:05,000 --> 00:81:01,000\nWrong"); } catch (FormatException) { rejected = true; }
        check(rejected, "SRT rejects invalid minutes rather than silently mis-scheduling");

        var fake = new VideoBackend();
        var progress = new ConcurrentQueue<(string Id, string Status)>();
        var engine = new VideoDubEngine(fake);
        Task UntilTick(double position, bool playing, double rate, Func<bool> done) => ReadbackChecks.Until(() =>
        { engine.Tick(position, playing, rate); return done(); });
        engine.Progress += (id, text) => progress.Enqueue((id, text));
        SubtitleCue[] cues = [new("a", 1, 3, "A"), new("b", 3, 5, "B"), new("c", 6, 8, "C")];
        engine.Load(cues); engine.Tick(0, false, 1);
        check(engine.ReadyCount == 3 && fake.Played.IsEmpty, "Video prepares ahead while paused without playing early");
        engine.Tick(.99, true, 1);
        check(fake.Played.IsEmpty, "Timed speech never starts before its source cue");
        engine.Tick(1, true, 1);
        await ReadbackChecks.Until(() => fake.Active == 1);
        engine.Tick(1.2, false, 1);
        await ReadbackChecks.Until(() => fake.Active == 0);
        check(fake.Canceled == 1, "Pause immediately cancels active Vietnamese playback");
        engine.Tick(1.2, true, 1);
        await UntilTick(1.2, true, 1, () => fake.Active == 1);
        check(fake.Played.Count == 2, "Resume restarts only the current cue, not queued old audio");
        engine.Tick(3.1, true, 1, true);
        await ReadbackChecks.Until(() => fake.Active == 0);
        engine.Tick(3.15, true, 1);
        await UntilTick(3.15, true, 1, () => fake.Active == 1);
        check(fake.Played.Last() == "B" && fake.MaxActive == 1, "Seek forward cancels old audio before starting the new cue");
        engine.Tick(3.3, true, 2);
        await ReadbackChecks.Until(() => fake.Active == 0);
        engine.Tick(3.4, true, 2);
        await UntilTick(3.4, true, 2, () => fake.Active == 1);
        check(fake.Played.Last() == "B" && fake.MaxActive == 1, "Rate change rebuilds current playback deadline without overlap");
        engine.Tick(1.5, true, 1, true);
        await ReadbackChecks.Until(() => fake.Active == 0);
        engine.Tick(1.55, true, 1);
        await UntilTick(1.55, true, 1, () => fake.Active == 1);
        check(fake.Played.Last() == "A", "Seek backward makes previous cues eligible again");
        engine.SetReading(false);
        await ReadbackChecks.Until(() => fake.Active == 0);
        engine.Tick(6.1, true, 1);
        check(fake.Active == 0 && engine.ReadyCount > 0, "Subtitles/preparation remain available with dubbing muted");
        await engine.DisposeAsync();

        fake = new VideoBackend(); engine = new VideoDubEngine(fake);
        engine.Progress += (id, text) => progress.Enqueue((id, text));
        engine.Load([new("long", 0, .3, "Long"), new("next", .3, 1, "Next")]);
        engine.Tick(0, true, 1);
        await ReadbackChecks.Until(() => fake.Active == 0 && fake.Canceled > 0);
        check(progress.Any(x => x.Id == "long" && x.Status.Contains("Cắt giọng")), "Overlong dub is canceled at the source boundary even if the UI clock stalls");
        engine.Tick(.31, true, 1);
        check(fake.MaxActive == 1, "Next cue cannot overlap the overlong dub");
        await engine.DisposeAsync();

        var slow = new VideoBackend { DelayPreparation = true }; engine = new VideoDubEngine(slow);
        progress.Clear(); engine.Progress += (id, text) => progress.Enqueue((id, text));
        engine.Load([new("late", 0, 1, "Late"), new("new", 20, 22, "New")]);
        engine.Tick(0, true, 1);
        engine.Tick(1.1, true, 1);
        check(progress.Any(x => x.Id == "late" && x.Status.Contains("Bỏ đọc")) && slow.Played.IsEmpty, "Missed preparation is marked skipped instead of being played after its cue");
        engine.Tick(20, false, 1, true);
        slow.ReleasePreparation();
        await ReadbackChecks.Until(() => slow.PreparationCanceled > 0);
        engine.Tick(20, false, 1);
        await UntilTick(20, false, 1, () => engine.ReadyCount > 0);
        check(!slow.Played.Any(), "Seek invalidates in-flight preparation; paused new position stays silent");
        await engine.DisposeAsync();

        fake = new VideoBackend(); engine = new VideoDubEngine(fake);
        engine.Load(Enumerable.Range(0, 100).Select(i => new SubtitleCue($"many-{i}", i * 2, i * 2 + 1, "Cue")).ToArray());
        engine.Tick(0, false, 1);
        check(engine.ReadyCount <= 8 && fake.Prepared.Count <= 8, "Preparation bounds RAM to eight look-ahead cues rather than the whole video");
        await engine.DisposeAsync();

        var queue = new ReadbackQueue(1); var skipped = new List<string>(); queue.Skipped += (id, _) => skipped.Add(id);
        var now = DateTimeOffset.UtcNow;
        queue.Enqueue(new("one", "One", "voice", now)); queue.Enqueue(new("two", "Two", "voice", now));
        queue.TryTake(now.AddSeconds(9), out _);
        check(skipped.SequenceEqual(new[] { "one", "two" }), "Live drop events identify both overflowed and expired caption IDs");
        var history = new CaptionState(); history.Apply(new("one", "One", "Một", true)); history.MarkReading("one", "Bỏ đọc");
        check(history.History.Count == 1 && history.History[0].Reading == "Bỏ đọc", "Skipped speech remains visibly marked in caption history");

        check(!BrowserBridge.IsValid(new("bad", double.NaN, false, 1, false)) && !BrowserBridge.IsValid(new("video123", 1, false, 0, false)), "Browser bridge rejects invalid IDs and non-finite/invalid playback clocks");
        await using var bridge = new BrowserBridge();
        var received = new ConcurrentQueue<BrowserSnapshot>(); bridge.Snapshot += received.Enqueue; bridge.Start();
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
        var body = JsonSerializer.Serialize(new BrowserSnapshot("video123", 12.5, false, 1.5, true, [new(1, 3, "English")], "accessible"));
        using var badRequest = new HttpRequestMessage(HttpMethod.Post, "http://127.0.0.1:18765/state") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        using var denied = await http.SendAsync(badRequest);
        check((int)denied.StatusCode == 403 && received.IsEmpty, "Loopback bridge rejects unpaired requests");
        using var request = new HttpRequestMessage(HttpMethod.Post, "http://127.0.0.1:18765/state") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.Add("X-LiveCaption-Token", bridge.Token);
        using var accepted = await http.SendAsync(request);
        check(accepted.IsSuccessStatusCode && received.TryPeek(out var snapshot) && snapshot.Position == 12.5 && snapshot.Seeking && snapshot.Rate == 1.5, "Paired browser state carries actual position, seek and speed over real loopback HTTP");
    }

    private sealed class VideoBackend : IVideoPreparation
    {
        public ConcurrentQueue<string> Prepared { get; } = new();
        public ConcurrentQueue<string> Played { get; } = new();
        public bool DelayPreparation;
        private readonly TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Active, MaxActive, Canceled, PreparationCanceled;
        public void ReleasePreparation() => gate.TrySetResult();
        public async Task<PreparedCue> PrepareAsync(SubtitleCue cue, CancellationToken token)
        {
            try { if (DelayPreparation) await gate.Task.WaitAsync(token); }
            catch (OperationCanceledException) { Interlocked.Increment(ref PreparationCanceled); throw; }
            Prepared.Enqueue(cue.Id); return new(cue, cue.English, Encoding.UTF8.GetBytes(cue.English));
        }
        public async Task PlayAsync(byte[] audio, CancellationToken token)
        {
            int count = Interlocked.Increment(ref Active); MaxActive = Math.Max(MaxActive, count);
            Played.Enqueue(Encoding.UTF8.GetString(audio));
            try { await Task.Delay(Timeout.Infinite, token); }
            catch (OperationCanceledException) { Interlocked.Increment(ref Canceled); throw; }
            finally { Interlocked.Decrement(ref Active); }
        }
    }
}

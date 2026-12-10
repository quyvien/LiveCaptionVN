using System.Collections.Concurrent;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using LiveCaptionVN;

internal static class VideoChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        await VoiceSampleBridgeAsync(check);
        // The worker keeps 8 cloned voices; the app must forget the same ones, or a dropped voice fails every cue.
        var names = new SpeakerVoiceNames();
        for (int i = 0; i < 9; i++) names.Add($"speaker:{i:x12}");
        check(!names.Contains($"speaker:{0:x12}") && names.Contains($"speaker:{8:x12}") && names.Contains($"speaker:{1:x12}")
              && SpeakerVoiceNames.Capacity == 8, "The app forgets the oldest cloned voice after 8, like the worker");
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
        int canceledBeforeSeek = fake.Canceled;
        engine.Tick(3.1, true, 1, true);
        // B may start in this Tick (if A's cancellation completes inline) or in the next one.
        await UntilTick(3.15, true, 1, () => fake.Canceled > canceledBeforeSeek && fake.Active == 1 && fake.Played.Last() == "B");
        check(fake.MaxActive == 1, "Seek forward cancels old audio before starting the new cue");
        // Rate change and seek back restart a cue at once when the old playback's cancellation
        // completes inline, otherwise on the next Tick. Waiting for Active == 0 in between would sit
        // out the restarted cue's own deadline, after which the cue is spent and never plays again.
        int canceledBeforeRate = fake.Canceled, playedBeforeRate = fake.Played.Count;
        engine.Tick(3.3, true, 2);
        await UntilTick(3.4, true, 2, () => fake.Canceled > canceledBeforeRate && fake.Played.Count > playedBeforeRate && fake.Active == 1);
        check(fake.Played.Last() == "B" && fake.MaxActive == 1, "Rate change rebuilds current playback deadline without overlap");
        int canceledBeforeBack = fake.Canceled;
        engine.Tick(1.5, true, 1, true);
        await UntilTick(1.55, true, 1, () => fake.Canceled > canceledBeforeBack && fake.Active == 1 && fake.Played.Last() == "A");
        check(fake.MaxActive == 1, "Seek backward makes previous cues eligible again");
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

        // YouTube full track: auto-caption words and uploaded lines become sentence cues.
        BrowserCue Word(double start, double end, string text) => new(start, end, text);
        var grouped = YouTubeTrack.ToCues([Word(1, 1.3, "hello"), Word(1.3, 1.6, "and"), Word(1.6, 9, "welcome."),
            Word(9.5, 9.8, "[Music]"), Word(12, 12.4, "no"), Word(12.4, 12.8, "punctuation"), Word(14.5, 15, "after"),
            Word(15, 15.5, "a"), Word(15.5, 16, "pause")], "t");
        check(grouped.Count == 3 && grouped[0].English == "hello and welcome." && grouped[0].Start == 1
              && grouped[0].End < 3.2 && grouped[1].English == "no punctuation" && grouped[2].English == "after a pause",
            "YouTube track groups words by sentence end and pause, skips [Music], and caps a window-long last word");
        var longRun = YouTubeTrack.ToCues(Enumerable.Range(0, 60).Select(i => Word(i * .25, i * .25 + .25, "word")), "t");
        check(longRun.Count >= 3 && longRun.All(x => x.English.Split(' ').Length <= 28 && x.End - x.Start <= 8.3),
            "Unpunctuated auto captions split at 28 words or 8 seconds");
        var lines = YouTubeTrack.ToCues([Word(0, 2, "First line of"), Word(2, 4, "the sentence."), Word(4.2, 6, "Next &amp; last")], "t");
        check(lines.Count == 2 && lines[0].English == "First line of the sentence." && lines[1].English == "Next & last",
            "Uploaded caption lines merge into one sentence and decode entities");

        var staged = new StagedBackend();
        engine = new VideoDubEngine(staged);
        string? shown = null;
        engine.Caption += update => { if (update.IsFinal) shown = update.Vietnamese; };
        engine.Load(Enumerable.Range(0, 40).Select(i => new SubtitleCue($"s-{i}", i * 10, i * 10 + 4, $"Cue {i}")).ToArray());
        await UntilTick(0, false, 1, () => engine.TranslatedCount == 40);
        check(staged.Synthesized.Count <= 8 && staged.Translated.Count == 40,
            "Staged backend translates the whole source while audio stays in the 8-cue window");
        check(staged.Translated.Take(5).SequenceEqual(["s-0", "s-1", "s-2", "s-3", "s-4"]),
            "Look-ahead translation starts with the nearest cues");
        engine.Tick(300, false, 1, true);
        engine.Tick(301, false, 1);
        check(shown == "VI Cue 30" && staged.Translated.Count == 40,
            "After a far seek the cue shows its pre-translated text at once, without translating again");
        await engine.DisposeAsync();

        // Found in a real run: slow VieNeu synthesis must not hold back look-ahead translation.
        staged = new StagedBackend { SynthesisGate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        engine = new VideoDubEngine(staged);
        engine.Load(Enumerable.Range(0, 40).Select(i => new SubtitleCue($"g-{i}", i * 10, i * 10 + 4, $"Cue {i}")).ToArray());
        await UntilTick(0, true, 1, () => engine.TranslatedCount == 40);
        check(staged.Synthesized.Count == 1 && engine.ReadyCount == 0,
            "Look-ahead translation reaches the end while the first synthesis is still running");
        staged.SynthesisGate.TrySetResult();
        await UntilTick(0, true, 1, () => engine.ReadyCount >= 5);
        check(staged.Translated.Count == 40, "Audio preparation reuses look-ahead translations instead of translating again");
        await engine.DisposeAsync();

        // A translator that takes several sentences per pass gets the look-ahead eight at a time.
        var batched = new BatchedBackend();
        engine = new VideoDubEngine(batched);
        engine.Load(Enumerable.Range(0, 40).Select(i => new SubtitleCue($"b-{i}", i * 10, i * 10 + 4, $"Cue {i}")).ToArray());
        await UntilTick(0, false, 1, () => engine.TranslatedCount == 40);
        check(batched.Batches.Count == 5 && batched.Batches.All(size => size == VideoDubEngine.AheadBatch) && batched.Single == 0,
            "Look-ahead translation sends eight sentences per model pass to a batch translator");
        await engine.DisposeAsync();
        // A failing pass falls back to one sentence at a time, so one bad sentence does not fail its neighbours.
        batched = new BatchedBackend { FailBatch = true, FailId = "f-3" };
        engine = new VideoDubEngine(batched);
        engine.Load(Enumerable.Range(0, 8).Select(i => new SubtitleCue($"f-{i}", i * 10, i * 10 + 4, $"Cue {i}")).ToArray());
        await UntilTick(0, false, 1, () => engine.TranslatedCount == 7);
        // (The audio window asks for the bad sentence again to report it, so it may be tried more than once.)
        check(batched.Single >= 8 && engine.TranslatedCount == 7 && batched.Batches.IsEmpty,
            "A failed batch is retried sentence by sentence; only the bad one is left out");
        await engine.DisposeAsync();
        var sequential = new BrowserTrackPreparation((cue, _) => Task.FromResult("VI " + cue.English), new TempoAudio(), () => "voice");
        check((await sequential.TranslateManyAsync([new("a", 0, 1, "One"), new("b", 1, 2, "Two")], CancellationToken.None)) is ["VI One", "VI Two"],
            "A track translator without batches still answers a batch, one sentence at a time, in order");

        var tempoAudio = new TempoAudio();
        var trackBackend = new BrowserTrackPreparation((cue, _) => Task.FromResult(cue.English), tempoAudio, () => "voice");
        await trackBackend.PlayAsync(Wave(2.4), 2, CancellationToken.None);
        await trackBackend.PlayAsync(Wave(10), 2, CancellationToken.None);
        await trackBackend.PlayAsync(Wave(1), 2, CancellationToken.None);
        check(tempoAudio.Tempos.Count == 3 && Math.Abs(tempoAudio.Tempos[0] - 1.2) < .01
              && tempoAudio.Tempos[1] == BrowserTrackPreparation.MaxTempo && tempoAudio.Tempos[2] == 1,
            "Track dub speeds up to fit its slot, capped at 1.35x; short audio plays at normal speed");

        var queue = new ReadbackQueue(1); var skipped = new List<string>(); queue.Skipped += (id, _) => skipped.Add(id);
        var now = DateTimeOffset.UtcNow;
        queue.Enqueue(new("one", "One", "voice", now)); queue.Enqueue(new("two", "Two", "voice", now));
        queue.TryTake(now.AddSeconds(9), out _);
        check(skipped.SequenceEqual(new[] { "one", "two" }), "Live drop events identify both overflowed and expired caption IDs");
        var history = new CaptionState(); history.Apply(new("one", "One", "Một", true)); history.MarkReading("one", "Bỏ đọc");
        check(history.History.Count == 1 && history.History[0].Reading == "Bỏ đọc", "Skipped speech remains visibly marked in caption history");

        check(!BrowserBridge.IsValid(new("bad", double.NaN, false, 1, false)) && !BrowserBridge.IsValid(new("video123", 1, false, 0, false)), "Browser bridge rejects invalid IDs and non-finite/invalid playback clocks");
        check(BrowserBridge.IsValid(new("video123", 1, false, 1, false, Pitch: [new(0.5, 212)]))
            && !BrowserBridge.IsValid(new("video123", 1, false, 1, false, Pitch: [new(0.5, 9000)]))
            && !BrowserBridge.IsValid(new("video123", 1, false, 1, false, Pitch: [new(double.NaN, 200)]))
            && !BrowserBridge.IsValid(new("video123", 1, false, 1, false, Pitch: Enumerable.Repeat(new BrowserPitch(1, 200), 401).ToArray())),
            "Browser bridge accepts bounded speaker pitch and rejects out-of-range values");

        // Automatic voice follows the speaker's pitch, with a gap so one speaker does not flip.
        static BrowserPitch[] Voiced(double from, double to, double hz)
            => Enumerable.Range(0, (int)Math.Round((to - from) / .25)).Select(i => new BrowserPitch(from + i * .25, hz)).ToArray();
        var gender = new VoiceGenderTracker();
        check(!gender.Add(Voiced(0, 2, 120)) && gender.Female is null && gender.Voice == VieNeuReadbackAudio.DefaultVoice,
            "Voice tracker waits for 10 voiced frames before deciding");
        check(gender.Add(Voiced(2, 3, 125)) && gender.Female == false, "A low-pitched speaker selects the male voice");
        check(!gender.Add(Voiced(3, 7, 165)) && gender.Female == false, "Pitch near the boundary keeps the current voice");
        check(gender.Add(Voiced(7, 12, 215)) && gender.Female == true && gender.Voice == VieNeuReadbackAudio.FemaleVoice,
            "A woman speaking for about five voiced seconds switches to the female voice");
        check(!gender.Add(Voiced(12, 13, 120)) && gender.Female == true, "A second of a low voice does not switch back");

        // Background music reads as a high "voice" (about 260 Hz, measured with the extension's detector on a
        // real song). One man talking over music used to flip between voices every few seconds.
        var overMusic = new VoiceGenderTracker();
        bool flipped = false;
        for (double at = 0; at < 120; at += 4.5)
        {
            flipped |= overMusic.Add(Voiced(at, at + 2.5, 118)) && overMusic.Female == true;
            flipped |= overMusic.Add(Voiced(at + 2.5, at + 4.5, 260)) && overMusic.Female == true;
        }
        check(!flipped && overMusic.Female == false,
            "One man talking with music between his sentences keeps the male voice for the whole video");

        // After a seek the frames before it belong to whoever spoke there: a new speaker is judged on fresh frames.
        var later = new VoiceGenderTracker();
        later.Add(Voiced(0, 8, 120));
        later.Seeked();
        check(later.Add(Voiced(60, 63, 215)) && later.Female == true,
            "After a forward seek, three seconds of a woman's voice switch to the female voice");

        // A long silence is not a seek: the same man usually speaks again, so a music cue after it must not switch.
        var pause = new VoiceGenderTracker();
        pause.Add(Voiced(0, 8, 120));
        check(!pause.Add(Voiced(40, 43, 260)) && pause.Female == false,
            "Three seconds of music after a 30-second silence keep the male voice");

        // At 2× playback, frames are sparse on the video clock; a short music break must still not switch.
        var fast = new VoiceGenderTracker();
        fast.Add(Enumerable.Range(0, 24).Select(i => new BrowserPitch(i * 4, 118)).ToArray());
        check(!fast.Add(Voiced(96, 100, 260)) && fast.Female == false,
            "A sparse male speaker (fast playback) keeps his voice through four seconds of music");
        gender.Reset();
        check(gender.Female is null && gender.MedianHz is null, "A new video starts with no voice decision");

        // After the speaker changes, upcoming audio is made again with the new voice. The old audio stays
        // until the new one is ready (a voice change never skips a sentence), and cues due within
        // RevoiceLead seconds keep their audio.
        string speaker = VieNeuReadbackAudio.DefaultVoice;
        var voicedBackend = new VoicedBackend { Voice = () => speaker };
        var revoice = new VideoDubEngine(voicedBackend) { CurrentVoice = () => speaker };
        revoice.Load([new("a", 1, 2, "One."), new("d", 3, 4, "Soon."), new("b", 8, 9, "Two."), new("c", 12, 13, "Three.")]);
        for (int i = 0; i < 200 && revoice.ReadyCount < 4; i++) { revoice.Tick(0, false, 1); await Task.Delay(10); }
        check(revoice.ReadyCount == 4 && voicedBackend.Made.All(x => x.Voice == VieNeuReadbackAudio.DefaultVoice), "Track cues are first prepared with the current voice");
        voicedBackend.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        speaker = VieNeuReadbackAudio.FemaleVoice;
        for (int i = 0; i < 5; i++) { revoice.Tick(1.5, false, 1); await Task.Delay(10); }
        check(revoice.ReadyCount == 4 && revoice.Revoiced == 0, "While the new voice is being made, the old audio stays ready to read");
        voicedBackend.Gate.TrySetResult();
        for (int i = 0; i < 200 && revoice.Revoiced < 2; i++) { revoice.Tick(1.5, false, 1); await Task.Delay(10); }
        var lastVoice = voicedBackend.Made.GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.Last().Voice);
        check(revoice.Revoiced == 2 && lastVoice["b"] == VieNeuReadbackAudio.FemaleVoice && lastVoice["c"] == VieNeuReadbackAudio.FemaleVoice
            && voicedBackend.Made.Count(x => x.Id is "a" or "d") == 2,
            "Cues 5 s or more ahead are made again with the new voice; the cue due now and the next one within 5 s keep theirs");
        voicedBackend.FailFor = VieNeuReadbackAudio.DefaultVoice; voicedBackend.Gate = null;
        speaker = VieNeuReadbackAudio.DefaultVoice;
        for (int i = 0; i < 30; i++) { revoice.Tick(1.5, false, 1); await Task.Delay(10); }
        check(revoice.ReadyCount == 4 && revoice.Revoiced == 2 && voicedBackend.Failures == 2,
            "A failed re-voice keeps the old audio, reports no preparation error and is not retried every tick");
        await revoice.DisposeAsync();
        check(BrowserBridge.IsValid(new("netflix-81234567", 1, false, 1, false)) && BrowserBridge.IsValid(new("coursera-AbC12", 1, false, 1, false))
            && BrowserSites.Name("netflix-81234567") == "Netflix" && BrowserSites.Name("udemy-1234567") == "Udemy"
            && BrowserSites.Name("coursera-AbC12") == "Coursera" && BrowserSites.Name("dQw4w9WgXcQ") == "YouTube",
            "Browser bridge accepts Netflix/Udemy/Coursera ids and names the site");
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

    private static byte[] Wave(double seconds)
    {
        using var stream = new System.IO.MemoryStream();
        using (var writer = new NAudio.Wave.WaveFileWriter(stream, new NAudio.Wave.WaveFormat(16000, 16, 1)))
            writer.Write(new byte[(int)(seconds * 16000) * 2]);
        return stream.ToArray();
    }
    private sealed class TempoAudio : ITempoReadbackAudio
    {
        public List<double> Tempos { get; } = [];
        public Task<byte[]> SynthesizeAsync(string text, string voice, CancellationToken token) => Task.FromResult(Array.Empty<byte>());
        public Task PlayAsync(byte[] pcm, CancellationToken token) { Tempos.Add(1); return Task.CompletedTask; }
        public Task PlayAsync(byte[] pcm, double tempo, CancellationToken token) { Tempos.Add(tempo); return Task.CompletedTask; }
    }
    private sealed class StagedBackend : IStagedVideoPreparation
    {
        public ConcurrentQueue<string> Translated { get; } = new();
        public ConcurrentQueue<string> Synthesized { get; } = new();
        public async Task<string> TranslateAsync(SubtitleCue cue, CancellationToken token)
        {
            await Task.Yield();
            Translated.Enqueue(cue.Id); return "VI " + cue.English;
        }
        public async Task<PreparedCue> PrepareAsync(SubtitleCue cue, CancellationToken token)
            => await PrepareAsync(cue, await TranslateAsync(cue, token), token);
        public TaskCompletionSource? SynthesisGate;
        public async Task<PreparedCue> PrepareAsync(SubtitleCue cue, string vietnamese, CancellationToken token)
        {
            Synthesized.Enqueue(cue.Id);
            if (SynthesisGate is { } gate) await gate.Task.WaitAsync(token);
            return new PreparedCue(cue, vietnamese, Encoding.UTF8.GetBytes(vietnamese));
        }
        public Task PlayAsync(byte[] audio, CancellationToken token) => Task.CompletedTask;
        public Task PlayAsync(byte[] audio, double slotSeconds, CancellationToken token) => Task.CompletedTask;
    }
    // "Giọng người nói": the extension posts ~8 s of 16 kHz int16 speech to /voice-sample.
    static async Task VoiceSampleBridgeAsync(Action<bool, string> check)
    {
        static string Pcm(double seconds, int extra = 0) => Convert.ToBase64String(new byte[(int)(seconds * 16000) * 2 + extra]);
        var session = Guid.NewGuid();
        var good = new BrowserVoiceSample(session, "video123", 16000, Pcm(8));
        check(BrowserBridge.IsValid(good, out var pcm) && pcm.Length == 8 * 16000 * 2, "A 16 kHz, 8-second voice sample is valid");
        check(!BrowserBridge.IsValid(good with { Pcm = Pcm(2) }, out _) && !BrowserBridge.IsValid(good with { Pcm = Pcm(13) }, out _)
              && !BrowserBridge.IsValid(good with { SampleRate = 44100 }, out _) && !BrowserBridge.IsValid(good with { Pcm = Pcm(8, 1) }, out _)
              && !BrowserBridge.IsValid(good with { SessionId = Guid.Empty }, out _) && !BrowserBridge.IsValid(good with { VideoId = "x" }, out _)
              && !BrowserBridge.IsValid(good with { Pcm = "not base64!" }, out _),
            "Voice samples shorter than 3 s, longer than 12 s, not 16 kHz, odd-sized, sessionless, badly named or not base64 are refused");

        BrowserBridge bridge;
        try { bridge = new BrowserBridge(); bridge.Start(); }
        catch (System.Net.Sockets.SocketException) { check(true, "SKIP voice-sample bridge checks: port 18765 is in use (is the app running?)"); return; }
        await using var owned = bridge;
        var received = new List<(BrowserVoiceSample Sample, byte[] Pcm)>();
        bridge.VoiceSample += (sample, bytes) => received.Add((sample, bytes));
        using var http = new HttpClient();
        async Task<(int Status, string Body)> Post(string path, string json, string? token = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "http://127.0.0.1:18765" + path)
            { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            request.Headers.Add("X-LiveCaption-Token", token ?? bridge.Token);
            using var response = await http.SendAsync(request);
            return ((int)response.StatusCode, await response.Content.ReadAsStringAsync());
        }
        static string Json(BrowserVoiceSample sample) => JsonSerializer.Serialize(new
            { sessionId = sample.SessionId, videoId = sample.VideoId, sampleRate = sample.SampleRate, pcm = sample.Pcm });
        bridge.CurrentSession = session;
        check((await Post("/voice-sample", Json(good), "wrong")).Status == 403 && received.Count == 0, "A voice sample with the wrong pairing code is refused");
        check((await Post("/voice-sample", Json(good with { Pcm = Pcm(40) }))).Status == 403 && received.Count == 0, "A voice sample over 1 MB is refused");
        check((await Post("/voice-sample", Json(good with { SessionId = Guid.NewGuid() }))).Status == 410 && received.Count == 0,
            "A voice sample from another session gets 410 and changes nothing");
        bridge.EndSession(session);
        check((await Post("/voice-sample", Json(good))).Status == 410 && received.Count == 0, "A voice sample for an ended session gets 410");
        bridge.EndSession(Guid.Empty);
        check((await Post("/voice-sample", Json(good))).Status == 200 && received.Count == 1 && received[0].Pcm.Length == 8 * 16000 * 2
              && received[0].Sample.VideoId == "video123", "A valid voice sample is accepted once with its decoded audio");
        string state = JsonSerializer.Serialize(new { sessionId = session, started = true });
        check((await Post("/state", state)).Body == "{}", "/state answers {} while no voice sample is wanted");
        bridge.WantVoiceSample = true;
        check((await Post("/state", state)).Body == "{\"voiceSample\":true}", "/state asks for a voice sample while one is wanted");
    }
    private sealed class BatchedBackend : IStagedVideoPreparation, IBatchTranslation
    {
        public ConcurrentQueue<int> Batches { get; } = new();
        public int Single;
        public bool FailBatch;
        public string? FailId;
        public Task<IReadOnlyList<string>> TranslateManyAsync(IReadOnlyList<SubtitleCue> cues, CancellationToken token)
        {
            if (FailBatch) throw new UserMessageException("batch failed");
            Batches.Enqueue(cues.Count);
            return Task.FromResult<IReadOnlyList<string>>(cues.Select(cue => "VI " + cue.English).ToArray());
        }
        public Task<string> TranslateAsync(SubtitleCue cue, CancellationToken token)
        {
            Interlocked.Increment(ref Single);
            return cue.Id == FailId ? throw new UserMessageException("bad sentence") : Task.FromResult("VI " + cue.English);
        }
        public async Task<PreparedCue> PrepareAsync(SubtitleCue cue, CancellationToken token)
            => await PrepareAsync(cue, await TranslateAsync(cue, token), token);
        public Task<PreparedCue> PrepareAsync(SubtitleCue cue, string vietnamese, CancellationToken token)
            => Task.FromResult(new PreparedCue(cue, vietnamese, Encoding.UTF8.GetBytes(vietnamese)));
        public Task PlayAsync(byte[] audio, CancellationToken token) => Task.CompletedTask;
        public Task PlayAsync(byte[] audio, double slotSeconds, CancellationToken token) => Task.CompletedTask;
    }
    private sealed class VoicedBackend : IStagedVideoPreparation
    {
        public Func<string> Voice { get; init; } = () => VieNeuReadbackAudio.DefaultVoice;
        public ConcurrentQueue<(string Id, string Voice)> Made { get; } = new();
        public Task<string> TranslateAsync(SubtitleCue cue, CancellationToken token) => Task.FromResult("VI " + cue.English);
        public async Task<PreparedCue> PrepareAsync(SubtitleCue cue, CancellationToken token)
            => await PrepareAsync(cue, await TranslateAsync(cue, token), token);
        public TaskCompletionSource? Gate;
        public string? FailFor;
        public int Failures;
        public async Task<PreparedCue> PrepareAsync(SubtitleCue cue, string vietnamese, CancellationToken token)
        {
            string voice = Voice();
            if (Gate is { } gate) await gate.Task.WaitAsync(token);
            if (voice == FailFor) { Interlocked.Increment(ref Failures); throw new InvalidOperationException("synthesis failed"); }
            Made.Enqueue((cue.Id, voice));
            return new PreparedCue(cue, vietnamese, Encoding.UTF8.GetBytes(vietnamese), voice);
        }
        public Task PlayAsync(byte[] audio, CancellationToken token) => Task.CompletedTask;
        public Task PlayAsync(byte[] audio, double slotSeconds, CancellationToken token) => Task.CompletedTask;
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

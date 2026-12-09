using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows;
using LiveCaptionVN;

internal static class BrowserUiSmoke
{
    public static void Run(bool real = false)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Dispatcher.InvokeAsync(async () =>
            {
                var backend = new FakeYouTubeAudio();
                var oldStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var oldCanceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                // Each translated text with the source language the window passed along.
                var translated = new System.Collections.Concurrent.ConcurrentQueue<(string Text, string? Language)>();
                var window = real ? new VideoWindow() : new VideoWindow(null, () => (async (cue, token) =>
                {
                    translated.Enqueue((cue.English, cue.Language));
                    if (cue.English.StartsWith("This sentence", StringComparison.Ordinal))
                    {
                        oldStarted.TrySetResult();
                        try { await Task.Delay(Timeout.Infinite, token); }
                        catch (OperationCanceledException) { oldCanceled.TrySetResult(); throw; }
                    }
                    return cue.English == "Go go now." ? "rất, rất quan trọng" : "Bản dịch thử: " + cue.English;
                }, backend));
                try
                {
                    window.Show();
                    window.ConnectBrowser();
                    using var http = new HttpClient();
                    http.DefaultRequestHeaders.Add("X-LiveCaption-Token", window.BrowserToken);
                    var session = Guid.NewGuid();
                    async Task Send(object value, System.Net.HttpStatusCode expected = System.Net.HttpStatusCode.OK)
                    {
                        using var body = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json");
                        using var response = await http.PostAsync("http://127.0.0.1:18765/state", body);
                        if (response.StatusCode != expected)
                            throw new Exception($"HTTP {response.StatusCode}; expected {expected}.");
                    }
                    async Task Until(Func<bool> predicate, Func<Task>? heartbeat = null)
                    {
                        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(real ? 130 : 50));
                        while (!predicate())
                        {
                            if (heartbeat is not null) await heartbeat();
                            await Task.Delay(120, timeout.Token);
                        }
                    }
                    Task Sample(string status, int generation, bool paused, params BrowserLiveCue[] cues) =>
                        Send(new BrowserSnapshot("video123", 5, paused, 1, false, CaptionStatus: status,
                            SessionId: session, Generation: generation, LiveCaptions: cues));
                    await Send(new { sessionId = session, started = true });
                    await Sample("enable", 1, true);
                    await Until(() => window.BrowserSourceStatus.Contains("Bật phụ đề (CC)"));
                    await Sample("waiting", 1, true);
                    await Until(() => window.BrowserSourceStatus.Contains("Đang chờ phụ đề"));
                    var warmup = new BrowserLiveCue(1, "The captions are ready.", 3);
                    await Until(() => window.CaptionHistory.Count == 1, () => Sample("waiting", 1, true, warmup));
                    var cue = new BrowserLiveCue(2, "Hello and welcome to the program.", 4);
                    if (real)
                    {
                        // Wait for both first-time model loads, then use a fresh playback epoch.
                        await Until(() => window.CaptionHistory.Any(x => x.Reading == "Đã đọc" || x.Reading.StartsWith("Bỏ đọc", StringComparison.Ordinal)),
                            () => Sample("active", 1, false, cue));
                        cue = cue with { Id = 3, Text = "John Smith used Codex and Claude to review 25 changes." };
                        await Until(() => window.CaptionHistory.Any(x => x.English == cue.Text && x.Reading == "Đã đọc"),
                            () => Sample("active", 1, false, cue));
                        var row = window.CaptionHistory.Single(x => x.English == cue.Text);
                        if (!new[] { "John Smith", "Codex", "Claude", "25" }.All(row.Vietnamese.Contains))
                            throw new Exception("Missing name or number in the local translation.");
                        cue = cue with { Id = 4, Text = "Claude Code, Gemini CLI," };
                        await Until(() => window.CaptionHistory.Any(x => x.English == cue.Text && x.Reading == "Đã đọc"),
                            () => Sample("active", 1, false, cue));
                        var names = window.CaptionHistory.Single(x => x.English == cue.Text).Vietnamese;
                        if (!new[] { "Claude Code", "Gemini CLI" }.All(name =>
                            System.Text.RegularExpressions.Regex.Matches(names, name).Count == 1))
                            throw new Exception("The terminology sample should contain each name once.");
                        Console.WriteLine("PASS YouTube WPF loopback: real local translation (" + window.TranslatorName + ") and VieNeu-TTS real playback completed.");
                        Console.WriteLine(row.Vietnamese);
                        Console.WriteLine(names);
                        return;
                    }
                    await Until(() => window.CaptionHistory.Any(x => x.Reading == "Đã đọc"), () => Sample("active", 1, false, cue));
                    if (window.CaptionHistory.Count != 2 || window.CaptionHistory[0].Vietnamese == cue.Text)
                        throw new Exception("Expected one translated caption, even after repeated relay samples.");
                    if (backend.Voices.Single() != "Xuân Vĩnh") throw new Exception("Unexpected preset.");
                    Console.WriteLine("PASS YouTube WPF loopback: one start, CC off/on, fake translation and preset playback; replayed samples deduplicated.");
                    var old = new BrowserLiveCue(3, "This sentence belongs to the old video position.", 4.5);
                    await Sample("active", 1, false, old);
                    await oldStarted.Task.WaitAsync(TimeSpan.FromSeconds(3));
                    await Sample("waiting", 2, true);
                    await oldCanceled.Task.WaitAsync(TimeSpan.FromSeconds(3));
                    backend.BlockPlayback = true;
                    await Until(() => backend.PlaybackStarted.Task.IsCompleted,
                        () => Sample("active", 2, false, cue with { Id = 1, Observed = 4.9 }));
                    int spokenBeforeSeek = backend.Spoken.Count;
                    int createdBeforeNext = backend.Voices.Count;
                    await Sample("active", 2, false, new BrowserLiveCue(2, "Audio for the next caption.", 5));
                    await Until(() => backend.Voices.Count == createdBeforeNext + 1);
                    if (backend.Spoken.Count != spokenBeforeSeek)
                        throw new Exception("Prefetch should synthesize the next cue while playback remains serial.");
                    await Sample("waiting", 3, true);
                    await backend.PlaybackCanceled.Task.WaitAsync(TimeSpan.FromSeconds(3));
                    if (backend.Spoken.Count != spokenBeforeSeek)
                        throw new Exception("Seeking must discard the prefetched cue.");
                    backend.BlockPlayback = false;
                    backend.Fail = true;
                    var next = new BrowserLiveCue(1, "A new video can still show captions.", 1);
                    Task NextVideo() => Send(new BrowserSnapshot("nextvid1", 2, false, 1, false,
                        CaptionStatus: "active", SessionId: session, Generation: 4, LiveCaptions: [next]));
                    await Until(() => window.CaptionHistory.Any(x => x.Reading == "Lỗi đọc"), NextVideo);
                    if (window.CaptionHistory.Single().English != next.Text)
                        throw new Exception("Old history survived video change or missing translation after TTS failure.");
                    await Send(new { sessionId = session, stopped = true });
                    await window.StopAsync();
                    await Send(new BrowserSnapshot("video123", 5, false, 1, false, SessionId: session,
                        Generation: 2, LiveCaptions: [old]), System.Net.HttpStatusCode.Gone);
                    await Task.Delay(300);
                    if (window.CaptionHistory.Count != 1) throw new Exception("An old caption reached the UI after seek/stop.");
                    session = Guid.NewGuid();
                    backend.Fail = false;
                    await Send(new { sessionId = session, started = true });
                    var again = cue with { Id = 1, Text = "Go go now." };
                    int voiceRequests = backend.Voices.Count;
                    await Until(() => window.CaptionHistory.Count(x => x.Reading == "Đã đọc") == 2,
                        () => Sample("active", 1, false, again, again with { Id = 2, Observed = 4.9 }));
                    if (window.CaptionHistory.Count != 2 || window.CaptionHistory.Any(x => x.English != again.Text)
                        || backend.Voices.Count != voiceRequests + 2 || !backend.Spoken.TakeLast(2).All(text => text == "rất, rất quan trọng"))
                        throw new Exception("Restart must read each fresh cue once, including identical words at distinct times.");
                    var prefix = new BrowserLiveCue(3, "I think", 5);
                    var continuation = new BrowserLiveCue(4, "this will work", 5.2, Continues: 3);
                    backend.BlockNextSynthesis();
                    await Sample("active", 1, false, prefix);
                    await backend.SynthesisStarted.Task.WaitAsync(TimeSpan.FromSeconds(3));
                    await Sample("active", 1, false, prefix, continuation);
                    await Until(() => window.CaptionHistory.Any(x => x.English == "I think this will work"));
                    backend.ReleaseSynthesis();
                    await Until(() => window.CaptionHistory.Any(x => x.English == "I think this will work" && x.Reading == "Đã đọc"));
                    if (backend.Spoken.Where(x => x.Contains("I think")).Single() != "Bản dịch thử: I think this will work")
                        throw new Exception("A prefetched prefix must be replaced by the complete sentence.");

                    await Until(() => window.CaptionHistory.Any(x => x.English == "I think" && x.Reading == "Đã đọc"),
                        () => Sample("active", 2, false, prefix with { Id = 1 }));
                    await Until(() => window.CaptionHistory.Any(x => x.English == "this will work" && x.Reading == "Đã đọc"),
                        () => Sample("active", 2, false, continuation with { Id = 2, Continues = 1 }));
                    if (!backend.Spoken.TakeLast(2).SequenceEqual(["Bản dịch thử: I think", "Bản dịch thử: this will work"]))
                        throw new Exception("When the prefix was played, only its continuation should play.");
                    // Full track: one snapshot carries the player's caption track; the window then follows the clock.
                    BrowserCue[] track = [new(1, 1.3, "Pre"), new(1.3, 1.6, "translated"), new(1.6, 6, "track."),
                        new(2.4, 2.8, "Second"), new(2.8, 6, "sentence.")];
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    Task TrackSample(BrowserCue[]? captions = null, params BrowserLiveCue[] live) =>
                        Send(new BrowserSnapshot("trackvid1", .9 + clock.Elapsed.TotalSeconds, false, 1, false, captions,
                            "active", session, Generation: 9, LiveCaptions: live));
                    await TrackSample(track);
                    await Until(() => window.BrowserSourceStatus.Contains("Đã nhận toàn bộ phụ đề (2 câu)"), () => TrackSample());
                    await Until(() => window.CaptionHistory.Count(x => x.Reading == "Đã đọc") == 2,
                        () => TrackSample(null, new BrowserLiveCue(1, "On-screen duplicate.", 1)));
                    if (window.CaptionHistory.Any(x => x.English == "On-screen duplicate.")
                        || !window.CaptionHistory.Select(x => x.Vietnamese).Order().SequenceEqual(
                            ["Bản dịch thử: Pre translated track.", "Bản dịch thử: Second sentence."]))
                        throw new Exception("Track mode must read the pre-translated track once and ignore on-screen captions: " + string.Join(" | ", window.CaptionHistory.Select(x => $"{x.English}=>{x.Vietnamese} [{x.Reading}]")));
                    Console.WriteLine("PASS YouTube WPF loopback: full caption track is grouped, pre-translated, read on the YouTube clock; on-screen captions ignored.");

                    // Subtitle language switch: an English track is loaded, then the viewer picks Japanese, which has
                    // no full track yet. The English track is dropped and the Japanese on-screen captions take over.
                    Task LanguageSample(string? language, BrowserCue[]? captions = null, params BrowserLiveCue[] live) =>
                        Send(new BrowserSnapshot("trackvid1", .9 + clock.Elapsed.TotalSeconds, false, 1, false, captions,
                            "active", session, Generation: 9, LiveCaptions: live, CaptionLanguage: language));
                    BrowserCue[] english = [new(30, 31, "An English line.")];
                    await LanguageSample("en", english);
                    await Until(() => window.BrowserTrackLoaded && window.BrowserSourceStatus.Contains("Đã nhận toàn bộ phụ đề (1 câu)"),
                        () => LanguageSample("en"));
                    await LanguageSample("en-US");
                    await Task.Delay(300);
                    if (!window.BrowserTrackLoaded)
                        throw new Exception("A snapshot in the track's own language (en-US for en) must keep the track.");
                    await LanguageSample(null);
                    await Task.Delay(300);
                    if (!window.BrowserTrackLoaded)
                        throw new Exception("A snapshot that names no language must keep the track.");
                    var japanese = new BrowserLiveCue(5, "また会いましたね。", 2, Language: "ja");
                    await LanguageSample("ja", null, japanese);
                    await Until(() => !window.BrowserTrackLoaded);
                    if (!window.StatusText.Contains("Đã đổi phụ đề sang tiếng Nhật"))
                        throw new Exception("The switch must be explained: " + window.StatusText);
                    await Until(() => window.CaptionHistory.Any(x => x.English == japanese.Text && x.Vietnamese == "Bản dịch thử: " + japanese.Text),
                        () => LanguageSample("ja", null, japanese));
                    if (!translated.Any(x => x.Text == japanese.Text && x.Language == "ja"))
                        throw new Exception("The on-screen Japanese caption must be translated as Japanese.");
                    // The Japanese file arrives: the window goes back to the full, pre-translated track.
                    BrowserCue[] jaTrack = [new(40, 41, "日本語の字幕です。")];
                    await LanguageSample("ja", jaTrack);
                    await Until(() => window.BrowserTrackLoaded && window.BrowserSourceStatus.Contains("Đã nhận toàn bộ phụ đề (1 câu)"),
                        () => LanguageSample("ja"));
                    await Until(() => translated.Any(x => x.Text == "日本語の字幕です。"), () => LanguageSample("ja"));
                    if (!translated.Any(x => x.Text == "日本語の字幕です。" && x.Language == "ja"))
                        throw new Exception("Cues of the Japanese track must be translated as Japanese.");
                    Console.WriteLine("PASS YouTube WPF loopback: switching subtitles to another language drops the old track, translates on-screen captions in the new language, then loads the new track.");
                    Console.WriteLine("PASS YouTube WPF loopback: CC continuation replaces an unheard prefix and only reads new words after playback.");
                    Console.WriteLine("PASS YouTube WPF loopback: synthesis prefetches during playback; seek cancels current and prefetched audio; restart reads two identical cues once each.");
                    Console.WriteLine("PASS YouTube WPF loopback: seek cancels pending work, changing video clears history, TTS failure preserves translation, stop ignores old samples.");
                }
                catch (Exception ex) { failure = ex; }
                finally { await window.ShutdownAsync(); app.Shutdown(); }
            });
            app.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(real ? 270 : 65))) throw new TimeoutException("YouTube WPF smoke timed out.");
        if (failure is not null) throw new Exception("YouTube WPF smoke failed", failure);
    }
    private sealed class FakeYouTubeAudio : IReadbackAudio
    {
        public readonly System.Collections.Concurrent.ConcurrentQueue<string> Voices = new();
        public readonly System.Collections.Concurrent.ConcurrentQueue<string> Spoken = new();
        public volatile bool Fail;
        public volatile bool BlockPlayback;
        public readonly TaskCompletionSource PlaybackStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource PlaybackCanceled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private TaskCompletionSource? synthesisGate;
        public readonly TaskCompletionSource SynthesisStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void BlockNextSynthesis() => synthesisGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void ReleaseSynthesis() => synthesisGate?.TrySetResult();
        public async Task<byte[]> SynthesizeAsync(string text, string voice, CancellationToken token)
        {
            Voices.Enqueue(voice);
            if (Fail) throw new UserMessageException("Synthetic TTS failure.");
            if (synthesisGate is { } gate)
            {
                SynthesisStarted.TrySetResult();
                await gate.Task.WaitAsync(token);
                synthesisGate = null;
            }
            return Encoding.UTF8.GetBytes(text);
        }
        public async Task PlayAsync(byte[] audio, CancellationToken token)
        {
            Spoken.Enqueue(Encoding.UTF8.GetString(audio));
            if (!BlockPlayback) return;
            PlaybackStarted.TrySetResult();
            try { await Task.Delay(Timeout.Infinite, token); }
            catch (OperationCanceledException) { PlaybackCanceled.TrySetResult(); throw; }
        }
    }
}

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
                var window = real ? new VideoWindow() : new VideoWindow(null, () => (async (cue, token) =>
                {
                    if (cue.English.StartsWith("This sentence", StringComparison.Ordinal))
                    {
                        oldStarted.TrySetResult();
                        try { await Task.Delay(Timeout.Infinite, token); }
                        catch (OperationCanceledException) { oldCanceled.TrySetResult(); throw; }
                    }
                    return "Bản dịch thử: " + cue.English;
                }, backend));
                try
                {
                    window.Show();
                    window.ConnectBrowser();
                    using var http = new HttpClient();
                    http.DefaultRequestHeaders.Add("X-LiveCaption-Token", window.BrowserToken);
                    var session = Guid.NewGuid();
                    async Task Send(object value)
                    {
                        using var body = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json");
                        using var response = await http.PostAsync("http://127.0.0.1:18765/state", body);
                        response.EnsureSuccessStatusCode();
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
                    await Until(() => window.BrowserSourceStatus.Contains("Bật CC tiếng Anh"));
                    await Sample("waiting", 1, true);
                    await Until(() => window.BrowserSourceStatus.Contains("Đang chờ phụ đề"));
                    var warmup = new BrowserLiveCue(1, "The captions are ready.", 3);
                    await Until(() => window.CaptionHistory.Count == 1, () => Sample("waiting", 1, true, warmup));
                    var cue = new BrowserLiveCue(2, "Hello and welcome to the program.", 4);
                    if (real)
                    {
                        // Wait for both first-time model loads, then use a fresh playback epoch.
                        await Until(() => window.CaptionHistory.Any(x => x.Reading is "Đã đọc" or "Bỏ đọc • tổng hợp quá lâu"),
                            () => Sample("active", 1, false, cue));
                        cue = cue with { Id = 3, Text = "John Smith used Codex and Claude to review 25 changes." };
                        await Until(() => window.CaptionHistory.Any(x => x.English == cue.Text && x.Reading == "Đã đọc"),
                            () => Sample("active", 1, false, cue));
                        var row = window.CaptionHistory.Single(x => x.English == cue.Text);
                        if (!new[] { "John Smith", "Codex", "Claude", "25" }.All(row.Vietnamese.Contains))
                            throw new Exception("Missing name or number in OPUS-MT output.");
                        Console.WriteLine("PASS YouTube WPF loopback: OPUS-MT real translation and VieNeu-TTS real playback completed.");
                        Console.WriteLine(row.Vietnamese);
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
                    await Sample("waiting", 3, true);
                    await backend.PlaybackCanceled.Task.WaitAsync(TimeSpan.FromSeconds(3));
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
                    await Sample("active", 2, false, old);
                    await Task.Delay(300);
                    if (window.CaptionHistory.Count != 1) throw new Exception("An old caption reached the UI after seek/stop.");
                    session = Guid.NewGuid();
                    backend.Fail = false;
                    await Send(new { sessionId = session, started = true });
                    var again = cue with { Id = 1, Text = "Go go now." };
                    await Until(() => window.CaptionHistory.Count(x => x.Reading == "Đã đọc") == 2,
                        () => Sample("active", 1, false, again, again with { Id = 2, Observed = 4.9 }));
                    if (window.CaptionHistory.Count != 2 || window.CaptionHistory.Any(x => x.English != again.Text)
                        || backend.Voices.Count != 5)
                        throw new Exception("Restart must read each fresh cue once, including identical words at distinct times.");
                    Console.WriteLine("PASS YouTube WPF loopback: seek interrupts active playback; restart reads two identical cues once each.");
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
        public volatile bool Fail;
        public volatile bool BlockPlayback;
        public readonly TaskCompletionSource PlaybackStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource PlaybackCanceled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<byte[]> SynthesizeAsync(string text, string voice, CancellationToken token)
        {
            Voices.Enqueue(voice);
            if (Fail) throw new UserMessageException("Synthetic TTS failure.");
            return Task.FromResult(new byte[] { 1 });
        }
        public async Task PlayAsync(byte[] audio, CancellationToken token)
        {
            if (!BlockPlayback) return;
            PlaybackStarted.TrySetResult();
            try { await Task.Delay(Timeout.Infinite, token); }
            catch (OperationCanceledException) { PlaybackCanceled.TrySetResult(); throw; }
        }
    }
}

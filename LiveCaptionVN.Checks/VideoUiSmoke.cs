using System.Collections.Concurrent;
using System.IO;
using System.Windows;
using LiveCaptionVN;

internal static class VideoUiSmoke
{
    public static void Run(string path)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Dispatcher.InvokeAsync(async () =>
            {
                VideoWindow? window = null;
                try
                {
                    var backend = new UiBackend();
                    window = new VideoWindow(_ => Task.FromResult<IVideoPreparation>(backend));
                    window.Show(); window.Player.Volume = 0; // This test verifies the real media clock, not sound.
                    window.OpenLocalFile(Path.GetFullPath(path));
                    async Task Until(Func<bool> predicate)
                    {
                        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                        while (!predicate()) await Task.Delay(25, timeout.Token);
                    }
                    void Check(bool value, string name) { if (!value) throw new Exception(name); Console.WriteLine("PASS video WPF: " + name); }
                    await Until(() => window.Player.NaturalDuration.HasTimeSpan);
                    Check(window.Player.NaturalDuration.TimeSpan.TotalSeconds >= 69, "MP4 decoder opens the 70-second synthetic local fixture");
                    await window.PrepareSafelyAsync(); await window.PlayAsync();
                    await Until(() => window.CurrentPosition > 1.2 && backend.Played.Count > 0);
                    Check(backend.Active == 1, "Actual MediaElement clock starts the scheduled dub");
                    window.Pause(); await Until(() => backend.Active == 0);
                    double paused = window.CurrentPosition; await Task.Delay(250);
                    Check(Math.Abs(window.CurrentPosition - paused) < .15, "Pause holds actual media position and cancels the dub");
                    window.SeekTo(22.1); await window.PlayAsync();
                    await Until(() => window.CurrentPosition >= 22.1 && backend.Played.Any(x => x.Contains("pause the video")));
                    Check(backend.MaxActive == 1, "Forward seek uses cue four without overlapping old audio");
                    await Until(() => window.CurrentPosition > 22.8);
                    window.SetPlaybackRate(1.5); await Task.Delay(500); // Let the real decoder settle after seek/rate changes.
                    double before = window.CurrentPosition; var elapsed = System.Diagnostics.Stopwatch.StartNew(); await Task.Delay(1200);
                    double observedRate = (window.CurrentPosition - before) / elapsed.Elapsed.TotalSeconds;
                    Console.WriteLine($"Observed media clock rate: {observedRate:0.000}x");
                    Check(window.Player.SpeedRatio == 1.5 && observedRate is > 1.15 and < 1.85, "MediaElement clock follows 1.5x speed");
                    window.SeekTo(8.1); await Until(() => window.CurrentPosition is >= 8.1 and < 12);
                    await Until(() => backend.Played.Last().Contains("Today"));
                    Check(backend.MaxActive == 1, "Backward seek returns to cue two");
                    await window.StopAsync(); await window.PlayAsync();
                    await Until(() => window.CurrentPosition > 1.2 && backend.Active == 1);
                    Check(backend.MaxActive == 1, "Stop then Start creates a fresh schedule");
                    await window.ShutdownAsync(); await Until(() => !window.IsVisible);
                    Check(backend.Active == 0, "Closing the video window cancels active dub playback");
                    Console.WriteLine("Local MP4 controls tested with real WPF decoder, muted source and fake TTS. Audible latency NOT measured.");
                }
                catch (Exception ex) { failure = ex; }
                finally { if (window is not null) await window.ShutdownAsync(); app.Shutdown(); }
            });
            app.Run();
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(50))) throw new TimeoutException("Video UI fixture test timed out.");
        if (failure is not null) throw new Exception("Video UI fixture failed", failure);
    }
    private sealed class UiBackend : IVideoPreparation
    {
        public readonly ConcurrentQueue<string> Played = new();
        public int Active, MaxActive;
        public Task<PreparedCue> PrepareAsync(SubtitleCue cue, CancellationToken token) => Task.FromResult(new PreparedCue(cue, "Bản dịch thử", System.Text.Encoding.UTF8.GetBytes(cue.English)));
        public async Task PlayAsync(byte[] audio, CancellationToken token)
        {
            int count = Interlocked.Increment(ref Active); MaxActive = Math.Max(count, MaxActive); Played.Enqueue(System.Text.Encoding.UTF8.GetString(audio));
            try { await Task.Delay(Timeout.Infinite, token); } finally { Interlocked.Decrement(ref Active); }
        }
    }
}

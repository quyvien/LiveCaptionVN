using System.Diagnostics;
using System.IO;
using System.Text.Json;
using LiveCaptionVN;
using NAudio.Wave;

internal static class VideoSmoke
{
    public static async Task RunAsync(string srt)
    {
        var cues = TimedSubtitles.ParseSrt(await File.ReadAllTextAsync(srt));
        var models = LocalModels.Discover(); models.Validate();
        string folder = Path.Combine(models.Root, "artifacts", "video-smoke"); Directory.CreateDirectory(folder);
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        await using var worker = new LocalWorker(models);
        var watch = Stopwatch.StartNew(); await worker.StartAsync(timeout.Token);
        double loadSeconds = watch.Elapsed.TotalSeconds;
        var backend = new LocalVideoPreparation(worker);
        var rows = new List<object>();
        foreach (var cue in cues.Take(10))
        {
            watch.Restart(); var result = await backend.PrepareAsync(cue, timeout.Token);
            double prepareSeconds = watch.Elapsed.TotalSeconds;
            using var reader = new WaveFileReader(new MemoryStream(result.Audio));
            var pcm = new byte[checked((int)reader.Length)]; reader.ReadExactly(pcm);
            if (reader.TotalTime.TotalSeconds < .1 || LoopbackAudio.Peak(pcm) < .001) throw new Exception("Invalid/silent Piper output: " + cue.Id);
            await File.WriteAllBytesAsync(Path.Combine(folder, cue.Id + ".wav"), result.Audio);
            rows.Add(new { cue.Id, cue.Start, cue.End, cue.English, result.Vietnamese, prepareSeconds, audioSeconds = reader.TotalTime.TotalSeconds });
            Console.WriteLine($"PASS local video backend {cue.Id}: {prepareSeconds:0.000}s preparation, {reader.TotalTime.TotalSeconds:0.000}s WAV; NOT audible latency");
        }
        var report = new { mode = "local NLLB + Piper, offline fixture", loadSeconds, rows, actualVideoPlayed = false, audibleLatencyMeasured = false };
        await File.WriteAllTextAsync(Path.Combine(folder, "result.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"Saved {rows.Count} offline results to {folder}. No capture, playback or API calls.");
    }
}

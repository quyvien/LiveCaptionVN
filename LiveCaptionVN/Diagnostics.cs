using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace LiveCaptionVN;

// Opt-in; timestamps are all taken in this process, including worker replies.
// Default traces contain event metadata. YouTube text/WAV requires a separate opt-in.
// Playback-call != audible onset.
public static class Diagnostics
{
    internal static bool CaptureYouTube => Environment.GetEnvironmentVariable("LIVECAPTIONVN_TRACE_YOUTUBE_MEDIA") == "1"
        && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LIVECAPTIONVN_TRACE"));

    internal static void SaveYouTubeWave(string id, byte[] audio)
    {
        if (!CaptureYouTube || !System.Text.RegularExpressions.Regex.IsMatch(id, @"^[a-f0-9]{32}-\d+-\d+$")) return;
        try
        {
            string file = Path.GetFullPath(Environment.GetEnvironmentVariable("LIVECAPTIONVN_TRACE")!);
            string directory = file + ".audio";
            Directory.CreateDirectory(directory);
            string name = id + ".wav";
            File.WriteAllBytes(Path.Combine(directory, name), audio);
            Mark("youtube_tts_wave_saved", id, new { name });
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (ArgumentException) { }
    }
    private static readonly object Gate = new();
    private static readonly long Origin = Stopwatch.GetTimestamp();
    public static void Mark(string stage, string? id = null, object? detail = null)
    {
        string? path = Environment.GetEnvironmentVariable("LIVECAPTIONVN_TRACE");
        if (string.IsNullOrWhiteSpace(path)) return;
        double seconds = Stopwatch.GetElapsedTime(Origin).TotalSeconds;
        try
        {
            lock (Gate) File.AppendAllText(path, JsonSerializer.Serialize(new
            { seconds, stage, id, detail, pid = Environment.ProcessId }) + "\n");
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (ArgumentException) { }
    }
}

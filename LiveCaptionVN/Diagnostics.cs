using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace LiveCaptionVN;

// Opt-in; timestamps are all taken in this process, including worker replies.
// No transcript, PCM or credentials are written. Playback-call != audible onset.
public static class Diagnostics
{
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

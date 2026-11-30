namespace LiveCaptionVN;

// Follows whether the original speaker sounds male or female from the pitch the extension measures,
// so "Tự động" can read with a matching Vietnamese voice. A single speaker settles within a few
// seconds; in a conversation the voice follows the newest speaker about one sentence late.
public sealed class VoiceGenderTracker
{
    // Adult speaking pitch: men mostly 85–180 Hz, women 165–255 Hz. A gap around ~165 Hz avoids
    // flipping on a speaker who sits near the boundary.
    internal const double FemaleAbove = 175, MaleBelow = 155;
    internal const double WindowSeconds = 4, MinVoicedSeconds = 1.5, FrameSeconds = .25;
    private readonly List<BrowserPitch> recent = [];
    public bool? Female { get; private set; }
    public double? MedianHz { get; private set; }

    public void Reset() { recent.Clear(); Female = null; MedianHz = null; }

    // Returns true when the decision changed.
    public bool Add(IEnumerable<BrowserPitch> frames)
    {
        foreach (var frame in frames.OrderBy(x => x.Position))
        {
            // A jump back (seek) starts a fresh window; the last decision stays until new evidence.
            if (recent.Count > 0 && frame.Position < recent[^1].Position - 1) recent.Clear();
            recent.Add(frame);
        }
        if (recent.Count == 0) return false;
        double latest = recent[^1].Position;
        recent.RemoveAll(x => x.Position < latest - WindowSeconds);
        if (recent.Count * FrameSeconds < MinVoicedSeconds) return false;
        var sorted = recent.Select(x => x.Hz).Order().ToArray();
        double median = sorted.Length % 2 == 1 ? sorted[sorted.Length / 2]
            : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2;
        MedianHz = median;
        bool? next = median >= FemaleAbove ? true : median <= MaleBelow ? false : Female;
        if (next is not bool female || female == Female) return false;
        Female = female;
        return true;
    }

    public string Voice => Female == true ? VieNeuReadbackAudio.FemaleVoice : VieNeuReadbackAudio.DefaultVoice;
}

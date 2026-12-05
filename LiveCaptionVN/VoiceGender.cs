namespace LiveCaptionVN;

// Follows whether the original speaker sounds male or female from the pitch the extension measures,
// so "Tự động" can read with a matching Vietnamese voice. The detector also hears background music
// (about 260 Hz on a real song), so one sentence of music must not switch the voice: the decision is
// made on the last voiced frames and changes only when a clear majority of them points the other way.
// One speaker keeps one voice; in a conversation the voice follows a new speaker after a few sentences.
public sealed class VoiceGenderTracker
{
    // Adult speaking pitch: men mostly 85–180 Hz, women 165–255 Hz. Frames between the two count for neither.
    internal const double FemaleAbove = 175, MaleBelow = 155;
    // A voiced frame is a quarter second; one speaker gives about two per second of speech.
    internal const int Window = 24, FirstDecision = 10;
    internal const double FirstShare = .6, SwitchShare = .75;
    private readonly List<BrowserPitch> recent = [];
    public bool? Female { get; private set; }
    public double? MedianHz { get; private set; }

    public void Reset() { recent.Clear(); Female = null; MedianHz = null; }

    // A seek lands where someone else may be speaking: judge from fresh frames, keeping the last decision
    // until they say otherwise. A silence is not a seek (the same speaker usually resumes after it), so
    // only the player's seek signal or a jump back on the video clock restarts the window.
    public void Seeked() => recent.Clear();

    // Returns true when the decision changed.
    public bool Add(IEnumerable<BrowserPitch> frames)
    {
        bool? before = Female;
        foreach (var frame in frames.OrderBy(x => x.Position))
        {
            if (recent.Count > 0 && frame.Position < recent[^1].Position - 1) Seeked();
            recent.Add(frame);
            if (recent.Count > Window) recent.RemoveAt(0);
            Decide();
        }
        return Female != before;
    }

    private void Decide()
    {
        if (recent.Count < FirstDecision) return;
        var sorted = recent.Select(x => x.Hz).Order().ToArray();
        MedianHz = sorted.Length % 2 == 1 ? sorted[sorted.Length / 2]
            : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2;
        double high = recent.Count(x => x.Hz >= FemaleAbove) / (double)recent.Count;
        double low = recent.Count(x => x.Hz <= MaleBelow) / (double)recent.Count;
        double needed = Female is null ? FirstShare : SwitchShare;
        if (Female != true && high >= needed) Female = true;
        else if (Female != false && low >= needed) Female = false;
    }

    public string Voice => Female == true ? VieNeuReadbackAudio.FemaleVoice : VieNeuReadbackAudio.DefaultVoice;
}

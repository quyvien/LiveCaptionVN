namespace LiveCaptionVN;

// UI-only indicator, not voice activity detection. Use a hold time to avoid
// flickering between syllables. Timing is supplied so tests need no real clock.
public sealed class AudioActivity
{
    private TimeSpan? lastSignal;
    public void Reset() => lastSignal = null;
    public bool Observe(double peak, TimeSpan elapsed)
    {
        if (peak >= 0.003) lastSignal = elapsed;
        return lastSignal.HasValue && elapsed - lastSignal.Value < TimeSpan.FromSeconds(1);
    }
}

// Only explicitly authored, safe messages may be presented directly to the user.
public sealed class UserMessageException(string message) : InvalidOperationException(message);

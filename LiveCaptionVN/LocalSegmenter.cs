using System.Buffers.Binary;

namespace LiveCaptionVN;

// PCM16/16kHz/mono endpointing, 200ms preroll, 700ms silence, max 6s.
// This is a lightweight energy gate, not a trained speech/music classifier.
public sealed class LocalSegmenter
{
    private readonly Queue<float> preroll = new();
    private readonly List<float> speech = [];
    private int silentSamples;
    private int voicedSamples;
    public event Action<float[]>? Segment;
    public void Accept(ReadOnlySpan<byte> pcm)
    {
        var samples = new float[pcm.Length / 2];
        double energy = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] = BinaryPrimitives.ReadInt16LittleEndian(pcm.Slice(i * 2, 2)) / 32768f;
            energy += samples[i] * samples[i];
        }
        bool voiced = samples.Length > 0 && Math.Sqrt(energy / samples.Length) >= 0.005;
        if (speech.Count == 0 && !voiced)
        {
            foreach (float sample in samples) { preroll.Enqueue(sample); if (preroll.Count > 3200) preroll.Dequeue(); }
            return;
        }
        if (speech.Count == 0) { speech.AddRange(preroll); preroll.Clear(); }
        speech.AddRange(samples);
        if (voiced) { voicedSamples += samples.Length; silentSamples = 0; }
        else silentSamples += samples.Length;
        if (speech.Count >= 96000 || silentSamples >= 11200)
        {
            var ready = voicedSamples >= 3200 ? speech.ToArray() : null;
            speech.Clear(); silentSamples = 0; voicedSamples = 0;
            if (ready is not null) Segment?.Invoke(ready);
        }
    }
    public void Clear() { preroll.Clear(); speech.Clear(); silentSamples = 0; voicedSamples = 0; }
}

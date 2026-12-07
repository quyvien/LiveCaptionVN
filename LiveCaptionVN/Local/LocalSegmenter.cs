using System.Buffers.Binary;

namespace LiveCaptionVN;

// PCM16/16kHz/mono. Keep a little trailing audio for quiet word endings.
// This is a lightweight energy gate, not a trained speech/music classifier.
public sealed class LocalSegmenter
{
    private const int PrerollSamples = 3200; // 200 ms
    private const int EndpointSilenceSamples = 5760; // 360 ms
    private const int TrailingSamples = 1920; // 120 ms
    private const int MaxChunkSamples = 64000; // 4 seconds
    private const int MinVoicedSamples = 3200;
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
            foreach (float sample in samples) { preroll.Enqueue(sample); if (preroll.Count > PrerollSamples) preroll.Dequeue(); }
            return;
        }
        if (speech.Count == 0) { speech.AddRange(preroll); preroll.Clear(); }
        speech.AddRange(samples);
        if (voiced) { voicedSamples += samples.Length; silentSamples = 0; }
        else silentSamples += samples.Length;
        if (speech.Count >= MaxChunkSamples || silentSamples >= EndpointSilenceSamples)
        {
            if (silentSamples >= EndpointSilenceSamples)
            {
                int trim = silentSamples - TrailingSamples;
                for (int i = speech.Count - Math.Min(trim, PrerollSamples); i < speech.Count; i++)
                    preroll.Enqueue(speech[i]);
                speech.RemoveRange(speech.Count - trim, trim);
            }
            var ready = voicedSamples >= MinVoicedSamples ? speech.ToArray() : null;
            speech.Clear(); silentSamples = 0; voicedSamples = 0;
            if (ready is not null) Segment?.Invoke(ready);
        }
    }
    public void Clear() { preroll.Clear(); speech.Clear(); silentSamples = 0; voicedSamples = 0; }
}

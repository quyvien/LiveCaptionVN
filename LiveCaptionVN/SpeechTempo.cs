namespace LiveCaptionVN;

// Waveform-similarity overlap-add. Each copied window keeps the original sample rate.
internal static class SpeechTempo
{
    internal static float[] Compress(float[] input, int sampleRate, double tempo, CancellationToken token)
    {
        int hop = sampleRate * 16 / 1000;
        int window = 2 * hop;
        int radius = sampleRate * 6 / 1000;
        int length = (int)Math.Round(input.Length / tempo);
        if (length < window || hop < 4 || length >= input.Length) return input;

        var output = new float[length];
        Array.Copy(input, output, window);
        for (int write = hop; write + hop < length; write += hop)
        {
            token.ThrowIfCancellationRequested();
            int available = Math.Min(window, length - write);
            int predicted = Math.Min((int)Math.Round(write * tempo), input.Length - available);
            int first = Math.Max(0, predicted - radius);
            int last = Math.Min(input.Length - available, predicted + radius);
            int best = predicted;
            double bestScore = double.NegativeInfinity;
            for (int read = first; read <= last; read++)
            {
                double correlation = 0, power = 0;
                for (int i = 0; i < hop; i += 4)
                {
                    double sample = input[read + i];
                    correlation += sample * output[write + i];
                    power += sample * sample;
                }
                if (power < 1e-10) continue;
                double score = correlation / Math.Sqrt(power);
                if (score > bestScore || score == bestScore && Math.Abs(predicted - read) < Math.Abs(predicted - best))
                { best = read; bestScore = score; }
            }
            for (int i = 0; i < hop; i++)
            {
                float mix = (float)i / hop;
                output[write + i] = output[write + i] * (1 - mix) + input[best + i] * mix;
            }
            Array.Copy(input, best + hop, output, write + hop, available - hop);
        }
        return output;
    }
}

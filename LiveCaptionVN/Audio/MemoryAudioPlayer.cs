using System.IO;
using NAudio.Wave;

namespace LiveCaptionVN;

public static class MemoryAudioPlayer
{
    public static async Task PlayPcmAsync(byte[] pcm, WaveFormat format, CancellationToken token)
    {
        using var source = new RawSourceWaveStream(new MemoryStream(pcm, false), format);
        await PlayAsync(source, token).ConfigureAwait(false);
    }
    public static async Task PlayWaveAsync(byte[] wav, CancellationToken token)
    {
        using var source = new WaveFileReader(new MemoryStream(wav, false));
        await PlayAsync(source, token).ConfigureAwait(false);
    }
    internal static async Task PlayWaveAsync(byte[] wav, double tempo, CancellationToken token)
    {
        if (tempo <= 1) { await PlayWaveAsync(wav, token).ConfigureAwait(false); return; }
        token.ThrowIfCancellationRequested();
        using var wave = new WaveFileReader(new MemoryStream(wav, false));
        if (wave.WaveFormat.Channels != 1) { await PlayAsync(wave, token).ConfigureAwait(false); return; }
        var provider = wave.ToSampleProvider();
        var samples = new float[checked((int)(wave.Length / wave.WaveFormat.BlockAlign))];
        int total = 0;
        while (total < samples.Length)
        {
            token.ThrowIfCancellationRequested();
            int read = provider.Read(samples.AsSpan(total));
            if (read == 0) break;
            total += read;
        }
        if (total != samples.Length) Array.Resize(ref samples, total);
        var compressed = SpeechTempo.Compress(samples, wave.WaveFormat.SampleRate, tempo, token);
        var data = new byte[compressed.Length * sizeof(short)];
        var pcm = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(data.AsSpan());
        for (int i = 0; i < compressed.Length; i++)
            pcm[i] = (short)Math.Clamp(compressed[i] * 32768, short.MinValue, short.MaxValue);
        await PlayPcmAsync(data, new WaveFormat(wave.WaveFormat.SampleRate, 16, 1), token)
            .ConfigureAwait(false);
    }
    private static async Task PlayAsync(IWaveProvider source, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var player = new WaveOut { BufferMilliseconds = 40, NumberOfBuffers = 2 };
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnStopped(object? sender, StoppedEventArgs e)
        {
            if (e.Exception is null) done.TrySetResult(); else done.TrySetException(e.Exception);
        }
        player.PlaybackStopped += OnStopped;
        player.Init(source);
        var gate = new object();
        using var registration = token.Register(() => { lock (gate) player.Stop(); });
        try
        {
            lock (gate) { token.ThrowIfCancellationRequested(); player.Play(); }
            await done.Task.WaitAsync(token).ConfigureAwait(false);
        }
        finally
        {
            lock (gate) player.Stop();
            player.PlaybackStopped -= OnStopped;
        }
    }
}

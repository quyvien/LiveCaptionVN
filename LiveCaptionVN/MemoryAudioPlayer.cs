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

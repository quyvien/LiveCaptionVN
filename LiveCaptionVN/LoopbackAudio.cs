using System.Buffers.Binary;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace LiveCaptionVN;

public sealed class LoopbackAudio
{
    private MMDeviceEnumerator? enumerator;
    private MMDevice? device;
    private WasapiLoopbackCapture? capture;
    private BufferedWaveProvider? buffer;
    private CancellationTokenSource? cancellation;
    private Task? pump;
    private volatile bool stopping;
    public event Action<double>? Level;
    public event Action<byte[]>? Pcm;
    public event Action<string>? Failed;

    public string Start()
    {
        if (capture is not null) throw new UserMessageException("Phiên thu âm đang chạy.");
        stopping = false;
        enumerator = new MMDeviceEnumerator();
        device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        capture = new WasapiLoopbackCapture(device);
        buffer = new BufferedWaveProvider(capture.WaveFormat)
        {
            BufferDuration = TimeSpan.FromSeconds(2), ReadFully = true, DiscardOnBufferOverflow = false
        };
        capture.DataAvailable += OnDataAvailable;
        capture.RecordingStopped += OnRecordingStopped;
        cancellation = new CancellationTokenSource();
        capture.StartRecording();
        pump = PumpAsync(cancellation.Token);
        return $"{device.FriendlyName} • {capture.WaveFormat.SampleRate} Hz / {capture.WaveFormat.BitsPerSample}-bit / {capture.WaveFormat.Channels} kênh";
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (stopping) return;
        try { buffer!.AddSamples(e.Buffer, 0, e.BytesRecorded); }
        catch { Failed?.Invoke("Bộ đệm âm thanh bị quá tải. Dừng các tác vụ nặng rồi Bắt đầu lại."); }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        if (!stopping) Failed?.Invoke(e.Exception is null
            ? "Thiết bị âm thanh đã dừng ngoài dự kiến. Kiểm tra thiết bị rồi Bắt đầu lại."
            : "Mất thiết bị âm thanh hoặc không thể thu. Kiểm tra đầu ra mặc định rồi Bắt đầu lại.");
    }

    private async Task PumpAsync(CancellationToken token)
    {
        try
        {
            // Persistent filter; ReadFully supplies silence when WASAPI sends no callbacks.
            using var resampler = new MediaFoundationResampler(new RealtimeWaveProvider(buffer!), new WaveFormat(16000, 16, 1)) { ResamplerQuality = 60 };
            // WASAPI dispatches batches. A small initial cushion absorbs scheduling jitter.
            await Task.Delay(150, token).ConfigureAwait(false);
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(20));
            var output = new byte[640]; // 20 ms, 32,000 bytes/s
            int ticks = 0;
            double peak = 0;
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
            {
                int count = resampler.Read(output, 0, output.Length);
                if (count != output.Length) throw new InvalidOperationException("Unexpected audio stream end.");
                peak = Math.Max(peak, Peak(output));
                if (++ticks % 5 == 0)
                {
                    Level?.Invoke(peak);
                    peak = 0;
                }
                Pcm?.Invoke(output);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch { if (!stopping) Failed?.Invoke("Không thể chuyển đổi hoặc gửi luồng âm thanh. Kiểm tra thiết bị/mạng rồi Bắt đầu lại."); }
    }

    public static double Peak(ReadOnlySpan<byte> pcm)
    {
        double peak = 0;
        for (int i = 0; i + 1 < pcm.Length; i += 2)
            peak = Math.Max(peak, Math.Abs((double)BinaryPrimitives.ReadInt16LittleEndian(pcm.Slice(i, 2))) / 32768d);
        return peak;
    }

    public async Task StopAsync()
    {
        stopping = true;
        cancellation?.Cancel();
        try
        {
            if (capture is not null)
            {
                capture.DataAvailable -= OnDataAvailable;
                capture.RecordingStopped -= OnRecordingStopped;
                try { capture.StopRecording(); }
                finally
                {
                    // Dispose joins NAudio's capture thread; this runs off the UI thread.
                    capture.Dispose(); capture = null;
                }
            }
        }
        finally
        {
            if (pump is not null) await pump.ConfigureAwait(false);
            cancellation?.Dispose(); cancellation = null;
            device?.Dispose(); device = null;
            enumerator?.Dispose(); enumerator = null;
            buffer = null; pump = null;
        }
    }
}

// MediaFoundationTransform requests one second by default. Cap input reads so an
// empty live buffer doesn't pre-render a second of silence ahead of actual speech.
public sealed class RealtimeWaveProvider(IWaveProvider source) : IWaveProvider
{
    public WaveFormat WaveFormat => source.WaveFormat;
    public int Read(byte[] bytes, int offset, int count)
    {
        int frames = Math.Max(1, WaveFormat.SampleRate / 50);
        return source.Read(bytes, offset, Math.Min(count, frames * WaveFormat.BlockAlign));
    }
}

using System.Buffers.Binary;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace LiveCaptionVN;

public sealed class LoopbackAudio
{
    private MMDeviceEnumerator? enumerator;
    private MMDevice? device;
    private WasapiRecorder? capture;
    public bool ExcludesOwnProcess { get; private set; }
    private BufferedWaveProvider? buffer;
    private CancellationTokenSource? cancellation;
    private Task? pump;
    private volatile bool stopping;
    public event Action<double>? Level;
    public event Action<byte[]>? Pcm;
    public event Action<string>? Failed;

    public async Task<string> StartAsync(bool excludeOwnProcess = false)
    {
        if (capture is not null) throw new UserMessageException("Phiên thu âm đang chạy.");
        stopping = false;
        enumerator = new MMDeviceEnumerator();
        device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        if (excludeOwnProcess)
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 20348))
                throw new UserMessageException("Windows hiện tại chưa hỗ trợ process loopback (cần build 20348 trở lên).");
            var activation = new WasapiRecorderBuilder()
                .WithProcessLoopback((uint)Environment.ProcessId, ProcessLoopbackMode.ExcludeTargetProcessTree)
                .WithFormat(new WaveFormat(48000, 16, 2)).BuildAsync();
            try { capture = await activation.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false); }
            catch (TimeoutException)
            {
                _ = DisposeLateActivationAsync(activation);
                throw new UserMessageException("Windows không phản hồi khi thiết lập process loopback trong 10 giây.");
            }
        }
        else capture = new WasapiRecorderBuilder().WithDevice(device).WithLoopbackCapture().Build();
        buffer = new BufferedWaveProvider(capture.WaveFormat, TimeSpan.FromSeconds(2))
        {
            ReadFully = true, DiscardOnBufferOverflow = false
        };
        capture.DataAvailable += OnDataAvailable;
        capture.RecordingStopped += OnRecordingStopped;
        cancellation = new CancellationTokenSource();
        capture.StartRecording();
        ExcludesOwnProcess = excludeOwnProcess;
        pump = PumpAsync(cancellation.Token);
        string source = excludeOwnProcess ? "Process loopback • mọi đầu ra • loại LiveCaptionVN và tiến trình con" : device.FriendlyName;
        return $"{source} • {capture.WaveFormat.SampleRate} Hz / {capture.WaveFormat.BitsPerSample}-bit / {capture.WaveFormat.Channels} kênh";
    }

    private static async Task DisposeLateActivationAsync(Task<WasapiRecorder> activation)
    {
        try { await using var unused = await activation.ConfigureAwait(false); }
        catch { /* The caller has already fallen back without enabling playback. */ }
    }

    private void OnDataAvailable(ReadOnlySpan<byte> bytes, AudioClientBufferFlags flags, long devicePosition, long qpcPosition)
    {
        if (stopping) return;
        try { buffer!.AddSamples(bytes); }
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
                int count = resampler.Read(output);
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
                    await capture.DisposeAsync().ConfigureAwait(false); capture = null;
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
            ExcludesOwnProcess = false;
        }
    }
}

// MediaFoundationTransform requests one second by default. Cap input reads so an
// empty live buffer doesn't pre-render a second of silence ahead of actual speech.
public sealed class RealtimeWaveProvider(IWaveProvider source) : IWaveProvider
{
    public WaveFormat WaveFormat => source.WaveFormat;
    public int Read(Span<byte> bytes)
    {
        int frames = Math.Max(1, WaveFormat.SampleRate / 50);
        return source.Read(bytes[..Math.Min(bytes.Length, frames * WaveFormat.BlockAlign)]);
    }
}

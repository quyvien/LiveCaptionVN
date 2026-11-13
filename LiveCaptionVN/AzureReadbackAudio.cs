using System.IO;
using Microsoft.CognitiveServices.Speech;
using Microsoft.CognitiveServices.Speech.Audio;
using NAudio.Wave;

namespace LiveCaptionVN;

public sealed class AzureReadbackAudio : IReadbackAudio
{
    public const string HoaiMy = "vi-VN-HoaiMyNeural";
    public const string NamMinh = "vi-VN-NamMinhNeural";
    private readonly string key;
    private readonly string region;
    public AzureReadbackAudio()
    {
        (key, region) = AzureTranslation.ReadConfiguration();
    }

    public async Task<byte[]> SynthesizeAsync(string text, string voice, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (voice is not (HoaiMy or NamMinh)) throw new UserMessageException("Giọng đọc không được hỗ trợ.");
        var config = SpeechConfig.FromSubscription(key, region);
        config.SpeechSynthesisVoiceName = voice;
        config.SetSpeechSynthesisOutputFormat(SpeechSynthesisOutputFormat.Raw24Khz16BitMonoPcm);
        // Null AudioConfig: no SDK speaker output, file, or child playback process.
        using var synth = new SpeechSynthesizer(config, (AudioConfig?)null);
        var operation = synth.SpeakTextAsync(text);
        SpeechSynthesisResult completed;
        try
        {
            completed = await operation.WaitAsync(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            try { await synth.StopSpeakingAsync().ConfigureAwait(false); }
            finally
            {
                // Join the SDK operation before disposing its synthesizer.
                using var canceledResult = await operation.ConfigureAwait(false);
            }
            throw;
        }
        using (completed)
        {
            token.ThrowIfCancellationRequested();
            if (completed.Reason != ResultReason.SynthesizingAudioCompleted)
                throw new UserMessageException("Azure không tổng hợp được giọng đọc. Kiểm tra quyền TTS và kết nối.");
            return completed.AudioData;
        }
    }

    public async Task PlayAsync(byte[] pcm, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var source = new RawSourceWaveStream(new MemoryStream(pcm, false), new WaveFormat(24000, 16, 1));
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

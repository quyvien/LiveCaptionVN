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
    public AzureReadbackAudio(AzureSpeechSettings? settings = null)
    {
        var shared = settings ?? AzureSpeechSettings.Load();
        key = shared.Key; region = shared.Region;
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
            {
                var details = SpeechSynthesisCancellationDetails.FromResult(completed);
                throw new UserMessageException(AzureSpeechErrors.Describe(details.ErrorCode, "Azure TTS"));
            }
            return completed.AudioData;
        }
    }

    public Task PlayAsync(byte[] pcm, CancellationToken token) => MemoryAudioPlayer.PlayPcmAsync(pcm, new WaveFormat(24000, 16, 1), token);
}

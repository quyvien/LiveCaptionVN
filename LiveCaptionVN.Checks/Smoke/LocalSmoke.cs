using System.Diagnostics;
using System.IO;
using System.Text.Json;
using LiveCaptionVN;
using NAudio.Wave;

internal static class LocalSmoke
{
    public static async Task RunAsync(string samplePath, bool play)
    {
        Environment.SetEnvironmentVariable("SPEECH_KEY", null);
        Environment.SetEnvironmentVariable("SPEECH_REGION", null);
        var models = LocalModels.Discover(); models.Validate();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var watch = Stopwatch.StartNew();
        await using var speech = new LocalSpeechEngine();
        await using var worker = new LocalWorker(models, LocalWorkerMode.LiveTranslation);
        await using var piper = new LocalWorker(models, LocalWorkerMode.Piper);
        await Task.WhenAll(Task.Run(() => speech.Load(models, SourceLanguages.English.Code), timeout.Token), worker.StartAsync(timeout.Token), piper.StartAsync(timeout.Token));
        double loadSeconds = watch.Elapsed.TotalSeconds;
        using var reader = new WaveFileReader(samplePath);
        if (reader.WaveFormat.SampleRate != 16000 || reader.WaveFormat.BitsPerSample != 16 || reader.WaveFormat.Channels != 1)
            throw new Exception("Sample must be PCM16 mono 16kHz WAV.");
        using var bytes = new MemoryStream();
        var block = new byte[32000]; int count;
        while ((count = reader.Read(block)) > 0) bytes.Write(block, 0, count);
        byte[] pcm = bytes.ToArray(); var samples = new float[pcm.Length / 2];
        for (int i = 0; i < samples.Length; i++) samples[i] = BitConverter.ToInt16(pcm, i * 2) / 32768f;
        watch.Restart(); string english = (await speech.TranscribeAsync(samples, timeout.Token)).Text;
        double asrSeconds = watch.Elapsed.TotalSeconds;
        if (string.IsNullOrWhiteSpace(english)) throw new Exception("Whisper returned empty text.");
        using var translation = await worker.RequestAsync("translate", english, timeout.Token);
        string vietnamese = translation.RootElement.GetProperty("text").GetString()!;
        if (string.IsNullOrWhiteSpace(vietnamese)) throw new Exception("NLLB returned empty text.");
        using var synthesis = await piper.RequestAsync("synthesize", vietnamese, timeout.Token);
        byte[] wav = Convert.FromBase64String(synthesis.RootElement.GetProperty("wav").GetString()!);
        using var output = new WaveFileReader(new MemoryStream(wav));
        double duration = output.TotalTime.TotalSeconds;
        if (duration < 0.2 || output.WaveFormat.BitsPerSample != 16) throw new Exception("Piper audio invalid.");
        var audio = new byte[checked((int)output.Length)]; output.ReadExactly(audio);
        double peak = LoopbackAudio.Peak(audio);
        if (peak < 0.001) throw new Exception("Piper audio is silent.");
        string artifacts = Path.Combine(models.Root, "artifacts", "local-smoke"); Directory.CreateDirectory(artifacts);
        // Only this explicitly requested public test fixture is exported. Runtime capture is never saved.
        string wavPath = Path.Combine(artifacts, "translated.wav"); await File.WriteAllBytesAsync(wavPath, wav);
        bool mutedSynthesisCanceled = false;
        using (var mute = new CancellationTokenSource())
        {
            var muted = piper.RequestAsync("synthesize", vietnamese, mute.Token);
            await Task.Delay(20); mute.Cancel();
            using (var afterMute = await worker.RequestAsync("translate", "The video is still playing.", timeout.Token))
                if (string.IsNullOrWhiteSpace(afterMute.RootElement.GetProperty("text").GetString())) throw new Exception("Translation during Piper cancellation failed.");
            try { using var ignored = await muted; }
            catch (OperationCanceledException) { mutedSynthesisCanceled = true; }
        }
        using (var afterMute = await piper.RequestAsync("synthesize", "Bản dịch tiếp tục.", timeout.Token))
            if (afterMute.RootElement.GetProperty("wav").GetBytesFromBase64().Length <= 44) throw new Exception("Piper did not recover after mute.");
        double? cancelMs = null, normalPlaybackSeconds = null, fastPlaybackSeconds = null;
        if (play)
        {
            watch.Restart();
            await MemoryAudioPlayer.PlayWaveAsync(wav, timeout.Token);
            normalPlaybackSeconds = watch.Elapsed.TotalSeconds;
            watch.Restart();
            await MemoryAudioPlayer.PlayWaveAsync(wav, 1.25, timeout.Token);
            fastPlaybackSeconds = watch.Elapsed.TotalSeconds;
            if (fastPlaybackSeconds >= normalPlaybackSeconds)
                throw new Exception("Expected accelerated playback to complete sooner.");
            using var stop = new CancellationTokenSource();
            Task playback = MemoryAudioPlayer.PlayWaveAsync(wav, 1.25, stop.Token);
            await Task.Delay(700);
            watch.Restart(); stop.Cancel();
            try { await playback.WaitAsync(TimeSpan.FromSeconds(2)); } catch (OperationCanceledException) { }
            cancelMs = watch.Elapsed.TotalMilliseconds;
        }
        var interrupted = worker.RequestAsync("translate", english, timeout.Token);
        await Task.Delay(50); watch.Restart(); worker.Abort();
        bool aborted = false;
        try { using var ignored = await interrupted; }
        catch (Exception) { aborted = true; }
        await worker.DisposeAsync();
        double workerStopMs = watch.Elapsed.TotalMilliseconds;
        var report = new { sample = Path.GetFileName(samplePath), english, vietnamese, loadSeconds, asrSeconds,
            translationSeconds = translation.RootElement.GetProperty("seconds").GetDouble(),
            synthesisSeconds = synthesis.RootElement.GetProperty("seconds").GetDouble(), duration, peak, wavPath,
            normalPlaybackSeconds, fastPlaybackSeconds, playbackCancelMilliseconds = cancelMs, mutedSynthesisCanceled, translationAfterMute = true,
            workerAbortedDuringTranslation = aborted, workerStopMs, noAzureKeys = true, liveYouTubeTested = false };
        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        await File.WriteAllTextAsync(Path.Combine(artifacts, "result.json"), json);
        Console.WriteLine(json);
    }
}

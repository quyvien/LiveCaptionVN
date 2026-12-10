using System.IO;
using System.Diagnostics;
using LiveCaptionVN;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

// Real models: clone the voice in a WAV through the YouTube backend, read Vietnamese with it,
// then check a new backend has forgotten it. Run: --speaker-voice-smoke <wav>.
internal static class SpeakerVoiceSmoke
{
    public static async Task RunAsync(string wavPath)
    {
        byte[] pcm = Pcm16k(wavPath, seconds: 8);
        Console.WriteLine($"Sample: {pcm.Length / 2 / 16000.0:0.0}s of 16 kHz mono from {Path.GetFileName(wavPath)}");
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        string name;
        await using (var backend = new YouTubeLocalBackend(LocalModels.Discover()))
        {
            if (!backend.HasSpeakerVoice) throw new Exception("speaker_encoder.onnx / denoiser.onnx are missing.");
            await backend.WarmUpAsync(reading: true);
            // Choosing "Giọng người nói" loads the cloning models in the background: reading goes on meanwhile.
            backend.WarmSpeakerVoice();
            var watch = Stopwatch.StartNew();
            await backend.SynthesizeAsync("Xin chào các bạn.", VieNeuReadbackAudio.DefaultVoice, timeout.Token);
            Console.WriteLine($"PASS read during the warm-up in {watch.Elapsed.TotalSeconds:0.0}s");
            if (watch.Elapsed > TimeSpan.FromSeconds(6)) throw new Exception("Warming the speaker voice must not block reading.");
            await Task.Delay(TimeSpan.FromSeconds(25), timeout.Token); // the viewer's ~8 s of speech, and more
            watch.Restart();
            name = await backend.EnrollSpeakerAsync("smokevideo1", pcm, 16000, timeout.Token);
            Console.WriteLine($"PASS enrolled speaker voice {name} in {watch.Elapsed.TotalSeconds:0.0}s after the warm-up");
            if (watch.Elapsed > TimeSpan.FromSeconds(4)) throw new Exception("After the warm-up, enrolling should take a few seconds at most.");
            if (backend.SpeakerVoiceFor("smokevideo1") != name) throw new Exception("The voice is not cached for its video.");
            watch.Restart();
            if (await backend.EnrollSpeakerAsync("smokevideo1", pcm, 16000, timeout.Token) != name || watch.ElapsedMilliseconds > 50)
                throw new Exception("A second sample for the same video should come from the cache.");
            watch.Restart();
            byte[] wav = await backend.SynthesizeAsync("Cảm ơn các bạn đã theo dõi, hẹn gặp lại trong video tiếp theo.", name, timeout.Token);
            double seconds = WaveSeconds(wav);
            Console.WriteLine($"PASS read with the speaker voice in {watch.Elapsed.TotalSeconds:0.0}s ({seconds:0.0}s of audio)");
            if (seconds < 1) throw new Exception("The speaker-voice reading is too short.");
            string output = Path.Combine(Path.GetTempPath(), "LiveCaptionVN-speaker-voice-smoke.wav");
            File.WriteAllBytes(output, wav);
            Console.WriteLine("  saved for listening: " + output);
        }
        await using (var fresh = new YouTubeLocalBackend(LocalModels.Discover()))
        {
            if (fresh.SpeakerVoiceFor("smokevideo1") is not null) throw new Exception("A new backend must not know the old voice.");
            byte[] wav = await fresh.SynthesizeAsync("Xin chào.", name, timeout.Token);
            if (WaveSeconds(wav) <= 0) throw new Exception("A stale voice name should fall back to the default voice.");
            Console.WriteLine("PASS voice forgotten after restart; a stale name reads with the default voice");
        }
    }

    // Mono 16 kHz int16, the extension's format.
    static byte[] Pcm16k(string path, double seconds)
    {
        using var reader = new AudioFileReader(path);
        ISampleProvider source = reader.WaveFormat.Channels > 1 ? new StereoToMonoSampleProvider(reader) : reader;
        if (source.WaveFormat.SampleRate != 16000) source = new WdlResamplingSampleProvider(source, 16000);
        var samples = new float[(int)(16000 * seconds)];
        int read = 0, n;
        while (read < samples.Length && (n = source.Read(samples.AsSpan(read))) > 0) read += n;
        var pcm = new byte[read * 2];
        for (int i = 0; i < read; i++)
            BitConverter.TryWriteBytes(pcm.AsSpan(i * 2), (short)Math.Clamp(samples[i] * 32767, short.MinValue, short.MaxValue));
        return pcm;
    }

    static double WaveSeconds(byte[] wav)
    {
        using var reader = new WaveFileReader(new MemoryStream(wav));
        return reader.TotalTime.TotalSeconds;
    }
}

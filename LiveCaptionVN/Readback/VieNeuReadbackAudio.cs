using System.IO;

namespace LiveCaptionVN;

// Names of cloned voices the worker still holds: it keeps the newest 8 (speaker_voice.py), and so does this.
internal sealed class SpeakerVoiceNames
{
    internal const int Capacity = 8;
    private readonly LinkedList<string> names = new();
    public void Add(string name)
    {
        names.Remove(name); names.AddLast(name);
        while (names.Count > Capacity) names.RemoveFirst();
    }
    public bool Contains(string name) => names.Contains(name);
}

internal sealed class VieNeuReadbackAudio(LocalModels models) : ITempoReadbackAudio, IAsyncDisposable
{
    internal const string DefaultVoice = "Xuân Vĩnh";
    internal const string FemaleVoice = "Quỳnh Anh";
    private readonly LocalWorker worker = new(models, "synthesize");
    private readonly CancellationTokenSource lifetime = new();
    private readonly object gate = new();
    private Task? startup;
    // Voices cloned through this worker. The worker keeps them in memory only, so a name from an
    // earlier worker means nothing here.
    private readonly SpeakerVoiceNames enrolled = new();
    internal const string SpeakerPrefix = "speaker:";

    public Task WarmUpAsync()
    {
        lock (gate)
        {
            lifetime.Token.ThrowIfCancellationRequested();
            return startup ??= worker.StartAsync(lifetime.Token);
        }
    }

    internal static bool IsInstalled(LocalModels models) =>
        File.Exists(Path.Combine(models.Root, ".local-runtime", "youtube", "Scripts", "python.exe")) &&
        File.Exists(Path.Combine(models.Root, "models", "vieneu-v3-turbo", "onnx_update", "vieneu_prefill.onnx"));

    public bool Knows(string voice)
    {
        if (!voice.StartsWith(SpeakerPrefix, StringComparison.Ordinal)) return true;
        lock (gate) return enrolled.Contains(voice);
    }

    public async Task<string> EnrollAsync(byte[] pcm16, int sampleRate, CancellationToken token)
    {
        await WarmUpAsync().WaitAsync(token).ConfigureAwait(false);
        string name = await worker.EnrollAsync(pcm16, sampleRate, token).ConfigureAwait(false);
        lock (gate) enrolled.Add(name);
        return name;
    }

    public async Task WarmSpeakerAsync(CancellationToken token)
    {
        await WarmUpAsync().WaitAsync(token).ConfigureAwait(false);
        await worker.WarmSpeakerAsync(token).ConfigureAwait(false);
    }

    public async Task<byte[]> SynthesizeAsync(string text, string voice, CancellationToken token)
    {
        // A lost cloned voice must not fail every sentence: read it with the default voice instead.
        if (!Knows(voice)) voice = DefaultVoice;
        await WarmUpAsync().WaitAsync(token).ConfigureAwait(false);
        using var response = await worker.RequestAsync("synthesize", text, token, voice).ConfigureAwait(false);
        return response.RootElement.GetProperty("wav").GetBytesFromBase64();
    }

    public Task PlayAsync(byte[] audio, CancellationToken token) => MemoryAudioPlayer.PlayWaveAsync(audio, token);
    public Task PlayAsync(byte[] audio, double tempo, CancellationToken token) => MemoryAudioPlayer.PlayWaveAsync(audio, tempo, token);

    public void Abort()
    {
        lock (gate) { lifetime.Cancel(); worker.Abort(); }
    }

    public async ValueTask DisposeAsync()
    {
        Abort();
        if (startup is not null)
            try { await startup.ConfigureAwait(false); } catch { /* Startup errors are reported to the caller. */ }
        await worker.DisposeAsync();
        lifetime.Dispose();
    }
}

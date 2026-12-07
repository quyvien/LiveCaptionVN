using System.IO;

namespace LiveCaptionVN;

internal sealed class VieNeuReadbackAudio(LocalModels models) : ITempoReadbackAudio, IAsyncDisposable
{
    internal const string DefaultVoice = "Xuân Vĩnh";
    internal const string FemaleVoice = "Quỳnh Anh";
    private readonly LocalWorker worker = new(models, "synthesize");
    private readonly CancellationTokenSource lifetime = new();
    private readonly object gate = new();
    private Task? startup;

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

    public async Task<byte[]> SynthesizeAsync(string text, string voice, CancellationToken token)
    {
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

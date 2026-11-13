using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace LiveCaptionVN;

public sealed class LocalWorker(LocalModels models) : IAsyncDisposable
{
    private Process? process;
    private readonly SemaphoreSlim gate = new(1, 1);
    private Task? errors;
    public async Task StartAsync(CancellationToken token)
    {
        models.Validate();
        var info = new ProcessStartInfo(models.Python)
        {
            UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = models.Root
        };
        foreach (string arg in new[] { "-u", models.Worker, models.Root }) info.ArgumentList.Add(arg);
        info.Environment["PYTHONUTF8"] = "1";
        info.Environment["HF_HUB_OFFLINE"] = "1";
        info.Environment["TRANSFORMERS_OFFLINE"] = "1";
        info.Environment.Remove("SPEECH_KEY"); info.Environment.Remove("SPEECH_REGION"); info.Environment.Remove("HF_TOKEN");
        process = Process.Start(info) ?? throw new UserMessageException("Không mở được runtime Python trên máy.");
        // Drain stderr without writing user text/audio or model traces to disk.
        errors = Task.Run(async () => { while (await process.StandardError.ReadLineAsync().ConfigureAwait(false) is not null) { } });
        using var registration = token.Register(Abort);
        string? ready = await process.StandardOutput.ReadLineAsync(token).AsTask().WaitAsync(TimeSpan.FromSeconds(120), token).ConfigureAwait(false);
        using var result = JsonDocument.Parse(ready ?? "{}");
        if (!result.RootElement.TryGetProperty("ready", out var ok) || !ok.GetBoolean())
            throw new UserMessageException("Không nạp được NLLB/Piper. Kiểm tra model và chạy lại scripts/Setup-LocalMode.ps1.");
    }
    public async Task<JsonDocument> RequestAsync(string operation, string text, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            token.ThrowIfCancellationRequested();
            if (process is null || process.HasExited) throw new UserMessageException("Runtime trên máy đã dừng. Bấm Bắt đầu để mở phiên mới.");
            await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new { op = operation, text })).ConfigureAwait(false);
            // Drain the reply even when a single TTS request is canceled. Killing the
            // shared worker on mute would also interrupt subtitle translation.
            string? line = await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(90)).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var response = JsonDocument.Parse(line ?? "{}");
            if (response.RootElement.TryGetProperty("error", out _) || line is null)
            {
                response.Dispose();
                throw new UserMessageException("Xử lý NLLB/Piper trên máy thất bại. Kiểm tra runtime và model.");
            }
            return response;
        }
        catch (TimeoutException) { Abort(); throw new UserMessageException("Xử lý trên máy quá 90 giây. Giảm tải máy rồi Bắt đầu lại."); }
        finally { gate.Release(); }
    }
    public void Abort()
    {
        try { if (process is not null && !process.HasExited) process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
    }
    public async ValueTask DisposeAsync()
    {
        Abort();
        if (process is not null)
        {
            await process.WaitForExitAsync().ConfigureAwait(false);
            if (errors is not null) await errors.ConfigureAwait(false);
            process.Dispose(); process = null;
        }
    }
}

public sealed class PiperReadbackAudio(LocalWorker worker) : IReadbackAudio
{
    public async Task<byte[]> SynthesizeAsync(string text, string voice, CancellationToken token)
    {
        using var response = await worker.RequestAsync("synthesize", text, token).ConfigureAwait(false);
        return Convert.FromBase64String(response.RootElement.GetProperty("wav").GetString()!);
    }
    public Task PlayAsync(byte[] pcm, CancellationToken token) => MemoryAudioPlayer.PlayWaveAsync(pcm, token);
}

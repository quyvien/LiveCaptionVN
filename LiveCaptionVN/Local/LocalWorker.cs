using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace LiveCaptionVN;

internal enum LocalWorkerMode { Video, LiveTranslation, Piper, YouTubeTranslation, VieNeu }

public sealed class LocalWorker : IAsyncDisposable
{
    private readonly LocalModels models;
    private readonly LocalWorkerMode mode;
    private readonly string modelName;
    private Process? process;
    private readonly SemaphoreSlim gate = new(1, 1);
    private Task? errors;

    public LocalWorker(LocalModels models, string? youtubeOperation = null) : this(models, youtubeOperation switch
    {
        null => LocalWorkerMode.Video,
        "translate" => LocalWorkerMode.YouTubeTranslation,
        "synthesize" => LocalWorkerMode.VieNeu,
        _ => throw new ArgumentOutOfRangeException(nameof(youtubeOperation))
    }) { }

    internal LocalWorker(LocalModels models, LocalWorkerMode mode)
    {
        this.models = models;
        this.mode = mode;
        modelName = mode switch
        {
            LocalWorkerMode.LiveTranslation => "NLLB",
            LocalWorkerMode.Piper => "Piper",
            LocalWorkerMode.YouTubeTranslation => "OPUS-MT",
            LocalWorkerMode.VieNeu => "VieNeu-TTS",
            _ => "NLLB/Piper"
        };
    }

    public async Task StartAsync(CancellationToken token)
    {
        bool youtubeRuntime = mode is LocalWorkerMode.YouTubeTranslation or LocalWorkerMode.VieNeu;
        string python = !youtubeRuntime ? models.Python : Path.Combine(models.Root,
            ".local-runtime", "youtube", "Scripts", "python.exe");
        if (!youtubeRuntime) models.Validate();
        else if (!File.Exists(python) ||
                 !Directory.Exists(Path.Combine(models.Root, "models",
                     mode == LocalWorkerMode.YouTubeTranslation ? "opus-mt-en-vi" : "vieneu-v3-turbo")))
            throw new UserMessageException("Thiếu model YouTube hoặc Python. Mở trang YouTube và bấm “Tải và cài đặt” hoặc “Thử lại”.");
        var info = new ProcessStartInfo(python)
        {
            UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = models.Root
        };
        string script = !youtubeRuntime ? models.Worker : Path.Combine(models.Scripts, "youtube_worker.py");
        foreach (string arg in new[] { "-u", script, models.Root }) info.ArgumentList.Add(arg);
        if (mode != LocalWorkerMode.Video)
            info.ArgumentList.Add(mode is LocalWorkerMode.LiveTranslation or LocalWorkerMode.YouTubeTranslation ? "translate" : "synthesize");
        info.Environment["PYTHONUTF8"] = "1";
        info.Environment["HF_HUB_OFFLINE"] = "1";
        info.Environment["TRANSFORMERS_OFFLINE"] = "1";
        info.Environment["HF_HUB_DISABLE_TELEMETRY"] = "1";
        if (youtubeRuntime)
            info.Environment["HF_HUB_CACHE"] = Path.Combine(models.Root, "models", "youtube-hf");
        ChildProcess.RemoveSecrets(info.Environment);
        process = Process.Start(info) ?? throw new UserMessageException("Không mở được runtime Python trên máy.");
        // Drain stderr without writing user text/audio or model traces to disk.
        errors = Task.Run(async () => { while (await process.StandardError.ReadLineAsync().ConfigureAwait(false) is not null) { } });
        using var registration = token.Register(Abort);
        string? ready = await process.StandardOutput.ReadLineAsync(token).AsTask().WaitAsync(TimeSpan.FromSeconds(120), token).ConfigureAwait(false);
        using var result = JsonDocument.Parse(ready ?? "{}");
        if (!result.RootElement.TryGetProperty("ready", out var ok) || !ok.GetBoolean())
            throw new UserMessageException($"Không nạp được {modelName}. Mở trang {(youtubeRuntime ? "YouTube & web" : "Nghe trực tiếp (hoặc Video & SRT)")} và bấm “Tải và cài đặt” hoặc “Thử lại”.");
    }
    /// <summary>source: the NLLB code of the text's language for "translate" (English when null).</summary>
    public Task<JsonDocument> RequestAsync(string operation, string text, CancellationToken token, string? voice = null, string? source = null)
        // The user's term list rides with every translation, so an edit applies to the next sentence.
        => SendAsync(new { op = operation, text, voice, src = source, glossary = operation == "translate" ? Glossary.Request : null }, token);

    /// <summary>Several sentences in one model pass ("translate_batch"); the translations come back in order.</summary>
    public async Task<string[]> TranslateBatchAsync(IReadOnlyList<string> texts, CancellationToken token, string? source = null)
    {
        using var response = await SendAsync(new { op = "translate_batch", texts, src = source, glossary = Glossary.Request }, token).ConfigureAwait(false);
        var result = response.RootElement.TryGetProperty("texts", out var items) && items.ValueKind == JsonValueKind.Array
            ? items.EnumerateArray().Select(item => item.GetString() ?? "").ToArray() : [];
        if (result.Length != texts.Count || result.Any(string.IsNullOrWhiteSpace))
            throw new UserMessageException($"{modelName} trả về bản dịch trống hoặc thiếu câu.");
        return result;
    }

    /// <summary>Clones a voice from int16 mono PCM ("enroll"); returns its name, valid while this worker runs.</summary>
    public async Task<string> EnrollAsync(byte[] pcm16, int sampleRate, CancellationToken token)
    {
        using var response = await SendAsync(new { op = "enroll", pcm = Convert.ToBase64String(pcm16), sr = sampleRate }, token).ConfigureAwait(false);
        return response.RootElement.TryGetProperty("voice", out var voice) && voice.GetString() is { Length: > 0 } name
            ? name : throw new UserMessageException("Không lấy được giọng người nói từ mẫu âm thanh.");
    }

    // Starts loading the voice-cloning models on a worker thread; the reply comes back at once.
    public async Task WarmSpeakerAsync(CancellationToken token)
    {
        using var _ = await SendAsync(new { op = "warm_speaker" }, token).ConfigureAwait(false);
    }

    private async Task<JsonDocument> SendAsync(object request, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            token.ThrowIfCancellationRequested();
            if (process is null || process.HasExited) throw new UserMessageException("Runtime trên máy đã dừng. Bấm Bắt đầu để mở phiên mới.");
            await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request)).ConfigureAwait(false);
            // Drain canceled replies so the next request reads its own response.
            string? line = await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(90)).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var response = JsonDocument.Parse(line ?? "{}");
            if (response.RootElement.TryGetProperty("error", out _) || line is null)
            {
                response.Dispose();
                throw new UserMessageException($"Xử lý {modelName} trên máy thất bại. Kiểm tra runtime và model.");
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

public sealed class PiperReadbackAudio : ITempoReadbackAudio
{
    private readonly LocalWorker worker;
    private readonly Task ready;

    public PiperReadbackAudio(LocalWorker worker) : this(worker, Task.CompletedTask) { }

    internal PiperReadbackAudio(LocalWorker worker, Task ready)
    {
        this.worker = worker;
        this.ready = ready;
    }

    public async Task<byte[]> SynthesizeAsync(string text, string voice, CancellationToken token)
    {
        await ready.WaitAsync(token).ConfigureAwait(false);
        using var response = await worker.RequestAsync("synthesize", text, token).ConfigureAwait(false);
        return response.RootElement.GetProperty("wav").GetBytesFromBase64();
    }
    public Task PlayAsync(byte[] pcm, CancellationToken token) => MemoryAudioPlayer.PlayWaveAsync(pcm, token);
    public Task PlayAsync(byte[] pcm, double tempo, CancellationToken token) => MemoryAudioPlayer.PlayWaveAsync(pcm, tempo, token);
}

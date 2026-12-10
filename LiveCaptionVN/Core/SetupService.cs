using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;

namespace LiveCaptionVN;

/// <summary>Multilingual: the live pack plus multilingual Whisper, for speech other than English.</summary>
public enum SetupPack { YouTube, Live, Multilingual }

public sealed record SetupProgress(string Step, double Fraction, string? Detail);

public interface ISetupHost
{
    Task DownloadAsync(Uri url, string path, IProgress<double> progress, CancellationToken token);
    Task<int> RunAsync(string exe, IReadOnlyList<string> args, IReadOnlyDictionary<string, string> env, Action<string> line, CancellationToken token);
    long FreeBytes(string path);
}

/// <summary>Replays the old Setup-LocalMode.ps1 / Setup-YouTubeLocal.ps1 steps so the app can install its own runtime and models.</summary>
public sealed class SetupService(LocalModels models, ISetupHost? host = null)
{
    const string UvUrl = "https://github.com/astral-sh/uv/releases/download/0.13.8/uv-x86_64-pc-windows-msvc.zip";
    const string PythonVersion = "3.11.18";
    const string TorchIndex = "https://download.pytorch.org/whl/cpu";
    const string PyPiIndex = "https://pypi.org/simple";

    readonly ISetupHost host = host ?? new SystemSetupHost();
    CancellationToken token;
    sealed class Inline(Action<double> report) : IProgress<double> { public void Report(double value) => report(value); }

    /// <summary>Expected SHA256 of the uv zip (overridable for checks).</summary>
    public string UvSha256 { get; init; } = "529E78A9CEC6CD7E3E014F7ECD8BDA0C113969D4ED0F2EFEEDB85C30943325B8";

    public static long RequiredFreeBytes(SetupPack pack) => (pack == SetupPack.YouTube ? 4L : 8L) * 1024 * 1024 * 1024;

    sealed record Step(string Marker, string Title, double Weight, Func<Action<double>, Task> Run, Func<bool>? AlreadyDone = null);

    string Runtime => Path.Combine(models.Root, ".local-runtime");
    string Uv => Path.Combine(Runtime, "uv", "uv.exe");
    string BasePython => models.Python;
    string YouTubePython => Path.Combine(Runtime, "youtube", "Scripts", "python.exe");
    string MarkerPath(string marker) => Path.Combine(Runtime, "setup", marker + ".done");
    string LogPath => Path.Combine(models.Root, "setup.log");

    Dictionary<string, string> ChildEnv() => new()
    {
        ["UV_PYTHON_INSTALL_DIR"] = Path.Combine(Runtime, "python"),
        ["UV_CACHE_DIR"] = Path.Combine(Runtime, "cache"),
        ["PYTHONUTF8"] = "1",
        ["HF_HUB_DISABLE_TELEMETRY"] = "1",
        ["HF_HUB_DISABLE_XET"] = "1",
        ["HF_HUB_DOWNLOAD_TIMEOUT"] = "120",
        ["LIVECAPTIONVN_DATA"] = models.Root,
    };

    /// <summary>Both packs share the base venv, uv cache and markers, so only one install runs at a time, app-wide.</summary>
    static readonly SemaphoreSlim InstallGate = new(1, 1);

    public async Task InstallAsync(SetupPack pack, IProgress<SetupProgress> progress, CancellationToken token)
    {
        if (!await InstallGate.WaitAsync(0, CancellationToken.None))
            throw new UserMessageException("Đang cài một gói khác, hãy chờ xong rồi thử lại.");
        try { await InstallCoreAsync(pack, progress, token); }
        finally { InstallGate.Release(); }
    }

    async Task InstallCoreAsync(SetupPack pack, IProgress<SetupProgress> progress, CancellationToken token)
    {
        // Read before the marker folder exists: packs installed by the setup scripts have no .done files and count
        // as installed only while that folder is absent. Creating it must not make them look missing.
        bool markerless = !Directory.Exists(Path.GetDirectoryName(MarkerPath("x"))!);
        SetupPack[] scriptInstalled = !markerless ? [] : new[] { (SetupPack.Live, models.HasLivePack), (SetupPack.YouTube, models.HasYouTubePack) }
            .Where(entry => entry.Item2).Select(entry => entry.Item1).ToArray();
        // With the live pack in place, multilingual Whisper is the only thing left to fetch.
        bool liveReady = pack == SetupPack.Multilingual && models.HasLivePack;
        try
        {
            Directory.CreateDirectory(Runtime);
            Directory.CreateDirectory(Path.GetDirectoryName(MarkerPath("x"))!);
            // Now HasLivePack/HasYouTubePack read markers: record the script-installed steps as done.
            foreach (var installed in scriptInstalled)
                foreach (var step in BuildSteps(installed).Where(step => !File.Exists(MarkerPath(step.Marker))))
                    File.WriteAllText(MarkerPath(step.Marker), "installed before the marker folder existed");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new UserMessageException($"Không tạo được thư mục cài đặt {models.Root}: {ex.Message}");
        }
        this.token = token;
        Log($"=== Cài đặt gói {pack} {DateTime.Now:yyyy-MM-dd HH:mm:ss} ===");

        var steps = liveReady ? BuildSteps(pack).Where(s => s.Marker == WhisperSmallMarker).ToList() : BuildSteps(pack);
        bool StepDone(Step step) => File.Exists(MarkerPath(step.Marker)) || (step.AlreadyDone?.Invoke() ?? false);
        // Only multilingual Whisper left to fetch (the live pack is in place): about 470 MB, not a full install.
        // Likewise only the speaker-voice models (about 71 MB) left in a YouTube pack that is already installed.
        long need = liveReady || pack == SetupPack.Multilingual && steps.Where(s => s.Marker != WhisperSmallMarker).All(StepDone)
            || pack == SetupPack.YouTube && steps.Where(s => s.Marker != SpeakerVoiceMarker).All(StepDone)
            ? 1L * 1024 * 1024 * 1024 : RequiredFreeBytes(pack);
        long free = steps.All(StepDone) ? long.MaxValue : host.FreeBytes(models.Root); // A no-op rerun needs no space.
        if (free < need)
        {
            string text = $"Ổ đĩa chứa {models.Root} chỉ còn {free / 1024 / 1024 / 1024.0:0.0} GB trống; cần ít nhất {need / 1024 / 1024 / 1024} GB. Hãy giải phóng dung lượng rồi thử lại.";
            Log(text);
            throw new UserMessageException(text);
        }

        double total = steps.Sum(s => s.Weight), done = 0, last = 0;
        void Report(string title, double fraction, string? detail)
        {
            fraction = Math.Clamp(fraction, last, 1.0);
            last = fraction;
            progress.Report(new SetupProgress(title, fraction, detail));
        }

        foreach (var step in steps)
        {
            token.ThrowIfCancellationRequested();
            double start = done;
            if (StepDone(step))
            {
                done += step.Weight;
                Report(step.Title, done / total, "Đã có sẵn");
                continue;
            }
            Report(step.Title, start / total, null);
            Log($"--- {step.Title} ---");
            try
            {
                await step.Run(p => Report(step.Title, (start + step.Weight * Math.Clamp(p, 0, 1)) / total, null));
                File.WriteAllText(MarkerPath(step.Marker), DateTime.UtcNow.ToString("O"));
            }
            catch (OperationCanceledException) { Log($"{step.Title}: đã hủy."); throw; }
            catch (UserMessageException ex) { Log($"{step.Title}: {ex.Message}"); throw; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HttpRequestException or InvalidDataException or System.ComponentModel.Win32Exception)
            {
                Log($"{step.Title}: {ex}");
                throw new UserMessageException($"Bước \"{step.Title}\" thất bại: {ex.Message}. Chi tiết trong {LogPath}. Hãy thử lại.");
            }
            done += step.Weight;
            Report(step.Title, done / total, null);
        }
        progress.Report(new SetupProgress("Hoàn tất", 1.0, null));
        Log("=== Hoàn tất ===");
    }

    const string SpeakerVoiceMarker = "speaker-voice-models";
    List<Step> BuildSteps(SetupPack pack)
    {
        string baseVenv = Path.Combine(Runtime, "venv");
        var list = new List<Step>
        {
            new("uv", "Tải công cụ cài đặt uv", 3, DownloadUv, () => File.Exists(Uv)),
            new("python", "Cài Python cục bộ", 7, _ => Exec("Cài Python cục bộ", Uv, ["python", "install", PythonVersion, "--no-bin", "--no-registry"])),
            new("venv", "Tạo môi trường Python", 2, _ => Exec("Tạo môi trường Python", Uv, ["venv", "--python", PythonVersion, baseVenv]), () => File.Exists(BasePython)),
            new("base-requirements", "Cài PyTorch và thư viện suy luận", 30, _ => Exec("Cài PyTorch và thư viện suy luận", Uv, PipLocked(BasePython, "requirements.lock"))),
        };
        if (pack == SetupPack.YouTube)
        {
            list.Add(new("youtube-venv", "Tạo môi trường YouTube", 2, _ => Exec("Tạo môi trường YouTube", Uv, ["venv", "--python", BasePython, Path.Combine(Runtime, "youtube")]), () => File.Exists(YouTubePython)));
            list.Add(new("youtube-requirements", "Cài PyTorch và thư viện YouTube", 30, _ => Exec("Cài PyTorch và thư viện YouTube", Uv, PipLocked(YouTubePython, "youtube_requirements.lock"))));
            list.Add(new("youtube-models", "Tải model YouTube", 40, _ => Exec("Tải model YouTube", YouTubePython, [Path.Combine(models.Scripts, "download_youtube_models.py")])));
            // Added after 0.3.1: installs that already have youtube-models fetch only these ~71 MB. A deleted
            // file must be downloaded again, so the marker alone is not enough.
            if (!models.HasSpeakerVoice)
                try { File.Delete(MarkerPath(SpeakerVoiceMarker)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            list.Add(new(SpeakerVoiceMarker, "Tải model giọng người nói", 5, _ => Exec("Tải model giọng người nói", YouTubePython,
                [Path.Combine(models.Scripts, "download_youtube_models.py"), "--speaker-voice-only"])));
        }
        else
            list.Add(new("live-models", "Tải model Lồng tiếng", 50, _ => Exec("Tải model Lồng tiếng", BasePython, [Path.Combine(models.Scripts, "download_models.py")])));
        if (pack == SetupPack.Multilingual)
        {
            // The marker alone is not enough: a deleted model file must be downloaded again.
            if (!File.Exists(models.WhisperMultilingual))
                try { File.Delete(MarkerPath(WhisperSmallMarker)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            list.Add(new(WhisperSmallMarker, "Tải Whisper đa ngôn ngữ", 25, DownloadWhisperSmall));
        }
        return list;
    }

    // Every wheel (torch included) is pinned by version AND sha256 in the .lock files
    // (generated with `uv pip compile --generate-hashes`); a tampered package fails the install.
    string[] PipLocked(string python, string lockFile) => ["pip", "install", "--python", python, "--require-hashes",
        "-r", Path.Combine(models.Scripts, lockFile), "--index-url", TorchIndex, "--extra-index-url", PyPiIndex,
        "--index-strategy", "unsafe-best-match"];

    async Task DownloadUv(Action<double> report)
    {
        string zip = Path.Combine(Runtime, "uv.zip");
        await host.DownloadAsync(new Uri(UvUrl), zip, new Inline(report), token);
        string actual;
        await using (var stream = File.OpenRead(zip)) actual = Convert.ToHexString(await SHA256.HashDataAsync(stream));
        if (!string.Equals(actual, UvSha256, StringComparison.OrdinalIgnoreCase))
        {
            try { File.Delete(zip); } catch (IOException) { }
            throw new UserMessageException("Tệp uv tải về không khớp mã kiểm tra SHA256 nên đã bị xóa. Hãy kiểm tra kết nối mạng rồi thử lại.");
        }
        ZipFile.ExtractToDirectory(zip, Path.Combine(Runtime, "uv"), overwriteFiles: true);
        try { File.Delete(zip); } catch (IOException) { }
    }

    // Pinned like download_models.py: a changed upstream file fails the download instead of being loaded.
    const string WhisperSmallMarker = "whisper-small";
    // Pinned to a commit (same as download_models.py WHISPER_REVISION), never a moving branch.
    const string WhisperSmallUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-small.bin";
    public string WhisperSmallSha256 { get; init; } = "1BE3A9B2063867B937E64E2EC7483364A79917E157FA98C5D94B5C1FFFEA987B";

    async Task DownloadWhisperSmall(Action<double> report)
    {
        string path = models.WhisperMultilingual;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        Log("> " + WhisperSmallUrl);
        await host.DownloadAsync(new Uri(WhisperSmallUrl), path, new Inline(report), token);
        string actual;
        await using (var stream = File.OpenRead(path)) actual = Convert.ToHexString(await SHA256.HashDataAsync(stream, token));
        if (!string.Equals(actual, WhisperSmallSha256, StringComparison.OrdinalIgnoreCase))
        {
            try { File.Delete(path); } catch (IOException) { }
            throw new UserMessageException("Tệp Whisper tải về không khớp mã kiểm tra SHA256 nên đã bị xóa. Hãy kiểm tra kết nối mạng rồi thử lại.");
        }
    }

    async Task Exec(string title, string exe, IReadOnlyList<string> args)
    {
        Log("> " + exe + " " + string.Join(" ", args));
        var output = new List<string>();
        int code;
        try { code = await host.RunAsync(exe, args, ChildEnv(), line => { Log(line); lock (output) output.Add(line); }, token); }
        catch (System.ComponentModel.Win32Exception ex) { throw new UserMessageException($"Bước \"{title}\" không chạy được ({ex.Message}). Chi tiết trong {LogPath}."); }
        if (code != 0) { lock (output) throw new UserMessageException(DescribeFailure(title, code, output, LogPath)); }
    }

    static readonly System.Text.RegularExpressions.Regex ErrorLine = new(
        @"error|mismatch|failed|exception|denied|not found|no space|cannot|could not", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    static readonly System.Text.RegularExpressions.Regex NetworkLine = new(
        @"timed? ?out|connection|getaddrinfo|name resolution|resolve host|ssl|certificate|network|urlopen|http(s)? ?error|\b50[234]\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>The failure in the user's terms: the step, the tool's own error line, and a hint that fits it.
    /// Only a network error asks to check the connection; anything else would send the user the wrong way.</summary>
    internal static string DescribeFailure(string title, int code, IReadOnlyList<string> output, string logPath)
    {
        var lines = output.Select(line => line.Trim()).Where(line => line.Length > 0).ToList();
        string? reason = lines.LastOrDefault(ErrorLine.IsMatch) ?? lines.LastOrDefault();
        if (reason is { Length: > 220 }) reason = reason[..217] + "…";
        string hint = reason is not null && NetworkLine.IsMatch(reason)
            ? "Hãy kiểm tra kết nối mạng rồi thử lại."
            : "Hãy thử lại; nếu vẫn lỗi, gửi kèm tệp nhật ký khi báo lỗi.";
        return $"Bước \"{title}\" thất bại (mã lỗi {code})" + (reason is null ? "." : $": {reason}") + $" Chi tiết trong {logPath}. {hint}";
    }

    readonly object logLock = new();
    void Log(string line)
    {
        try { lock (logLock) File.AppendAllText(LogPath, line + Environment.NewLine, Encoding.UTF8); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

public sealed class SystemSetupHost : ISetupHost
{
    static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    public async Task DownloadAsync(Uri url, string path, IProgress<double> progress, CancellationToken token)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string partial = path + ".partial";
        using (var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token))
        {
            response.EnsureSuccessStatusCode();
            long? length = response.Content.Headers.ContentLength;
            await using var source = await response.Content.ReadAsStreamAsync(token);
            await using var target = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);
            var buffer = new byte[81920];
            long read = 0; int n;
            while ((n = await source.ReadAsync(buffer, token)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, n), token);
                read += n;
                if (length > 0) progress.Report((double)read / length.Value);
            }
        }
        File.Move(partial, path, true);
        progress.Report(1);
    }

    public async Task<int> RunAsync(string exe, IReadOnlyList<string> args, IReadOnlyDictionary<string, string> env, Action<string> line, CancellationToken token)
    {
        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string arg in args) info.ArgumentList.Add(arg);
        foreach (var (key, value) in env) info.Environment[key] = value;
        ChildProcess.RemoveSecrets(info.Environment);
        using var process = new Process { StartInfo = info };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) line(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) line(e.Data); };
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        using var registration = token.Register(() => { try { process.Kill(true); } catch (InvalidOperationException) { } });
        await process.WaitForExitAsync(token);
        process.WaitForExit();
        return process.ExitCode;
    }

    public long FreeBytes(string path)
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!).AvailableFreeSpace; }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { return long.MaxValue; }
    }
}

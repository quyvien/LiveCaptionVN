using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using LiveCaptionVN;

internal static class SetupChecks
{
    sealed class Sync<T>(Action<T> handler) : IProgress<T> { public void Report(T value) => handler(value); }

    internal sealed class FakeHost : ISetupHost
    {
        public List<string> Calls = new();
        public List<IReadOnlyDictionary<string, string>> Envs = new();
        public long Free = long.MaxValue;
        public string? FailContaining;
        public byte[] Zip = MakeZip();
        public Task DownloadAsync(Uri url, string path, IProgress<double> progress, CancellationToken token)
        {
            Calls.Add("download " + url);
            progress.Report(0.5); File.WriteAllBytes(path, Zip); progress.Report(1);
            return Task.CompletedTask;
        }
        /// <summary>When set, every command waits on this before finishing (to hold an install open).</summary>
        public Task? Block;
        public TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<int> RunAsync(string exe, IReadOnlyList<string> args, IReadOnlyDictionary<string, string> env, Action<string> line, CancellationToken token)
        {
            string call = Path.GetFileName(exe) + " " + string.Join(" ", args.Select(a => a.Replace('\\', '/')));
            Calls.Add(call); line("out: " + call); Envs.Add(env);
            Entered.TrySetResult();
            if (Block is not null) await Block.WaitAsync(token);
            return FailContaining is not null && call.Contains(FailContaining) ? 3 : 0;
        }
        public long FreeBytes(string path) => Free;
        public static byte[] MakeZip()
        {
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            {
                var entry = zip.CreateEntry("uv.exe"); entry.LastWriteTime = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero); // Deterministic bytes, so the SHA256 is stable.
                using var w = new StreamWriter(entry.Open()); w.Write("fake uv");
            }
            return ms.ToArray();
        }
    }

    static void RunSetupService(Action<bool, string> check)
    {
        string temp = Path.Combine(Path.GetTempPath(), "LiveCaptionVN-svc-" + Guid.NewGuid().ToString("N"));
        try
        {
            string hash = Convert.ToHexString(SHA256.HashData(FakeHost.MakeZip()));
            LocalModels Fresh(string name) => new(Path.Combine(temp, name), Path.Combine(temp, "app", "local"));
            var steps = new List<SetupProgress>();
            var progress = new Sync<SetupProgress>(steps.Add);

            check(SetupService.RequiredFreeBytes(SetupPack.YouTube) == 4L * 1024 * 1024 * 1024 &&
                  SetupService.RequiredFreeBytes(SetupPack.Live) == 8L * 1024 * 1024 * 1024, "Required free space is 4 GB (YouTube) / 8 GB (Live)");

            var low = new FakeHost { Free = SetupService.RequiredFreeBytes(SetupPack.YouTube) - 1 };
            string? lowMessage = null;
            try { new SetupService(Fresh("low"), low) { UvSha256 = hash }.InstallAsync(SetupPack.YouTube, progress, default).GetAwaiter().GetResult(); }
            catch (UserMessageException ex) { lowMessage = ex.Message; }
            check(lowMessage is not null && low.Calls.Count == 0, "Low disk space throws a Vietnamese message before any download");

            var host = new FakeHost();
            var yt = Fresh("yt");
            new SetupService(yt, host) { UvSha256 = hash }.InstallAsync(SetupPack.YouTube, progress, default).GetAwaiter().GetResult();
            string rt = Path.Combine(yt.Root, ".local-runtime").Replace('\\', '/');
            string py = rt + "/venv/Scripts/python.exe", ypy = rt + "/youtube/Scripts/python.exe";
            string idx = "--index-url https://download.pytorch.org/whl/cpu --extra-index-url https://pypi.org/simple --index-strategy unsafe-best-match";
            string scripts = yt.Scripts.Replace('\\', '/');
            var expected = new[]
            {
                "download https://github.com/astral-sh/uv/releases/download/0.13.8/uv-x86_64-pc-windows-msvc.zip",
                "uv.exe python install 3.11.18 --no-bin --no-registry",
                $"uv.exe venv --python 3.11.18 {rt}/venv",
                $"uv.exe pip install --python {py} --require-hashes -r {scripts}/requirements.lock {idx}",
                $"uv.exe venv --python {py} {rt}/youtube",
                $"uv.exe pip install --python {ypy} --require-hashes -r {scripts}/youtube_requirements.lock {idx}",
                $"python.exe {scripts}/download_youtube_models.py",
                $"python.exe {scripts}/download_youtube_models.py --speaker-voice-only",
            };
            check(host.Calls.SequenceEqual(expected), "YouTube pack runs uv, python, venvs, pip installs and model download in order");
            if (!host.Calls.SequenceEqual(expected)) Console.WriteLine(string.Join("\n", host.Calls));
            // The fake host runs no script: put the speaker-voice files where the real download would.
            foreach (string name in new[] { "speaker_encoder.onnx", "denoiser.onnx" })
            { Directory.CreateDirectory(Path.Combine(yt.Root, "models", "vieneu-v3-turbo")); File.WriteAllText(Path.Combine(yt.Root, "models", "vieneu-v3-turbo", name), "x"); }
            check(File.Exists(Path.Combine(yt.Root, ".local-runtime", "uv", "uv.exe")) && !File.Exists(Path.Combine(yt.Root, ".local-runtime", "uv.zip")), "uv is extracted and the zip removed");
            var env = host.Envs[0];
            check(env["UV_PYTHON_INSTALL_DIR"] == Path.Combine(yt.Root, ".local-runtime", "python") && env["UV_CACHE_DIR"] == Path.Combine(yt.Root, ".local-runtime", "cache") &&
                  env["PYTHONUTF8"] == "1" && env["HF_HUB_DISABLE_TELEMETRY"] == "1" && env["HF_HUB_DISABLE_XET"] == "1" &&
                  env["HF_HUB_DOWNLOAD_TIMEOUT"] == "120" && env["LIVECAPTIONVN_DATA"] == yt.Root, "Child processes get the uv/HF/data-root environment");
            var scrubbed = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
            {
                ["SPEECH_KEY"] = "secret", ["speech_region"] = "x", ["GOOGLE_APPLICATION_CREDENTIALS"] = "c.json",
                ["HF_TOKEN"] = "t", ["GITHUB_TOKEN"] = "g", ["PATH"] = "keep",
            };
            ChildProcess.RemoveSecrets(scrubbed);
            check(scrubbed.Count == 1 && scrubbed.ContainsKey("PATH"), "Child processes never inherit cloud keys or tokens (any letter case)");
            var bridgeToken = new BrowserBridge();
            check(bridgeToken.TokenMatches(bridgeToken.Token) && !bridgeToken.TokenMatches(null) && !bridgeToken.TokenMatches("")
                  && !bridgeToken.TokenMatches(bridgeToken.Token[..^1]) && !bridgeToken.TokenMatches(bridgeToken.Token.ToLowerInvariant() + "0"),
                "Pairing code check accepts only the exact code");
            check(File.Exists(Path.Combine(yt.Root, "setup.log")) && File.ReadAllText(Path.Combine(yt.Root, "setup.log")).Contains("download_youtube_models.py"), "setup.log is written under the data root");
            check(steps.Count > 0 && steps[^1].Fraction == 1.0 && steps.Zip(steps.Skip(1), (a, b) => b.Fraction >= a.Fraction).All(x => x) &&
                  steps.All(s => s.Fraction is >= 0 and <= 1) && steps.All(s => !string.IsNullOrWhiteSpace(s.Step)), "Progress is non-decreasing and ends at exactly 1");

            host.Calls.Clear(); steps.Clear();
            new SetupService(yt, host) { UvSha256 = hash }.InstallAsync(SetupPack.YouTube, progress, default).GetAwaiter().GetResult();
            check(host.Calls.Count == 0 && steps.Count > 0 && steps[^1].Fraction == 1.0, "A second run after every step is done issues no commands");
            string denoiser = Path.Combine(yt.Root, "models", "vieneu-v3-turbo", "denoiser.onnx");
            File.Delete(denoiser); host.Calls.Clear();
            new SetupService(yt, host) { UvSha256 = hash }.InstallAsync(SetupPack.YouTube, progress, default).GetAwaiter().GetResult();
            check(host.Calls.SequenceEqual(new[] { $"python.exe {scripts}/download_youtube_models.py --speaker-voice-only" }),
                "A missing cloning model downloads only the speaker-voice models again");
            File.WriteAllText(denoiser, "x"); host.Calls.Clear();
            // An install that already has the pack only fetches ~71 MB: it must not ask for 4 GB free.
            File.Delete(denoiser); host.Free = 2L * 1024 * 1024 * 1024; string? speakerSpace = null;
            try { new SetupService(yt, host) { UvSha256 = hash }.InstallAsync(SetupPack.YouTube, progress, default).GetAwaiter().GetResult(); }
            catch (UserMessageException ex) { speakerSpace = ex.Message; }
            check(speakerSpace is null && host.Calls.Count == 1, "Fetching only the speaker-voice models needs 1 GB free, not the full pack's 4 GB");
            File.WriteAllText(denoiser, "x"); host.Calls.Clear(); host.Free = long.MaxValue;

            host.Free = 0; string? fullMessage = null;
            try { new SetupService(yt, host) { UvSha256 = hash }.InstallAsync(SetupPack.YouTube, progress, default).GetAwaiter().GetResult(); }
            catch (UserMessageException ex) { fullMessage = ex.Message; }
            check(fullMessage is null && host.Calls.Count == 0, "A no-op rerun on a full drive succeeds (disk check skipped when every step has its marker)");
            try { new SetupService(yt, host) { UvSha256 = hash }.InstallAsync(SetupPack.Live, progress, default).GetAwaiter().GetResult(); }
            catch (UserMessageException ex) { fullMessage = ex.Message; }
            check(fullMessage is not null && fullMessage.Contains("GB") && host.Calls.Count == 0, "A pack with work left still checks free space");
            host.Free = long.MaxValue;

            new SetupService(yt, host) { UvSha256 = hash }.InstallAsync(SetupPack.Live, progress, default).GetAwaiter().GetResult();
            check(host.Calls.SequenceEqual(new[] { $"python.exe {scripts}/download_models.py" }), "Live pack after YouTube only downloads the live models");

            var liveHost = new FakeHost();
            new SetupService(Fresh("live"), liveHost) { UvSha256 = hash }.InstallAsync(SetupPack.Live, progress, default).GetAwaiter().GetResult();
            check(liveHost.Calls.Count == 5 && liveHost.Calls[^1].EndsWith("download_models.py") && !liveHost.Calls.Any(c => c.Contains("youtube")), "Live pack: uv, python, venv, hash-locked requirements, models");

            var bad = Fresh("bad");
            var badHost = new FakeHost();
            string? badMessage = null;
            try { new SetupService(bad, badHost).InstallAsync(SetupPack.YouTube, progress, default).GetAwaiter().GetResult(); }
            catch (UserMessageException ex) { badMessage = ex.Message; }
            check(badMessage is not null && !File.Exists(Path.Combine(bad.Root, ".local-runtime", "uv.zip")) &&
                  !File.Exists(Path.Combine(bad.Root, ".local-runtime", "uv", "uv.exe")) && badHost.Calls.Count == 1, "Wrong uv checksum throws, deletes the zip and does not extract");

            var fail = Fresh("fail");
            var failHost = new FakeHost { FailContaining = "requirements.lock" };
            string? failMessage = null;
            try { new SetupService(fail, failHost) { UvSha256 = hash }.InstallAsync(SetupPack.Live, progress, default).GetAwaiter().GetResult(); }
            catch (UserMessageException ex) { failMessage = ex.Message; }
            check(failMessage is not null && failMessage.Contains("thư viện") && !failHost.Calls.Any(c => c.EndsWith("download_models.py")), "A failing step throws a message naming it and stops");
            failHost.FailContaining = null; failHost.Calls.Clear();
            new SetupService(fail, failHost) { UvSha256 = hash }.InstallAsync(SetupPack.Live, progress, default).GetAwaiter().GetResult();
            check(failHost.Calls.Count == 2, "Retry resumes at the failed step");

            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var slowHost = new FakeHost { Block = release.Task };
            var first = Task.Run(() => new SetupService(Fresh("slow"), slowHost) { UvSha256 = hash }.InstallAsync(SetupPack.Live, progress, default));
            slowHost.Entered.Task.Wait(TimeSpan.FromSeconds(10));
            var otherHost = new FakeHost();
            string? busyMessage = null;
            try { new SetupService(Fresh("other"), otherHost) { UvSha256 = hash }.InstallAsync(SetupPack.YouTube, progress, default).GetAwaiter().GetResult(); }
            catch (UserMessageException ex) { busyMessage = ex.Message; }
            release.SetResult();
            bool firstFinished = first.Wait(TimeSpan.FromSeconds(10)) && first.IsCompletedSuccessfully;
            check(busyMessage == "Đang cài một gói khác, hãy chờ xong rồi thử lại." && otherHost.Calls.Count == 0 && firstFinished,
                "A second install while one is running is refused in Vietnamese and runs nothing");
            new SetupService(Fresh("other"), otherHost) { UvSha256 = hash }.InstallAsync(SetupPack.Live, progress, default).GetAwaiter().GetResult();
            check(otherHost.Calls.Count == 5, "The install lock is released once the first install ends");
        }
        finally { try { Directory.Delete(temp, true); } catch (IOException) { } }
    }

    public static void Run(Action<bool, string> check)
    {
        RunSetupService(check);
        string source = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "LiveCaptionVN"));
        string worker = File.ReadAllText(Path.Combine(source, "Local", "LocalWorker.cs")) + File.ReadAllText(Path.Combine(source, "Local", "LocalModels.cs"));
        check(!worker.Contains("Setup-LocalMode.ps1") && !worker.Contains("Setup-YouTubeLocal.ps1") && worker.Contains("“Tải và cài đặt” hoặc “Thử lại”"),
            "Missing-model errors point to the setup card, not unshipped PowerShell scripts");
        // Every model download is pinned by SHA-256, so its URL must name a fixed commit: on a moving branch
        // an upstream retrain replaces the file and every new install fails the checksum (Piper, 2026-11-20).
        string local = Path.Combine(source, "..", "local");
        var downloads = new[] { Path.Combine(source, "Core", "SetupService.cs"), Path.Combine(local, "download_models.py"),
            Path.Combine(local, "download_youtube_models.py") }.Select(File.ReadAllText).ToArray();
        check(downloads.All(text => !System.Text.RegularExpressions.Regex.IsMatch(text, @"huggingface\.co/[^""\s]+/resolve/(main|master)/"))
            && downloads[1].Contains("resolve/{PIPER_REVISION}/") && downloads[1].Contains("resolve/{WHISPER_REVISION}/"),
            "Model downloads name a fixed Hugging Face commit, never a moving branch");
        string temp =Path.Combine(Path.GetTempPath(), "LiveCaptionVN-setup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        string? oldHome = Environment.GetEnvironmentVariable("LIVECAPTIONVN_HOME");
        try
        {
            Environment.SetEnvironmentVariable("LIVECAPTIONVN_HOME", temp);
            check(LocalModels.Discover(Path.Combine(temp, "app")).Root == Path.GetFullPath(temp), "LIVECAPTIONVN_HOME overrides discovery");
            string app = Path.Combine(temp, "app");
            Directory.CreateDirectory(Path.Combine(app, "local")); File.WriteAllText(Path.Combine(app, "local", "worker.py"), "");
            check(LocalModels.Discover(app).Scripts == Path.Combine(app, "local"), "LIVECAPTIONVN_HOME without scripts uses the app folder's local scripts");
            Directory.CreateDirectory(Path.Combine(temp, "local")); File.WriteAllText(Path.Combine(temp, "local", "worker.py"), "");
            check(LocalModels.Discover(app).Scripts == Path.Combine(Path.GetFullPath(temp), "local"), "LIVECAPTIONVN_HOME with its own local/worker.py keeps those scripts");
            Directory.Delete(Path.Combine(temp, "local"), true);
            Environment.SetEnvironmentVariable("LIVECAPTIONVN_HOME", null);

            var installed = LocalModels.Discover(app);
            check(installed.Root == Path.GetFullPath(LocalModels.DataRoot) && installed.Scripts == Path.Combine(app, "local"),
                "Installed build uses the per-user data root and app-shipped scripts");
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            check(LocalModels.DataRoot == Path.Combine(localAppData, "LiveCaptionVN-data") &&
                  !LocalModels.DataRoot.StartsWith(Path.Combine(localAppData, "LiveCaptionVN") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase),
                "Data root is %LOCALAPPDATA%/LiveCaptionVN-data, outside the Velopack install folder");
            check(installed.Worker == Path.Combine(app, "local", "worker.py"), "Worker script comes from the app folder");

            string repo = Path.Combine(temp, "repo");
            Directory.CreateDirectory(Path.Combine(repo, "LiveCaptionVN"));
            File.WriteAllText(Path.Combine(repo, "LiveCaptionVN", "LiveCaptionVN.csproj"), "");
            var dev = LocalModels.Discover(Path.Combine(repo, "LiveCaptionVN", "bin"));
            check(dev.Root == Path.GetFullPath(repo) && dev.Scripts == Path.Combine(Path.GetFullPath(repo), "local"), "Repo checkout keeps repo root and local scripts");

            string root = Path.Combine(temp, "data");
            var models = new LocalModels(root);
            check(!models.HasYouTubePack, "HasYouTubePack is false on an empty root");
            string python = Path.Combine(root, ".local-runtime", "youtube", "Scripts", "python.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(python)!); File.WriteAllText(python, "x");
            Directory.CreateDirectory(Path.Combine(root, "models", "opus-mt-en-vi"));
            File.WriteAllText(Path.Combine(root, "models", "opus-mt-en-vi", "config.json"), "{}");
            check(!models.HasYouTubePack, "HasYouTubePack needs the VieNeu model");
            string onnx = Path.Combine(root, "models", "vieneu-v3-turbo", "onnx_update");
            Directory.CreateDirectory(onnx); File.WriteAllText(Path.Combine(onnx, "vieneu_prefill.onnx"), "x");
            check(models.HasYouTubePack, "HasYouTubePack is true once runtime and models exist");
            check(!models.HasLivePack, "HasLivePack is false without the live models");

            string setup = Path.Combine(root, ".local-runtime", "setup");
            Directory.CreateDirectory(setup);
            check(!models.HasYouTubePack, "HasYouTubePack is false when the in-app setup folder lacks youtube-models.done");
            File.WriteAllText(Path.Combine(setup, "youtube-models.done"), "x");
            check(models.HasYouTubePack, "HasYouTubePack is true once youtube-models.done exists");
            check(!models.HasSpeakerVoice, "HasSpeakerVoice is false without the cloning models");
            File.WriteAllText(Path.Combine(root, "models", "vieneu-v3-turbo", "speaker_encoder.onnx"), "x");
            check(!models.HasSpeakerVoice, "HasSpeakerVoice needs both cloning models");
            File.WriteAllText(Path.Combine(root, "models", "vieneu-v3-turbo", "denoiser.onnx"), "x");
            check(models.HasSpeakerVoice, "HasSpeakerVoice is true once speaker_encoder.onnx and denoiser.onnx exist");

            foreach (string file in models.MissingFiles()) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, "x"); }
            check(!models.HasLivePack, "HasLivePack is false with the files but no live-models.done in the setup folder");
            File.WriteAllText(Path.Combine(setup, "live-models.done"), "x");
            check(models.HasLivePack, "HasLivePack is true once live-models.done exists");
            Directory.Delete(setup, true);
            check(models.HasLivePack && models.HasYouTubePack, "Script installs without a setup folder still count as installed");
        }
        finally
        {
            Environment.SetEnvironmentVariable("LIVECAPTIONVN_HOME", oldHome);
            try { Directory.Delete(temp, true); } catch (IOException) { }
        }
    }
}

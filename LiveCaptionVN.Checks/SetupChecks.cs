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
        public Task<int> RunAsync(string exe, IReadOnlyList<string> args, IReadOnlyDictionary<string, string> env, Action<string> line, CancellationToken token)
        {
            string call = Path.GetFileName(exe) + " " + string.Join(" ", args.Select(a => a.Replace('\\', '/')));
            Calls.Add(call); line("out: " + call); Envs.Add(env);
            return Task.FromResult(FailContaining is not null && call.Contains(FailContaining) ? 3 : 0);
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

            check(SetupService.RequiredFreeBytes(SetupPack.YouTube) == 2L * 1024 * 1024 * 1024 &&
                  SetupService.RequiredFreeBytes(SetupPack.Live) == 5L * 1024 * 1024 * 1024, "Required free space is 2 GB (YouTube) / 5 GB (Live)");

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
            string torch = "--index-url https://download.pytorch.org/whl/cpu";
            string scripts = yt.Scripts.Replace('\\', '/');
            var expected = new[]
            {
                "download https://github.com/astral-sh/uv/releases/download/0.13.8/uv-x86_64-pc-windows-msvc.zip",
                "uv.exe python install 3.11.18 --no-bin --no-registry",
                $"uv.exe venv --python 3.11.18 {rt}/venv",
                $"uv.exe pip install --python {py} torch==2.6.0+cpu {torch}",
                $"uv.exe pip install --python {py} -r {scripts}/requirements.txt",
                $"uv.exe venv --python {py} {rt}/youtube",
                $"uv.exe pip install --python {ypy} torch==2.6.0+cpu {torch}",
                $"uv.exe pip install --python {ypy} -r {scripts}/youtube_requirements.txt",
                $"python.exe {scripts}/download_youtube_models.py",
            };
            check(host.Calls.SequenceEqual(expected), "YouTube pack runs uv, python, venvs, pip installs and model download in order");
            if (!host.Calls.SequenceEqual(expected)) Console.WriteLine(string.Join("\n", host.Calls));
            check(File.Exists(Path.Combine(yt.Root, ".local-runtime", "uv", "uv.exe")) && !File.Exists(Path.Combine(yt.Root, ".local-runtime", "uv.zip")), "uv is extracted and the zip removed");
            var env = host.Envs[0];
            check(env["UV_PYTHON_INSTALL_DIR"] == Path.Combine(yt.Root, ".local-runtime", "python") && env["UV_CACHE_DIR"] == Path.Combine(yt.Root, ".local-runtime", "cache") &&
                  env["PYTHONUTF8"] == "1" && env["HF_HUB_DISABLE_TELEMETRY"] == "1" && env["HF_HUB_DISABLE_XET"] == "1" &&
                  env["HF_HUB_DOWNLOAD_TIMEOUT"] == "120" && env["LIVECAPTIONVN_DATA"] == yt.Root, "Child processes get the uv/HF/data-root environment");
            check(File.Exists(Path.Combine(yt.Root, "setup.log")) && File.ReadAllText(Path.Combine(yt.Root, "setup.log")).Contains("download_youtube_models.py"), "setup.log is written under the data root");
            check(steps.Count > 0 && steps[^1].Fraction == 1.0 && steps.Zip(steps.Skip(1), (a, b) => b.Fraction >= a.Fraction).All(x => x) &&
                  steps.All(s => s.Fraction is >= 0 and <= 1) && steps.All(s => !string.IsNullOrWhiteSpace(s.Step)), "Progress is non-decreasing and ends at exactly 1");

            host.Calls.Clear(); steps.Clear();
            new SetupService(yt, host) { UvSha256 = hash }.InstallAsync(SetupPack.YouTube, progress, default).GetAwaiter().GetResult();
            check(host.Calls.Count == 0 && steps.Count > 0 && steps[^1].Fraction == 1.0, "A second run after every step is done issues no commands");

            new SetupService(yt, host) { UvSha256 = hash }.InstallAsync(SetupPack.Live, progress, default).GetAwaiter().GetResult();
            check(host.Calls.SequenceEqual(new[] { $"python.exe {scripts}/download_models.py" }), "Live pack after YouTube only downloads the live models");

            var liveHost = new FakeHost();
            new SetupService(Fresh("live"), liveHost) { UvSha256 = hash }.InstallAsync(SetupPack.Live, progress, default).GetAwaiter().GetResult();
            check(liveHost.Calls.Count == 6 && liveHost.Calls[^1].EndsWith("download_models.py") && !liveHost.Calls.Any(c => c.Contains("youtube")), "Live pack: uv, python, venv, torch, requirements, models");

            var bad = Fresh("bad");
            var badHost = new FakeHost();
            string? badMessage = null;
            try { new SetupService(bad, badHost).InstallAsync(SetupPack.YouTube, progress, default).GetAwaiter().GetResult(); }
            catch (UserMessageException ex) { badMessage = ex.Message; }
            check(badMessage is not null && !File.Exists(Path.Combine(bad.Root, ".local-runtime", "uv.zip")) &&
                  !File.Exists(Path.Combine(bad.Root, ".local-runtime", "uv", "uv.exe")) && badHost.Calls.Count == 1, "Wrong uv checksum throws, deletes the zip and does not extract");

            var fail = Fresh("fail");
            var failHost = new FakeHost { FailContaining = "requirements.txt" };
            string? failMessage = null;
            try { new SetupService(fail, failHost) { UvSha256 = hash }.InstallAsync(SetupPack.Live, progress, default).GetAwaiter().GetResult(); }
            catch (UserMessageException ex) { failMessage = ex.Message; }
            check(failMessage is not null && failMessage.Contains("thư viện") && !failHost.Calls.Any(c => c.EndsWith("download_models.py")), "A failing step throws a message naming it and stops");
            failHost.FailContaining = null; failHost.Calls.Clear();
            new SetupService(fail, failHost) { UvSha256 = hash }.InstallAsync(SetupPack.Live, progress, default).GetAwaiter().GetResult();
            check(failHost.Calls.Count == 2, "Retry resumes at the failed step");
        }
        finally { try { Directory.Delete(temp, true); } catch (IOException) { } }
    }

    public static void Run(Action<bool, string> check)
    {
        RunSetupService(check);
        string temp = Path.Combine(Path.GetTempPath(), "LiveCaptionVN-setup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        string? oldHome = Environment.GetEnvironmentVariable("LIVECAPTIONVN_HOME");
        try
        {
            Environment.SetEnvironmentVariable("LIVECAPTIONVN_HOME", temp);
            check(LocalModels.Discover(Path.Combine(temp, "app")).Root == Path.GetFullPath(temp), "LIVECAPTIONVN_HOME overrides discovery");
            Environment.SetEnvironmentVariable("LIVECAPTIONVN_HOME", null);

            string app = Path.Combine(temp, "app");
            Directory.CreateDirectory(app);
            var installed = LocalModels.Discover(app);
            check(installed.Root == Path.GetFullPath(LocalModels.DataRoot) && installed.Scripts == Path.Combine(app, "local"),
                "Installed build uses the per-user data root and app-shipped scripts");
            check(LocalModels.DataRoot.EndsWith(Path.Combine("LiveCaptionVN", "data")), "Data root lives under LiveCaptionVN/data");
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
        }
        finally
        {
            Environment.SetEnvironmentVariable("LIVECAPTIONVN_HOME", oldHome);
            try { Directory.Delete(temp, true); } catch (IOException) { }
        }
    }
}

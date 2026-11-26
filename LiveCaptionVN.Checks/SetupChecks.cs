using System.IO;
using LiveCaptionVN;

internal static class SetupChecks
{
    public static void Run(Action<bool, string> check)
    {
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

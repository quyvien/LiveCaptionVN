using System.Diagnostics;
using System.IO;
using System.Collections.Concurrent;
using Microsoft.CognitiveServices.Speech;
using LiveCaptionVN;

internal static class ConfigurationChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        const string sampleKey = "test-only-configuration-sentinel";
        AzureSpeechSettings Load(string? key, string? region) => AzureSpeechSettings.Load(name =>
            name == AzureSpeechSettings.KeyVariable ? key : region);
        string Failure(string? key, string? region)
        {
            try { Load(key, region); throw new Exception("Expected configuration rejection"); }
            catch (UserMessageException ex) { return ex.Message; }
        }
        string both = Failure(null, null);
        check(both.Contains("SPEECH_KEY") && both.Contains("SPEECH_REGION"), "Configuration names both missing variables");
        string keyOnly = Failure(" \t", "southeastasia");
        check(keyOnly.Contains("SPEECH_KEY") && !keyOnly.Contains("SPEECH_REGION"), "Whitespace key reports only SPEECH_KEY missing");
        string regionOnly = Failure(sampleKey, " \r\n");
        check(regionOnly.Contains("SPEECH_REGION") && !regionOnly.Contains("SPEECH_KEY"), "Whitespace region reports only SPEECH_REGION missing");
        check(!regionOnly.Contains(sampleKey), "Missing-region error never exposes a configured key");
        check(both.Contains("cùng PowerShell") && both.Contains("VS Code"), "Missing configuration explains process inheritance and launch context");
        var snapshot = Load("  " + sampleKey + "  ", " SOUTHEASTASIA ");
        check(snapshot.Key == sampleKey && snapshot.Region == "southeastasia", "Shared configuration trims values and normalizes region");
        check(!snapshot.ToString().Contains(sampleKey), "Configuration ToString redacts key");
        check(Failure(sampleKey, "https://example.invalid/").Contains("SPEECH_REGION"), "Endpoint URL rejected as region without contacting Azure");

        string? originalKey = Environment.GetEnvironmentVariable("SPEECH_KEY");
        string? originalRegion = Environment.GetEnvironmentVariable("SPEECH_REGION");
        try
        {
            Environment.SetEnvironmentVariable("SPEECH_KEY", null);
            Environment.SetEnvironmentVariable("SPEECH_REGION", null);
            _ = new AzureTranslation(snapshot);
            _ = new AzureReadbackAudio(snapshot);
            check(true, "Translation and TTS accept the same snapshot without rereading missing environment");
            bool rejects = false;
            try { _ = new AzureReadbackAudio(); }
            catch (UserMessageException) { rejects = true; }
            check(rejects, "TTS without a snapshot uses the same missing-configuration validation");
        }
        finally
        {
            Environment.SetEnvironmentVariable("SPEECH_KEY", originalKey);
            Environment.SetEnvironmentVariable("SPEECH_REGION", originalRegion);
        }

        foreach (var code in new[] { CancellationErrorCode.AuthenticationFailure, CancellationErrorCode.ConnectionFailure })
        {
            string message = AzureSpeechErrors.Describe(code, "Azure TTS");
            check(code == CancellationErrorCode.AuthenticationFailure ? message.Contains("xác thực") : message.Contains("Mất kết nối"),
                $"SDK {code} is distinct from missing configuration");
            var audio = new FakeReadbackAudio { SynthesisFailure = new UserMessageException(message) };
            var reader = new SpeechReadback(audio);
            var reports = new ConcurrentQueue<string>(); reader.Status += reports.Enqueue;
            reader.Enqueue(new("id", "English", "Tiếng Việt", true), AzureReadbackAudio.HoaiMy); reader.Start();
            await ReadbackChecks.Until(() => reports.Any(x => x.Contains(message)));
            await reader.StopAsync();
            check(reports.Any(x => x.Contains(message) && x.Contains("Phụ đề tiếp tục")), $"TTS preserves safe {code} message without stopping subtitles");
        }

        string scripts = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "scripts", "Start-LiveCaptionVN.ps1"));
        var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
        };
        foreach (string arg in new[] { "-NoProfile", "-File", scripts, "-CheckConfiguration" }) start.ArgumentList.Add(arg);
        start.Environment["SPEECH_KEY"] = sampleKey;
        start.Environment["SPEECH_REGION"] = "southeastasia";
        using var child = Process.Start(start)!;
        Task<string> outputTask = child.StandardOutput.ReadToEndAsync();
        Task<string> errorTask = child.StandardError.ReadToEndAsync();
        await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        string output = await outputTask; string error = await errorTask;
        check(child.ExitCode == 0 && output.Contains("SPEECH_KEY [Process]: configured") && output.Contains("SPEECH_REGION [Process]: configured"),
            "PowerShell child inherits configured environment and diagnoses presence");
        check(!output.Contains(sampleKey) && !error.Contains(sampleKey), "PowerShell diagnostic output never prints SPEECH_KEY value");
        check(Environment.GetEnvironmentVariable("SPEECH_KEY") == originalKey && Environment.GetEnvironmentVariable("SPEECH_REGION") == originalRegion,
            "Child launch test leaves parent environment unchanged");
    }
}

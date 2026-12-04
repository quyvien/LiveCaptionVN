using System.IO;
using LiveCaptionVN;

internal static class LanguageChecks
{
    public static void Run(Action<bool, string> check)
    {
        check(SourceLanguages.All.Count == 10 && SourceLanguages.All.Select(x => x.Code).Distinct().Count() == 10,
            "Ten source languages, the most Azure continuous language identification accepts");
        // A screen reader names a ComboBox item by ToString(); a KeyValuePair read as "[en, Tiếng Anh]".
        check(SourceLanguages.Choices[0].ToString() == "Tự nhận diện" && SourceLanguages.Choices[1].ToString() == "Tiếng Anh"
            && SourceLanguages.Choices[1].Code == "en" && SourceLanguages.Choices.Count == 11,
            "Language picker items are named by their label for screen readers");
        RunFailureMessages(check);
        check(SourceLanguages.Find("ja-JP")?.Nllb == "jpn_Jpan" && SourceLanguages.Find("zh-Hans")?.Code == "zh"
            && SourceLanguages.Find("pt_BR")?.Code == "pt" && SourceLanguages.Find("en-US")?.IsEnglish == true
            && SourceLanguages.Find("vi") is null && SourceLanguages.Find("it") is null && SourceLanguages.Find(null) is null,
            "Language tags map to the supported list by their primary subtag");
        check(SourceLanguages.Guess("今日はニューラルネットワークを学びます")?.Code == "ja"
            && SourceLanguages.Guess("오늘은 신경망을 배워 보겠습니다")?.Code == "ko"
            && SourceLanguages.Guess("今天我们来学习神经网络")?.Code == "zh"
            && SourceLanguages.Guess("วันนี้เราจะเรียนรู้")?.Code == "th"
            && SourceLanguages.Guess("Сегодня мы узнаем")?.Code == "ru"
            && SourceLanguages.Guess("Hoy vamos a aprender cómo funciona una red neuronal en la práctica")?.Code == "es"
            && SourceLanguages.Guess("Today we are going to learn how it works")?.Code == "en",
            "Text without a tag is guessed by script, then by common words");
        check(SourceLanguages.Guess("Hôm nay chúng ta sẽ học về mạng nơ-ron") is null && SourceLanguages.Guess("") is null,
            "Vietnamese or empty text is not guessed as a source language");
        check(SourceLanguages.Resolve("ko", "Today we are going").Code == "ko",
            "A tag from the caption track wins over the text");
        check(LocalSpeechEngine.NeedsMultilingual("ja") && LocalSpeechEngine.NeedsMultilingual(SourceLanguages.Auto)
            && !LocalSpeechEngine.NeedsMultilingual("en"), "Only English keeps the English-only Whisper model");

        var models = new LocalModels(Path.Combine(Path.GetTempPath(), "LiveCaptionVN-missing-" + Guid.NewGuid().ToString("N")));
        bool explained = false;
        try { new LocalSpeechEngine().Load(models, "ja"); }
        catch (UserMessageException ex) { explained = ex.Message.Contains("Whisper đa ngôn ngữ"); }
        check(explained && !models.HasMultilingualPack, "Japanese without multilingual Whisper asks for the download instead of loading English Whisper");

        check(SourceLanguages.Guess("Vous êtes sûrs que le bateau est prêt ? Nous sommes à côté du dépôt.")?.Code == "fr",
            "French accents shared with Vietnamese (ê, ô) do not make French text count as Vietnamese");
        RunMultilingualSetup(check);

        var snapshot = new BrowserSnapshot("video123", 1, false, 1, false, CaptionLanguage: "ja");
        check(BrowserBridge.IsValid(snapshot) && BrowserBridge.IsValid(snapshot with { CaptionLanguage = "zh-Hans" })
            && !BrowserBridge.IsValid(snapshot with { CaptionLanguage = "ja\"><script>" })
            && !BrowserBridge.IsValid(snapshot with { CaptionLanguage = new string('a', 80) }),
            "Browser caption language is accepted only as a short language tag");
    }

    sealed class Sync<T>(Action<T> handler) : IProgress<T> { public void Report(T value) => handler(value); }

    // Real tool output from failed installs on 2026-12-04, plus a network failure.
    static void RunFailureMessages(Action<bool, string> check)
    {
        const string log = @"C:\data\setup.log", network = "kiểm tra kết nối mạng";
        string uv = SetupService.DescribeFailure("Cài Python cục bộ", 2, [
            "Downloading cpython-3.11.18-windows-x86_64-none (download) (24.3MiB)",
            " Downloaded cpython-3.11.18-windows-x86_64-none (download)",
            "error: Missing expected target directory for Python minor version link at `C:\\x\\cpython-3.11.18-windows-x86_64-none`"], log);
        string checksum = SetupService.DescribeFailure("Tải model Lồng tiếng", 1, [
            "Downloading vi_VN-vais1000-medium.onnx",
            "Checksum mismatch for vi_VN-vais1000-medium.onnx.partial; the file was removed. Run setup again."], log);
        string offline = SetupService.DescribeFailure("Tải model Lồng tiếng", 1, [
            "Downloading ggml-base.en.bin", "urllib.error.URLError: <urlopen error [Errno 11001] getaddrinfo failed>"], log);
        string silent = SetupService.DescribeFailure("Tạo môi trường Python", 3, [], log);
        check(uv.Contains("Missing expected target directory") && !uv.Contains(network)
            && checksum.Contains("Checksum mismatch") && !checksum.Contains(network) && checksum.Contains(log),
            "A failed setup step quotes the tool's own error and does not blame the network for a non-network error");
        check(offline.Contains("getaddrinfo failed") && offline.Contains(network)
            && silent.Contains("(mã lỗi 3).") && !silent.Contains(network),
            "Only a network error asks to check the connection; a step with no output still names its exit code");
    }

    static void RunMultilingualSetup(Action<bool, string> check)
    {
        string temp = Path.Combine(Path.GetTempPath(), "LiveCaptionVN-multi-" + Guid.NewGuid().ToString("N"));
        try
        {
            // The fake host writes the same bytes for every download, so one hash fits uv and Whisper.
            string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(SetupChecks.FakeHost.MakeZip()));
            var models = new LocalModels(Path.Combine(temp, "data"), Path.Combine(temp, "app", "local"));
            var progress = new Sync<SetupProgress>(_ => { });
            SetupService Service(SetupChecks.FakeHost host) => new(models, host) { UvSha256 = hash, WhisperSmallSha256 = hash };
            Service(new()).InstallAsync(SetupPack.Live, progress, default).GetAwaiter().GetResult();

            var small = new SetupChecks.FakeHost { Free = 2L * 1024 * 1024 * 1024 };
            Service(small).InstallAsync(SetupPack.Multilingual, progress, default).GetAwaiter().GetResult();
            check(File.Exists(models.WhisperMultilingual) && small.Calls.Count(c => c.Contains("ggml-small.bin")) == 1,
                "With the live pack installed, multilingual Whisper installs with 2 GB free (not the full 8 GB)");

            File.Delete(models.WhisperMultilingual);
            var again = new SetupChecks.FakeHost();
            Service(again).InstallAsync(SetupPack.Multilingual, progress, default).GetAwaiter().GetResult();
            check(File.Exists(models.WhisperMultilingual) && again.Calls.Any(c => c.Contains("ggml-small.bin")),
                "A deleted Whisper model is downloaded again despite the old done marker");

            // A live pack installed by the setup script: every file present, no marker folder.
            var script = new LocalModels(Path.Combine(temp, "script"), Path.Combine(temp, "script", "local"));
            foreach (string file in script.MissingFiles())
            { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, "x"); }
            // The YouTube pack too, also script-installed.
            foreach (string file in new[] { Path.Combine(script.Root, ".local-runtime", "youtube", "Scripts", "python.exe"),
                Path.Combine(script.Root, "models", "opus-mt-en-vi", "config.json"),
                Path.Combine(script.Root, "models", "vieneu-v3-turbo", "onnx_update", "model.onnx") })
            { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, "x"); }
            bool wasReady = script.HasLivePack && script.HasYouTubePack;
            var upgrade = new SetupChecks.FakeHost { Free = 2L * 1024 * 1024 * 1024 };
            new SetupService(script, upgrade) { UvSha256 = hash, WhisperSmallSha256 = hash }
                .InstallAsync(SetupPack.Multilingual, progress, default).GetAwaiter().GetResult();
            check(wasReady && upgrade.Calls.Count == 1 && upgrade.Calls[0].Contains("ggml-small.bin")
                && script.HasLivePack && script.HasYouTubePack && script.HasMultilingualPack,
                "Script-installed live and YouTube packs get only multilingual Whisper (2 GB free) and both still count as installed");
        }
        finally { try { Directory.Delete(temp, true); } catch (IOException) { } }
    }
}

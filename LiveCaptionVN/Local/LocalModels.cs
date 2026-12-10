using System.IO;

namespace LiveCaptionVN;

public sealed class LocalModels(string root, string? scripts = null)
{
    public string Root { get; } = Path.GetFullPath(root);
    /// <summary>Folder holding the app-shipped python scripts and requirements files.</summary>
    public string Scripts { get; } = Path.GetFullPath(scripts ?? Path.Combine(root, "local"));
    /// <summary>Per-user data, kept beside (not inside) the Velopack install folder %LOCALAPPDATA%\LiveCaptionVN, which uninstall deletes.</summary>
    public static string DataRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LiveCaptionVN-data");
    public string Python => Path.Combine(Root, ".local-runtime", "venv", "Scripts", "python.exe");
    public string Worker => Path.Combine(Scripts, "worker.py");
    public string Whisper => Path.Combine(Root, "models", "whisper", "ggml-base.en.bin");
    /// <summary>Multilingual Whisper for speech other than English: an optional download on top of the live pack.</summary>
    public string WhisperMultilingual => Path.Combine(Root, "models", "whisper", "ggml-small.bin");
    public string Nllb => Path.Combine(Root, "models", "nllb-200-distilled-600M");
    public string Piper => Path.Combine(Root, "models", "piper", "vi_VN-vais1000-medium.onnx");
    public string[] MissingFiles() => new[] { Python, Worker, Whisper, Piper, Piper + ".json",
        Path.Combine(Nllb, "config.json"), Path.Combine(Nllb, "pytorch_model.bin"),
        Path.Combine(Nllb, "tokenizer_config.json"), Path.Combine(Nllb, "sentencepiece.bpe.model"),
        Path.Combine(Nllb, "tokenizer.json"), Path.Combine(Nllb, "special_tokens_map.json") }
        .Where(path => !File.Exists(path) || new FileInfo(path).Length == 0).ToArray();
    /// <summary>In-app installs leave a .done marker per finished step, so a half-finished model download does not count;
    /// older script installs have no setup folder at all and still count.</summary>
    bool SetupStepDone(string marker)
    {
        string setup = Path.Combine(Root, ".local-runtime", "setup");
        return !Directory.Exists(setup) || File.Exists(Path.Combine(setup, marker + ".done"));
    }
    public bool HasLivePack => MissingFiles().Length == 0 && SetupStepDone("live-models");
    public bool HasMultilingualPack => HasLivePack && File.Exists(WhisperMultilingual) && SetupStepDone("whisper-small");
    public bool HasYouTubePack =>
        File.Exists(Path.Combine(Root, ".local-runtime", "youtube", "Scripts", "python.exe")) &&
        File.Exists(Path.Combine(Root, "models", "opus-mt-en-vi", "config.json")) &&
        Directory.Exists(Path.Combine(Root, "models", "vieneu-v3-turbo", "onnx_update")) &&
        Directory.EnumerateFiles(Path.Combine(Root, "models", "vieneu-v3-turbo", "onnx_update")).Any() &&
        SetupStepDone("youtube-models");
    // Voice cloning ("Giọng người nói"): VieNeu reads these two from its model folder.
    public string SpeakerEncoder => Path.Combine(Root, "models", "vieneu-v3-turbo", "speaker_encoder.onnx");
    public string Denoiser => Path.Combine(Root, "models", "vieneu-v3-turbo", "denoiser.onnx");
    public bool HasSpeakerVoice => File.Exists(SpeakerEncoder) && File.Exists(Denoiser);
    public void Validate()
    {
        var missing = MissingFiles();
        if (missing.Length > 0) throw new UserMessageException("Thiếu file cho Lồng tiếng trên máy:\n" +
            string.Join("\n", missing) + "\nMở trang Nghe trực tiếp (hoặc Video & SRT) và bấm “Tải và cài đặt” hoặc “Thử lại” để cài runtime và tải model; không cần khóa API.");
    }
    public static LocalModels Discover(string? baseDirectory = null)
    {
        baseDirectory ??= AppContext.BaseDirectory;
        string? configured = Environment.GetEnvironmentVariable("LIVECAPTIONVN_HOME");
        if (!string.IsNullOrWhiteSpace(configured))
        {
            // A data-only home has no scripts; the app-shipped ones next to the exe are used then.
            string homeScripts = Path.Combine(configured, "local");
            return new(configured, File.Exists(Path.Combine(homeScripts, "worker.py")) ? homeScripts : Path.Combine(baseDirectory, "local"));
        }
        for (var folder = new DirectoryInfo(baseDirectory); folder is not null; folder = folder.Parent)
            if (File.Exists(Path.Combine(folder.FullName, "LiveCaptionVN", "LiveCaptionVN.csproj"))) return new(folder.FullName);
        return new(DataRoot, Path.Combine(baseDirectory, "local"));
    }
}

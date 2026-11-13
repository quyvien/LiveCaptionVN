using System.IO;

namespace LiveCaptionVN;

public sealed class LocalModels(string root)
{
    public string Root { get; } = Path.GetFullPath(root);
    public string Python => Path.Combine(Root, ".local-runtime", "venv", "Scripts", "python.exe");
    public string Worker => Path.Combine(Root, "local", "worker.py");
    public string Whisper => Path.Combine(Root, "models", "whisper", "ggml-base.en.bin");
    public string Nllb => Path.Combine(Root, "models", "nllb-200-distilled-600M");
    public string Piper => Path.Combine(Root, "models", "piper", "vi_VN-vais1000-medium.onnx");
    public string[] MissingFiles() => new[] { Python, Worker, Whisper, Piper, Piper + ".json",
        Path.Combine(Nllb, "config.json"), Path.Combine(Nllb, "pytorch_model.bin"),
        Path.Combine(Nllb, "tokenizer_config.json"), Path.Combine(Nllb, "sentencepiece.bpe.model"),
        Path.Combine(Nllb, "tokenizer.json"), Path.Combine(Nllb, "special_tokens_map.json") }
        .Where(path => !File.Exists(path) || new FileInfo(path).Length == 0).ToArray();
    public void Validate()
    {
        var missing = MissingFiles();
        if (missing.Length > 0) throw new UserMessageException("Thiếu file cho Lồng tiếng trên máy:\n" +
            string.Join("\n", missing) + "\nChạy scripts/Setup-LocalMode.ps1 để cài runtime và tải model; không cần khóa API.");
    }
    public static LocalModels Discover()
    {
        string? configured = Environment.GetEnvironmentVariable("LIVECAPTIONVN_HOME");
        if (!string.IsNullOrWhiteSpace(configured)) return new(configured);
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
            if (File.Exists(Path.Combine(folder.FullName, "LiveCaptionVN", "LiveCaptionVN.csproj"))) return new(folder.FullName);
        return new(AppContext.BaseDirectory);
    }
}

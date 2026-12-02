using System.Text;
using Whisper.net;

namespace LiveCaptionVN;

public sealed record Transcript(string Text, string? Language);

public sealed class LocalSpeechEngine : IAsyncDisposable
{
    private WhisperFactory? factory;
    private WhisperProcessor? processor;
    private string? fixedLanguage;

    /// <summary>English uses the fast English-only model; any other choice, or auto-detection, uses multilingual Whisper.</summary>
    public static bool NeedsMultilingual(string language) => language != SourceLanguages.English.Code;

    public void Load(LocalModels models, string language)
    {
        bool multilingual = NeedsMultilingual(language);
        if (multilingual && !models.HasMultilingualPack)
            throw new UserMessageException("Nghe ngôn ngữ khác tiếng Anh cần Whisper đa ngôn ngữ. Bấm “Tải và cài đặt” ở thẻ gói nghe nhiều ngôn ngữ.");
        factory = WhisperFactory.FromPath(multilingual ? models.WhisperMultilingual : models.Whisper);
        var builder = factory.CreateBuilder().WithThreads(Math.Clamp(Environment.ProcessorCount - 2, 1, 6)).WithNoContext();
        if (language == SourceLanguages.Auto) { builder = builder.WithLanguageDetection(); fixedLanguage = null; }
        else { builder = builder.WithLanguage(language); fixedLanguage = language; }
        processor = builder.Build();
    }

    public async Task<Transcript> TranscribeAsync(float[] samples, CancellationToken token)
    {
        var text = new StringBuilder();
        string? language = fixedLanguage;
        await foreach (var segment in processor!.ProcessAsync(samples, token).ConfigureAwait(false))
        {
            text.Append(segment.Text);
            if (fixedLanguage is null && !string.IsNullOrEmpty(segment.Language)) language ??= segment.Language;
        }
        return new(text.ToString().Trim(), language);
    }

    public async ValueTask DisposeAsync()
    {
        if (processor is not null) { await processor.DisposeAsync().ConfigureAwait(false); processor = null; }
        factory?.Dispose(); factory = null;
    }
}

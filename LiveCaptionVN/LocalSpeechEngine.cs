using System.Text;
using Whisper.net;

namespace LiveCaptionVN;

public sealed class LocalSpeechEngine : IAsyncDisposable
{
    private WhisperFactory? factory;
    private WhisperProcessor? processor;
    public void Load(LocalModels models)
    {
        factory = WhisperFactory.FromPath(models.Whisper);
        processor = factory.CreateBuilder().WithLanguage("en").WithThreads(Math.Clamp(Environment.ProcessorCount - 2, 1, 6))
            .WithNoContext().Build();
    }
    public async Task<string> TranscribeAsync(float[] samples, CancellationToken token)
    {
        var text = new StringBuilder();
        await foreach (var segment in processor!.ProcessAsync(samples, token).ConfigureAwait(false)) text.Append(segment.Text);
        return text.ToString().Trim();
    }
    public async ValueTask DisposeAsync()
    {
        if (processor is not null) { await processor.DisposeAsync().ConfigureAwait(false); processor = null; }
        factory?.Dispose(); factory = null;
    }
}

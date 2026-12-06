using System.IO;
using System.Text;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Whisper.net;

namespace LiveCaptionVN;

/// <summary>Makes subtitles for a local video that has none: Whisper on the whole soundtrack, on this computer.
/// Unlike live listening there is no deadline, so each sentence keeps the timing Whisper found for it.</summary>
public static class VideoTranscriber
{
    internal const int SampleRate = 16000;
    // Bounded memory: the soundtrack is read and recognized five minutes at a time.
    const int ChunkSeconds = 300;

    /// <summary>Writes the subtitles as an SRT next to the video (same name), so the next open finds them.</summary>
    public static string SrtPathFor(string video) => Path.ChangeExtension(Path.GetFullPath(video), ".srt");

    public static async Task<IReadOnlyList<SubtitleCue>> TranscribeAsync(string video, LocalModels models, string language,
        IProgress<double> progress, CancellationToken token)
    {
        bool multilingual = LocalSpeechEngine.NeedsMultilingual(language);
        string model = multilingual ? models.WhisperMultilingual : models.Whisper;
        if (!File.Exists(model))
            throw new UserMessageException(multilingual
                ? "Tạo phụ đề cho ngôn ngữ khác tiếng Anh cần Whisper đa ngôn ngữ. Cài nó ở trang Nghe trực tiếp."
                : "Thiếu mô hình Whisper. Mở trang Nghe trực tiếp và bấm “Tải và cài đặt”.");
        var cues = new List<SubtitleCue>();
        await Task.Run(async () =>
        {
            using var reader = Open(video);
            double total = Math.Max(1, reader.TotalTime.TotalSeconds);
            var samples = ToSpeechFormat(reader);
            using var factory = WhisperFactory.FromPath(model);
            var builder = factory.CreateBuilder().WithThreads(Math.Clamp(Environment.ProcessorCount - 2, 1, 8));
            builder = language == SourceLanguages.Auto ? builder.WithLanguageDetection() : builder.WithLanguage(language);
            await using var processor = builder.Build();
            var buffer = new float[SampleRate * ChunkSeconds];
            double offset = 0;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                int read = 0, got;
                while (read < buffer.Length && (got = samples.Read(buffer.AsSpan(read))) > 0) read += got;
                if (read == 0) break;
                // Whisper needs at least a second of audio; a shorter tail is padded with silence.
                var chunk = buffer.AsSpan(0, Math.Max(read, SampleRate)).ToArray();
                if (read < SampleRate) Array.Clear(chunk, read, chunk.Length - read);
                await foreach (var segment in processor.ProcessAsync(chunk, token).ConfigureAwait(false))
                {
                    string text = Clean(segment.Text);
                    if (text.Length == 0) continue;
                    double start = offset + segment.Start.TotalSeconds, end = offset + segment.End.TotalSeconds;
                    end = Math.Max(start + .2, Math.Min(end, offset + read / (double)SampleRate + .5));
                    cues.Add(new($"asr-{cues.Count}", start, end, text, language == SourceLanguages.Auto ? segment.Language : language));
                    progress.Report(Math.Clamp(end / total, 0, 1));
                }
                offset += read / (double)SampleRate;
                progress.Report(Math.Clamp(offset / total, 0, 1));
                if (read < buffer.Length) break;
            }
        }, token).ConfigureAwait(false);
        if (cues.Count == 0) throw new UserMessageException("Không nghe được lời nói nào trong video.");
        return cues;
    }

    static WaveStream Open(string video)
    {
        try { return new MediaFoundationReader(video); }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or IOException or ArgumentException)
        { throw new UserMessageException("Không đọc được âm thanh của video. Thử MP4 H.264/AAC."); }
    }

    internal static ISampleProvider ToSpeechFormat(WaveStream reader)
    {
        ISampleProvider samples = reader.ToSampleProvider();
        if (samples.WaveFormat.Channels == 2) samples = new StereoToMonoSampleProvider(samples);
        else if (samples.WaveFormat.Channels > 2) samples = new MultiplexingSampleProvider([samples], 1);
        if (samples.WaveFormat.SampleRate != SampleRate) samples = new WdlResamplingSampleProvider(samples, SampleRate);
        return samples;
    }

    // Whisper marks silence and sounds in brackets ("[BLANK_AUDIO]", "(music)"); they are not speech.
    internal static string Clean(string text)
    {
        string cleaned = System.Text.RegularExpressions.Regex.Replace(text ?? "", @"\[[^\]]*\]|\([^)]*\)|[♪♫]", " ");
        cleaned = string.Join(' ', cleaned.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return cleaned.Any(char.IsLetterOrDigit) ? cleaned : "";
    }

    public static string ToSrt(IEnumerable<SubtitleCue> cues)
    {
        var text = new StringBuilder();
        int n = 0;
        foreach (var cue in cues)
            text.Append(++n).Append("\r\n").Append(DubLibrary.SrtTime(cue.Start)).Append(" --> ").Append(DubLibrary.SrtTime(cue.End))
                .Append("\r\n").Append(cue.English).Append("\r\n\r\n");
        return text.ToString();
    }
}

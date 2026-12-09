using System.Globalization;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;

namespace LiveCaptionVN;

/// <summary>English: the original text, in any source language. Language: its tag when the source gave one (e.g. the caption track).</summary>
public sealed record SubtitleCue(string Id, double Start, double End, string English, string? Language = null);

public static class TimedSubtitles
{
    private static readonly Regex Time = new(@"^(\d{1,3}):(\d{2}):(\d{2})[,.](\d{3})$", RegexOptions.CultureInvariant);
    public static IReadOnlyList<SubtitleCue> ParseSrt(string text)
    {
        var result = new List<SubtitleCue>();
        foreach (string block in Regex.Split(text.Trim('\uFEFF', '\r', '\n', ' '), @"\r?\n\s*\r?\n"))
        {
            var lines = block.Replace("\r", "").Split('\n');
            int index = Array.FindIndex(lines, x => x.Contains("-->"));
            if (index < 0) { if (!string.IsNullOrWhiteSpace(block)) throw new FormatException("Khối SRT thiếu mốc thời gian."); continue; }
            var ends = lines[index].Split("-->");
            double start = ParseTime(ends[0].Trim()), end = ParseTime(ends[1].Trim().Split(' ')[0]);
            string en = WebUtility.HtmlDecode(Regex.Replace(string.Join(" ", lines.Skip(index + 1)), "<[^>]*>", "")).Trim();
            if (end <= start || string.IsNullOrWhiteSpace(en)) throw new FormatException("SRT có đoạn rỗng hoặc thời gian kết thúc không hợp lệ.");
            if (en.Length > 4000 || result.Count >= 20000) throw new FormatException("Phụ đề quá lớn (tối đa 20.000 đoạn, 4.000 ký tự/đoạn).");
            result.Add(new($"srt-{result.Count}", start, end, en));
        }
        return result.OrderBy(x => x.Start).ThenBy(x => x.End).ToArray();
    }
    private static double ParseTime(string value)
    {
        var match = Time.Match(value);
        if (!match.Success) throw new FormatException("Mốc SRT phải có dạng 00:00:01,000.");
        int[] n = match.Groups.Cast<Group>().Skip(1).Select(x => int.Parse(x.Value, CultureInfo.InvariantCulture)).ToArray();
        if (n[1] > 59 || n[2] > 59) throw new FormatException("Mốc SRT có phút/giây ngoài giới hạn.");
        return n[0] * 3600 + n[1] * 60 + n[2] + n[3] / 1000d;
    }
}

/// <summary>Who says each line of a dialogue: a line that opens with a turn marker ("- ", "– ", ">>")
/// goes to the other speaker; any other line stays with the one before. Two speakers, 0 and 1.</summary>
public static class DialogueTurns
{
    // A dash before a digit may be a minus sign ("-5 degrees"), so it is not a turn.
    private static readonly Regex Marker = new(@"^\s*(?:>>+|[-–—]\s*(?=[^\d\s\-–—]))", RegexOptions.CultureInvariant);
    public static bool StartsTurn(string text) => Marker.IsMatch(text);
    public static IReadOnlyDictionary<string, int> Assign(IEnumerable<SubtitleCue> cues)
    {
        var result = new Dictionary<string, int>();
        int speaker = 0;
        bool any = false;
        foreach (var cue in cues.OrderBy(x => x.Start))
        {
            if (StartsTurn(cue.English)) { speaker = any ? 1 - speaker : 0; any = true; }
            result[cue.Id] = speaker;
        }
        return result;
    }
}

public static class YouTubeTrack
{
    private static readonly Regex SentenceEnd = new(@"[.!?…。！？][""'”’)\]」』]*$", RegexOptions.CultureInvariant);
    private static readonly Regex ClauseEnd = new(@"[,;:，、；：]$", RegexOptions.CultureInvariant);
    // Group the player's word pieces (auto captions) or lines (uploaded captions) into
    // sentence-sized cues. Auto captions may lack punctuation, so pauses and length also split.
    public static IReadOnlyList<SubtitleCue> ToCues(IEnumerable<BrowserCue> pieces, string prefix,
        double pauseSeconds = 1.0, int clauseWords = 18, int maxWords = 28, double maxSeconds = 8)
    {
        var result = new List<SubtitleCue>();
        var words = new List<string>();
        double start = 0, end = 0;
        void Flush()
        {
            if (words.Count == 0) return;
            result.Add(new($"yt-{prefix}-{result.Count}", start, Math.Max(end, start + .2), string.Join(" ", words)));
            words.Clear();
        }
        foreach (var piece in pieces.Where(x => !string.IsNullOrWhiteSpace(x.Text)).OrderBy(x => x.Start).ThenBy(x => x.End))
        {
            string text = WebUtility.HtmlDecode(Regex.Replace(piece.Text, @"\s+", " ")).Trim();
            if (text.Length == 0 || text.StartsWith('[') && text.EndsWith(']')) continue; // [Music], [Applause]
            if (words.Count > 0 && piece.Start - end > pauseSeconds) Flush();
            if (words.Count > 0 && DialogueTurns.StartsTurn(text)) Flush(); // A new speaker starts a new sentence.
            if (words.Count == 0) start = piece.Start;
            words.AddRange(text.Split(' '));
            // The last word of an auto-caption window keeps the window's end; do not let it hold the slot.
            end = Math.Min(piece.End, piece.Start + Math.Max(1.5, .6 * text.Split(' ').Length));
            int count = words.Count;
            if (SentenceEnd.IsMatch(text) || count >= clauseWords && ClauseEnd.IsMatch(text)
                || count >= maxWords || end - start >= maxSeconds) Flush();
        }
        Flush();
        return result;
    }
}

// Voice: the speaker voice the audio was made with, when the backend chooses one per cue.
public sealed record PreparedCue(SubtitleCue Cue, string Vietnamese, byte[] Audio, string? Voice = null);
public interface IVideoPreparation
{
    Task<PreparedCue> PrepareAsync(SubtitleCue cue, CancellationToken token);
    Task PlayAsync(byte[] audio, CancellationToken token);
}

// Separate translation lets VideoDubEngine translate the whole source ahead of the audio window.
public interface IStagedVideoPreparation : IVideoPreparation
{
    Task<string> TranslateAsync(SubtitleCue cue, CancellationToken token);
    Task<PreparedCue> PrepareAsync(SubtitleCue cue, string vietnamese, CancellationToken token);
    Task PlayAsync(byte[] audio, double slotSeconds, CancellationToken token);
}

/// <summary>Translates several sentences in one model pass, results in order: the look-ahead uses it.</summary>
public interface IBatchTranslation
{
    Task<IReadOnlyList<string>> TranslateManyAsync(IReadOnlyList<SubtitleCue> cues, CancellationToken token);
}

// YouTube full-track mode: text translated ahead of time (in batches when the translator offers them),
// VieNeu audio for the near window.
internal sealed class BrowserTrackPreparation(Func<SubtitleCue, CancellationToken, Task<string>> translate,
    IReadbackAudio audio, Func<string> voice, Func<SubtitleCue, string>? cueVoice = null,
    Func<IReadOnlyList<SubtitleCue>, CancellationToken, Task<IReadOnlyList<string>>>? translateMany = null) : IStagedVideoPreparation, IBatchTranslation
{
    internal const double MaxTempo = 1.35;
    public Task<string> TranslateAsync(SubtitleCue cue, CancellationToken token) => translate(cue, token);
    public async Task<IReadOnlyList<string>> TranslateManyAsync(IReadOnlyList<SubtitleCue> cues, CancellationToken token)
    {
        if (translateMany is not null) return await translateMany(cues, token).ConfigureAwait(false);
        var results = new List<string>(cues.Count);
        foreach (var cue in cues) results.Add(await translate(cue, token).ConfigureAwait(false));
        return results;
    }
    public async Task<PreparedCue> PrepareAsync(SubtitleCue cue, CancellationToken token)
        => await PrepareAsync(cue, await TranslateAsync(cue, token).ConfigureAwait(false), token).ConfigureAwait(false);
    public async Task<PreparedCue> PrepareAsync(SubtitleCue cue, string vietnamese, CancellationToken token)
    {
        string speaker = cueVoice?.Invoke(cue) ?? voice();
        var wav = await audio.SynthesizeAsync(vietnamese, speaker, token).ConfigureAwait(false);
        Diagnostics.Mark("video_audio_ready", cue.Id);
        return new(cue, vietnamese, wav, speaker);
    }
    public Task PlayAsync(byte[] wav, CancellationToken token) => audio.PlayAsync(wav, token);
    public Task PlayAsync(byte[] wav, double slotSeconds, CancellationToken token)
    {
        // Speed up slightly when Vietnamese runs longer than the English slot, instead of being cut.
        double tempo = Math.Clamp(WaveSeconds(wav) / Math.Max(.1, slotSeconds), 1, MaxTempo);
        return tempo > 1.02 && audio is ITempoReadbackAudio tempoAudio
            ? tempoAudio.PlayAsync(wav, tempo, token) : audio.PlayAsync(wav, token);
    }
    internal static double WaveSeconds(byte[] wav)
    {
        try
        {
            using var reader = new NAudio.Wave.WaveFileReader(new MemoryStream(wav, false));
            return reader.TotalTime.TotalSeconds;
        }
        catch (Exception ex) when (ex is FormatException or IOException or ArgumentException or InvalidOperationException)
        { return 0; } // Not a WAV container: play as is.
    }
}

public sealed class LocalVideoPreparation(LocalWorker worker) : IVideoPreparation
{
    public async Task<PreparedCue> PrepareAsync(SubtitleCue cue, CancellationToken token)
    {
        string vi = await TranslateAsync(cue, token).ConfigureAwait(false);
        var audio = await new PiperReadbackAudio(worker).SynthesizeAsync(vi, "piper", token).ConfigureAwait(false);
        Diagnostics.Mark("video_audio_ready", cue.Id);
        return new(cue, vi, audio);
    }
    public Task<string> TranslateAsync(SubtitleCue cue, CancellationToken token) => cached(cue, token);
    private Func<SubtitleCue, CancellationToken, Task<string>> cached => field ??= TranslationCache.Wrap("nllb", TranslateFreshAsync);
    private async Task<string> TranslateFreshAsync(SubtitleCue cue, CancellationToken token)
    {
        Diagnostics.Mark("video_translate_request", cue.Id);
        var source = SourceLanguages.Resolve(cue.Language, cue.English);
        using var tr = await worker.RequestAsync("translate", cue.English, token, source: source.Nllb).ConfigureAwait(false);
        string vi = tr.RootElement.GetProperty("text").GetString() ?? "";
        if (string.IsNullOrWhiteSpace(vi)) throw new UserMessageException("Bản dịch trống.");
        Diagnostics.Mark("video_translation_ready", cue.Id);
        return vi;
    }
    public Task PlayAsync(byte[] audio, CancellationToken token) => MemoryAudioPlayer.PlayWaveAsync(audio, token);
}

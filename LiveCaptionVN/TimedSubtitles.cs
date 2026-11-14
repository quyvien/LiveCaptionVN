using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace LiveCaptionVN;

public sealed record SubtitleCue(string Id, double Start, double End, string English);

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

public sealed record PreparedCue(SubtitleCue Cue, string Vietnamese, byte[] Audio);
public interface IVideoPreparation
{
    Task<PreparedCue> PrepareAsync(SubtitleCue cue, CancellationToken token);
    Task PlayAsync(byte[] audio, CancellationToken token);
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
    public async Task<string> TranslateAsync(SubtitleCue cue, CancellationToken token)
    {
        Diagnostics.Mark("video_translate_request", cue.Id);
        using var tr = await worker.RequestAsync("translate", cue.English, token).ConfigureAwait(false);
        string vi = tr.RootElement.GetProperty("text").GetString() ?? "";
        if (string.IsNullOrWhiteSpace(vi)) throw new UserMessageException("Bản dịch trống.");
        Diagnostics.Mark("video_translation_ready", cue.Id);
        return vi;
    }
    public Task PlayAsync(byte[] audio, CancellationToken token) => MemoryAudioPlayer.PlayWaveAsync(audio, token);
}

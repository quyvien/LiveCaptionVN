using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LiveCaptionVN;

/// <summary>A saved Vietnamese dub of a local video: a folder beside the video holding each sentence's
/// Vietnamese and voice, so it plays again with no model loaded and no network. A Vietnamese SRT is
/// written beside it too, for any other player.</summary>
public sealed record SavedDubCue(string Id, double Start, double End, string English, string Vietnamese, string File);
// Complete: every sentence was saved. A stopped save keeps a partial manifest to resume from, never played.
// Video: the file it belongs to. Language and Glossary: what the translations were made with.
// Srt and SrtHash: the Vietnamese SRT this dub wrote, so a later save may replace that file and no other.
public sealed record SavedDub(int Version, string Source, string Voice, IReadOnlyList<SavedDubCue> Cues, bool Complete = false,
    string Video = "", string Language = "", string Glossary = "", string Srt = "", string SrtHash = "")
{
    public const int CurrentVersion = 1;
}

public static class DubLibrary
{
    // The whole file name: "lesson.mp4" and "lesson.mkv" in one folder keep separate dubs.
    public static string FolderFor(string video) => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(video))!,
        Path.GetFileName(video) + ".lcvn-dub");
    public static string SrtFor(string video) => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(video))!,
        Path.GetFileNameWithoutExtension(video) + ".vi.srt");
    static string ManifestPath(string folder) => Path.Combine(folder, "manifest.json");

    /// <summary>Identifies the source subtitles: timings and text. A dub only matches the subtitles it was made from.</summary>
    public static string Fingerprint(IReadOnlyList<SubtitleCue> cues)
    {
        var text = new StringBuilder();
        foreach (var cue in cues)
            text.Append(cue.Start.ToString("0.000", CultureInfo.InvariantCulture)).Append('|')
                .Append(cue.End.ToString("0.000", CultureInfo.InvariantCulture)).Append('|').Append(cue.English).Append('\n');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..32];
    }

    /// <summary>The saved dub beside a video, when it is complete and its audio files exist; otherwise null.</summary>
    public static SavedDub? Find(string video)
    {
        string folder = FolderFor(video);
        var dub = Read(folder);
        if (dub is null || !dub.Complete || dub.Cues.Count == 0
            || !string.Equals(dub.Video, Path.GetFileName(video), StringComparison.OrdinalIgnoreCase)) return null;
        return dub.Cues.All(cue => File.Exists(Path.Combine(folder, cue.File))) ? dub : null;
    }

    /// <summary>Removes a video's saved dub: its voices and manifest. The Vietnamese SRT beside the video stays,
    /// and so does anything else someone put in the folder. False when there was nothing to remove.</summary>
    public static bool Delete(string video)
    {
        string folder = FolderFor(video);
        if (!Directory.Exists(folder)) return false;
        foreach (string pattern in new[] { "*.wav", "*.tmp", "manifest.json" })
            foreach (string file in Directory.EnumerateFiles(folder, pattern)) File.Delete(file);
        if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        return true;
    }

    static SavedDub? Read(string folder)
    {
        try
        {
            string path = ManifestPath(folder);
            if (!File.Exists(path) || new FileInfo(path).Length > 32_000_000) return null;
            var dub = JsonSerializer.Deserialize<SavedDub>(File.ReadAllText(path));
            // Only a plain file name inside the folder: a manifest must not point elsewhere on disk.
            if (dub is null || dub.Version != SavedDub.CurrentVersion || dub.Cues is null
                || dub.Cues.Any(cue => cue is null || cue.File != Path.GetFileName(cue.File) || cue.End <= cue.Start)) return null;
            return dub;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException) { return null; }
    }

    /// <summary>The cues of a saved dub, as subtitles to play.</summary>
    public static IReadOnlyList<SubtitleCue> Cues(SavedDub dub) =>
        dub.Cues.Select(cue => new SubtitleCue(cue.Id, cue.Start, cue.End, cue.English)).ToArray();

    /// <summary>Translates and voices every sentence, writing each as it is ready. A run that stopped part way
    /// resumes: sentences already saved for the same subtitles are kept. Returns the finished dub.</summary>
    /// <remarks>language: the source language the subtitles are translated from; with the glossary, a change
    /// means every sentence is made again.</remarks>
    public static async Task<SavedDub> SaveAsync(string video, IReadOnlyList<SubtitleCue> cues, IVideoPreparation backend,
        string voice, string language, IProgress<(int Done, int Total)> progress, CancellationToken token)
    {
        if (cues.Count == 0) throw new UserMessageException("Chưa có phụ đề để lồng tiếng.");
        string folder = FolderFor(video), source = Fingerprint(cues), name = Path.GetFileName(video), glossary = LiveCaptionVN.Glossary.Fingerprint;
        Directory.CreateDirectory(folder);
        var previous = Read(folder);
        SavedDub Manifest(List<SavedDubCue> done, bool complete = false, string srt = "", string srtHash = "") =>
            new(SavedDub.CurrentVersion, source, voice, done, complete, name, language, glossary, srt, srtHash);
        var kept = previous is not null && previous.Source == source && previous.Voice == voice
            && previous.Language == language && previous.Glossary == glossary
            ? previous.Cues.Where(cue => File.Exists(Path.Combine(folder, cue.File))).ToDictionary(cue => cue.Id)
            : [];
        if (previous is not null && kept.Count == 0) // Other subtitles or voice: start over in the same folder.
            foreach (string old in Directory.EnumerateFiles(folder, "*.wav")) TryDelete(old);
        var saved = new List<SavedDubCue>();
        try
        {
            for (int i = 0; i < cues.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var cue = cues[i];
                if (kept.TryGetValue(cue.Id, out var done) && done.Start == cue.Start && done.English == cue.English) saved.Add(done);
                else
                {
                    var prepared = await backend.PrepareAsync(cue, token).ConfigureAwait(false);
                    string file = $"{i + 1:00000}.wav";
                    await WriteAtomicAsync(Path.Combine(folder, file), prepared.Audio, CancellationToken.None).ConfigureAwait(false);
                    saved.Add(new(cue.Id, cue.Start, cue.End, cue.English, prepared.Vietnamese, file));
                }
                progress.Report((i + 1, cues.Count));
                // Now and then, so even a crash loses little; a stop writes it below.
                if ((i + 1) % 20 == 0) await WriteManifestAsync(folder, Manifest(saved), CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (Exception) when (saved.Count > 0)
        {
            // Stopped or failed part way: keep what is done so the next save resumes from here.
            try { await WriteManifestAsync(folder, Manifest(saved), CancellationToken.None).ConfigureAwait(false); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
        // The Vietnamese SRT goes to "name.vi.srt" unless that file is someone else's (hand-made or edited
        // since this dub wrote it): then beside it as "name.ext.vi.srt", never over it.
        byte[] srtBytes = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(ToSrt(saved))];
        string srtPath = SrtFor(video);
        if (File.Exists(srtPath) && !(previous is { SrtHash.Length: > 0 } && previous.Srt == Path.GetFileName(srtPath) && previous.SrtHash == HashFile(srtPath)))
            srtPath = Path.Combine(Path.GetDirectoryName(srtPath)!, name + ".vi.srt");
        await WriteAtomicAsync(srtPath, srtBytes, CancellationToken.None).ConfigureAwait(false);
        var dub = Manifest(saved, complete: true, Path.GetFileName(srtPath), Hash(srtBytes));
        await WriteManifestAsync(folder, dub, CancellationToken.None).ConfigureAwait(false);
        Diagnostics.Mark("dub_saved", detail: new { count = saved.Count });
        return dub;
    }

    static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes))[..32];
    static string HashFile(string path)
    {
        try { return Hash(File.ReadAllBytes(path)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
    }

    public static string ToSrt(IEnumerable<SavedDubCue> cues)
    {
        var text = new StringBuilder();
        int n = 0;
        foreach (var cue in cues)
            text.Append(++n).Append("\r\n").Append(SrtTime(cue.Start)).Append(" --> ").Append(SrtTime(cue.End)).Append("\r\n")
                .Append(cue.Vietnamese.Replace("\r", "").Replace("\n", " ")).Append("\r\n\r\n");
        return text.ToString();
    }
    internal static string SrtTime(double seconds)
    {
        var time = TimeSpan.FromMilliseconds(Math.Round(Math.Max(0, seconds) * 1000));
        return $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00},{time.Milliseconds:000}";
    }

    static Task WriteManifestAsync(string folder, SavedDub dub, CancellationToken token) =>
        WriteAtomicAsync(ManifestPath(folder), JsonSerializer.SerializeToUtf8Bytes(dub, new JsonSerializerOptions { WriteIndented = true }), token);

    static async Task WriteAtomicAsync(string path, byte[] bytes, CancellationToken token)
    {
        string temp = path + ".tmp";
        await File.WriteAllBytesAsync(temp, bytes, token).ConfigureAwait(false);
        File.Move(temp, path, overwrite: true);
    }
    static void TryDelete(string path) { try { File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
}

/// <summary>Plays a saved dub: each sentence's Vietnamese and voice come from disk, no model is loaded.</summary>
public sealed class SavedDubPreparation(string folder, SavedDub dub) : IVideoPreparation
{
    private readonly Dictionary<string, SavedDubCue> cues = dub.Cues.ToDictionary(cue => cue.Id);
    public async Task<PreparedCue> PrepareAsync(SubtitleCue cue, CancellationToken token)
    {
        if (!cues.TryGetValue(cue.Id, out var saved)) throw new UserMessageException("Câu này không có trong bản lồng tiếng đã lưu.");
        byte[] audio = await File.ReadAllBytesAsync(Path.Combine(folder, saved.File), token).ConfigureAwait(false);
        return new(cue, saved.Vietnamese, audio, dub.Voice);
    }
    public Task PlayAsync(byte[] audio, CancellationToken token) => MemoryAudioPlayer.PlayWaveAsync(audio, token);
}

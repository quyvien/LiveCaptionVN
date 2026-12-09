using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LiveCaptionVN;

/// <summary>Translations kept on disk between runs, so a video opened again has its Vietnamese at once.
/// Keyed by engine, source language, the glossary and the exact source text; nothing else is stored.</summary>
public static class TranslationCache
{
    internal static string FilePath { get; set; } = Path.Combine(LocalModels.DataRoot, "translation-cache.jsonl");
    internal const int MaxEntries = 50_000;
    static readonly object gate = new();
    static Dictionary<string, string>? entries;
    static string? loadedPath;
    static int lines;
    static bool tornTail;

    /// <summary>Wraps a translator: a known sentence returns from disk, a new one is translated and kept.</summary>
    public static Func<SubtitleCue, CancellationToken, Task<string>> Wrap(string engine,
        Func<SubtitleCue, CancellationToken, Task<string>> translate) => async (cue, token) =>
    {
        string key = Key(engine, cue);
        if (TryGet(key, out var known)) { Diagnostics.Mark("translation_cache_hit", cue.Id); return known; }
        string vietnamese = await translate(cue, token).ConfigureAwait(false);
        Put(key, vietnamese);
        return vietnamese;
    };

    internal static string Key(string engine, SubtitleCue cue)
    {
        var language = SourceLanguages.Resolve(cue.Language, cue.English).Code;
        string text = string.Join(' ', cue.English.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{engine}\n{language}\n{Glossary.Fingerprint}\n{text}")))[..32];
    }

    public static bool TryGet(string key, out string vietnamese)
    {
        lock (gate) { Load(); return entries!.TryGetValue(key, out vietnamese!); }
    }

    public static void Put(string key, string vietnamese)
    {
        if (string.IsNullOrWhiteSpace(vietnamese)) return;
        lock (gate)
        {
            Load();
            if (entries!.TryGetValue(key, out var old) && old == vietnamese) return;
            entries[key] = vietnamese;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                // After a crash cut the last line short, start on a fresh line so this entry is not lost with it.
                string line = (tornTail ? "\n" : "") + JsonSerializer.Serialize(new Entry(key, vietnamese)) + "\n";
                File.AppendAllText(FilePath, line, new UTF8Encoding(false));
                tornTail = false;
                if (++lines > MaxEntries * 6 / 5) Compact();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // A cache that cannot be written only costs time.
        }
    }

    /// <summary>How many translations are kept.</summary>
    public static int Count { get { lock (gate) { Load(); return entries!.Count; } } }

    public static void Clear()
    {
        lock (gate)
        {
            entries = []; lines = 0; loadedPath = FilePath; tornTail = false;
            try { File.Delete(FilePath); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    sealed record Entry(string K, string V);

    static void Load()
    {
        if (entries is not null && loadedPath == FilePath) return;
        entries = []; lines = 0; loadedPath = FilePath; tornTail = false;
        try
        {
            if (!File.Exists(FilePath)) return;
            using (var file = File.OpenRead(FilePath))
                if (file.Length > 0) { file.Seek(-1, SeekOrigin.End); tornTail = file.ReadByte() != '\n'; }
            foreach (string line in File.ReadLines(FilePath))
            {
                lines++;
                try { if (JsonSerializer.Deserialize<Entry>(line) is { K.Length: > 0, V.Length: > 0 } entry) entries[entry.K] = entry.V; }
                catch (JsonException) { } // A torn last line after a crash.
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    // Keeps the newest entries: the file is append-only, so later lines are more recent.
    static void Compact()
    {
        var keep = File.ReadLines(FilePath).Reverse()
            .Select(line => { try { return JsonSerializer.Deserialize<Entry>(line); } catch (JsonException) { return null; } })
            .Where(entry => entry is { K.Length: > 0 }).DistinctBy(entry => entry!.K).Take(MaxEntries).Reverse().ToList();
        string temp = FilePath + ".tmp";
        File.WriteAllLines(temp, keep.Select(entry => JsonSerializer.Serialize(entry)), new UTF8Encoding(false));
        File.Move(temp, FilePath, overwrite: true);
        entries = keep.ToDictionary(entry => entry!.K, entry => entry!.V);
        lines = keep.Count;
    }
}

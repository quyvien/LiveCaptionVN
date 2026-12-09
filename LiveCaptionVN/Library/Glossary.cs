using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace LiveCaptionVN;

/// <summary>The user's term list: one "english = tiếng Việt" per line. The local translation workers
/// carry each English term through the model and put the chosen Vietnamese in its place.</summary>
public static class Glossary
{
    public const string Example =
        "# Mỗi dòng một thuật ngữ: tiếng Anh = tiếng Việt. Dòng bắt đầu bằng # là ghi chú.\n" +
        "# Muốn giữ nguyên một tên riêng, viết nó ở cả hai bên.\n" +
        "# machine learning = học máy\n" +
        "# Claude Code = Claude Code\n";

    /// <summary>Where the list is kept; checks point it at a temporary file.</summary>
    internal static string FilePath { get; set; } = Path.Combine(LocalModels.DataRoot, "glossary.txt");
    static readonly object gate = new();
    static (string Path, DateTime Stamp, long Length, IReadOnlyList<(string English, string Vietnamese)> Terms, string Fingerprint)? loaded;

    /// <summary>Valid terms of a list, in order; a later line for the same English term wins.</summary>
    public static IReadOnlyList<(string English, string Vietnamese)> Parse(string text, out int invalid)
    {
        var terms = Parse(text, out IReadOnlyList<int> lines);
        invalid = lines.Count;
        return terms;
    }

    /// <summary>As Parse, with the 1-based numbers of the lines that are not a term, to point the user at them.</summary>
    public static IReadOnlyList<(string English, string Vietnamese)> Parse(string text, out IReadOnlyList<int> invalidLines)
    {
        var terms = new List<(string, string)>();
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var invalid = new List<int>();
        invalidLines = invalid;
        int number = 0;
        foreach (string raw in text.Replace("\r", "").Split('\n'))
        {
            number++;
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            int split = line.IndexOf('=');
            string english = split < 0 ? "" : Collapse(line[..split]), vietnamese = split < 0 ? "" : Collapse(line[(split + 1)..]);
            if (english.Length == 0 || vietnamese.Length == 0 || english.Length > 120 || vietnamese.Length > 200) { invalid.Add(number); continue; }
            if (seen.TryGetValue(english, out int index)) terms[index] = (english, vietnamese);
            else { seen[english] = terms.Count; terms.Add((english, vietnamese)); }
            if (terms.Count >= 2000) break;
        }
        return terms;
    }
    static string Collapse(string value) => string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The saved list's terms; re-read when the file changes.</summary>
    public static IReadOnlyList<(string English, string Vietnamese)> Terms => Load().Terms;

    /// <summary>Changes whenever the terms do: part of every cached translation's key.</summary>
    public static string Fingerprint => Load().Fingerprint;

    /// <summary>The terms as the workers' JSON wants them: [["english", "tiếng Việt"], …]; null when empty.</summary>
    internal static string[][]? Request => Terms is { Count: > 0 } terms ? terms.Select(t => new[] { t.English, t.Vietnamese }).ToArray() : null;

    public static string ReadText()
    {
        try { return File.Exists(FilePath) ? File.ReadAllText(FilePath) : Example; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Example; }
    }

    public static void Save(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, text, new UTF8Encoding(false));
        lock (gate) loaded = null;
    }

    static (string Path, DateTime Stamp, long Length, IReadOnlyList<(string English, string Vietnamese)> Terms, string Fingerprint) Load()
    {
        lock (gate)
        {
            string path = FilePath;
            DateTime stamp = DateTime.MinValue; long length = -1;
            try { var info = new FileInfo(path); if (info.Exists) { stamp = info.LastWriteTimeUtc; length = info.Length; } }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            if (loaded is { } cached && cached.Path == path && cached.Stamp == stamp && cached.Length == length) return cached;
            string text = "";
            try { if (length >= 0 && length < 1_000_000) text = File.ReadAllText(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            var terms = Parse(text, out int _);
            string fingerprint = terms.Count == 0 ? "" : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                string.Join("\n", terms.Select(t => t.English.ToLowerInvariant() + "=" + t.Vietnamese)))))[..16];
            loaded = (path, stamp, length, terms, fingerprint);
            return loaded.Value;
        }
    }
}

using System.IO;
using System.Text.RegularExpressions;

namespace LiveCaptionVN;

/// <summary>A spoken or subtitle language the app translates into Vietnamese, with each engine's code for it.</summary>
public sealed record SourceLanguage(string Code, string Name, string Azure, string Google, string Nllb)
{
    public bool IsEnglish => Code == "en";
    /// <summary>For use mid-sentence: "tiếng Nhật".</summary>
    public string Phrase => "tiếng " + Name["Tiếng ".Length..];
    public override string ToString() => Name;
}

/// <summary>One entry of a language picker. Screen readers name a ComboBox item by its ToString(), so it is the label.</summary>
public sealed record LanguageChoice(string Code, string Name)
{
    public override string ToString() => Name;
}

public static class SourceLanguages
{
    public const string Auto = "auto";
    public const string AutoName = "Tự nhận diện";

    // Azure continuous language identification accepts at most 10 candidates: keep this list at 10.
    public static readonly IReadOnlyList<SourceLanguage> All =
    [
        new("en", "Tiếng Anh", "en-US", "en", "eng_Latn"),
        new("ja", "Tiếng Nhật", "ja-JP", "ja", "jpn_Jpan"),
        new("ko", "Tiếng Hàn", "ko-KR", "ko", "kor_Hang"),
        new("zh", "Tiếng Trung", "zh-CN", "zh-CN", "zho_Hans"),
        new("fr", "Tiếng Pháp", "fr-FR", "fr", "fra_Latn"),
        new("de", "Tiếng Đức", "de-DE", "de", "deu_Latn"),
        new("es", "Tiếng Tây Ban Nha", "es-ES", "es", "spa_Latn"),
        new("ru", "Tiếng Nga", "ru-RU", "ru", "rus_Cyrl"),
        new("th", "Tiếng Thái", "th-TH", "th", "tha_Thai"),
        new("pt", "Tiếng Bồ Đào Nha", "pt-BR", "pt", "por_Latn"),
    ];

    public static SourceLanguage English => All[0];

    /// <summary>Language for a tag such as "en-US", "zh-Hans", "ja", "pt_BR" or a Whisper code; null when not in the list.</summary>
    public static SourceLanguage? Find(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        string primary = tag.Trim().Split('-', '_')[0].ToLowerInvariant();
        if (primary is "cmn" or "yue") primary = "zh";
        return All.FirstOrDefault(language => language.Code == primary);
    }

    /// <summary>True for a tag whose primary language is Vietnamese: already in the target language.</summary>
    public static bool IsVietnamese(string? tag) =>
        tag is not null && tag.Trim().Split('-', '_')[0].Equals("vi", StringComparison.OrdinalIgnoreCase);

    /// <summary>Where the choice is saved; checks point it at a temporary file so a saved choice cannot change their results.</summary>
    internal static string SettingPath { get; set; } = Path.Combine(LocalModels.DataRoot, "source-language.txt");
    static string? selected;

    /// <summary>The user's choice: a code from <see cref="All"/> or <see cref="Auto"/>. Kept between runs; English by default.</summary>
    public static string Selected
    {
        get
        {
            if (selected is not null) return selected;
            string? saved = null;
            try { if (File.Exists(SettingPath)) saved = File.ReadAllText(SettingPath).Trim(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return selected = saved == Auto ? Auto : Find(saved)?.Code ?? English.Code;
        }
        set
        {
            string code = value == Auto ? Auto : Find(value)?.Code ?? English.Code;
            if (code == selected) return;
            selected = code;
            try { Directory.CreateDirectory(Path.GetDirectoryName(SettingPath)!); File.WriteAllText(SettingPath, code); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            Changed?.Invoke();
        }
    }

    public static event Action? Changed;

    /// <summary>Label for the current choice, e.g. "tiếng Nhật" or "mọi ngôn ngữ được hỗ trợ".</summary>
    public static string SelectedPhrase => Selected == Auto
        ? "bất kỳ ngôn ngữ nào được hỗ trợ"
        : Find(Selected)!.Phrase;

    /// <summary>Choices for a picker: Tự nhận diện first, then each language.</summary>
    public static IReadOnlyList<LanguageChoice> Choices { get; } =
        [new(Auto, AutoName), .. All.Select(language => new LanguageChoice(language.Code, language.Name))];

    /// <summary>The language to translate text from: the tag the source gave, else the user's choice, else a guess from the text.</summary>
    public static SourceLanguage Resolve(string? tag, string text) =>
        Find(tag) ?? (Selected != Auto ? Find(Selected) : null) ?? Guess(text) ?? English;

    static readonly Regex Kana = new(@"[぀-ヿ]");
    static readonly Regex Hangul = new(@"[가-힯ᄀ-ᇿ]");
    static readonly Regex Han = new(@"[一-鿿]");
    static readonly Regex Thai = new(@"[฀-๿]");
    static readonly Regex Cyrillic = new(@"[Ѐ-ӿ]");
    static readonly Regex VietnameseLetters = new(@"[ăđơưạảấầẩẫậắằẳẵặẹẻẽếềểễệỉịọỏốồổỗộớờởỡợụủứừửữựỳỵỷỹ]", RegexOptions.IgnoreCase);
    static readonly Dictionary<string, HashSet<string>> CommonWords = new()
    {
        ["en"] = Words("the and to of a in is it you that we this for on with be are was i what have not can do so your but they"),
        ["fr"] = Words("le la les de des et un une est je tu il elle nous vous ce que qui pas pour dans sur avec mais du au"),
        ["de"] = Words("der die das und ist ich du er sie wir nicht ein eine zu mit auf den dem für von auch es sich was"),
        ["es"] = Words("el la los las de y que en un una es por con para no lo se su al del pero como más yo"),
        ["pt"] = Words("o a os as de e que em um uma é não para com por se do da no na mas eu você isso"),
    };
    static HashSet<string> Words(string list) => [.. list.Split(' ')];

    /// <summary>Best guess from the text alone: the script for Asian languages and Russian, common words for Latin ones.
    /// Null when the text is too short, is Vietnamese, or matches nothing well.</summary>
    public static SourceLanguage? Guess(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (Kana.IsMatch(text)) return Find("ja");
        if (Hangul.IsMatch(text)) return Find("ko");
        if (Han.IsMatch(text)) return Find("zh");
        if (Thai.IsMatch(text)) return Find("th");
        if (Cyrillic.IsMatch(text)) return Find("ru");
        if (VietnameseLetters.Matches(text).Count >= 2) return null;
        var words = Regex.Matches(text.ToLowerInvariant(), @"[\p{L}']+").Select(match => match.Value.Trim('\'')).ToArray();
        if (words.Length == 0) return null;
        var best = CommonWords.Select(pair => (pair.Key, Hits: words.Count(pair.Value.Contains)))
            .OrderByDescending(score => score.Hits).First();
        return best.Hits > 0 ? Find(best.Key) : null;
    }
}

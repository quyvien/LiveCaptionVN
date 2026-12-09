using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace LiveCaptionVN;

/// <summary>A sentence the user kept to learn from: the original, its Vietnamese, where it came from.</summary>
public sealed record NotebookEntry(string English, string Vietnamese, string Source, DateTime Saved);

/// <summary>The learner's notebook: sentences saved from the history, kept as a tab-separated file that
/// Anki (and any spreadsheet) imports as front/back cards.</summary>
public static class Notebook
{
    internal static string FilePath { get; set; } = Path.Combine(LocalModels.DataRoot, "notebook.tsv");
    public static event Action? Changed;

    public static IReadOnlyList<NotebookEntry> Read()
    {
        var entries = new List<NotebookEntry>();
        try
        {
            if (!File.Exists(FilePath)) return entries;
            foreach (string line in File.ReadLines(FilePath))
            {
                var cells = line.Split('\t');
                if (cells.Length < 2 || cells[0].Length == 0) continue;
                DateTime.TryParse(cells.ElementAtOrDefault(3), System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.RoundtripKind, out var saved);
                entries.Add(new(cells[0], cells[1], cells.ElementAtOrDefault(2) ?? "", saved));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return entries;
    }

    /// <summary>Adds a sentence; false when the same original is already in the notebook.</summary>
    public static bool Add(string english, string vietnamese, string source)
    {
        english = Cell(english); vietnamese = Cell(vietnamese);
        if (english.Length == 0) return false;
        if (Read().Any(entry => string.Equals(entry.English, english, StringComparison.OrdinalIgnoreCase))) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.AppendAllText(FilePath, string.Join('\t', english, vietnamese, Cell(source), DateTime.Now.ToString("o")) + "\n", new UTF8Encoding(false));
        Changed?.Invoke();
        return true;
    }

    public static void Write(IEnumerable<NotebookEntry> entries)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllLines(FilePath, entries.Select(entry => string.Join('\t', Cell(entry.English), Cell(entry.Vietnamese), Cell(entry.Source), entry.Saved.ToString("o"))), new UTF8Encoding(false));
        Changed?.Invoke();
    }

    /// <summary>The entries whose original, Vietnamese or source contains the query; accents and case are
    /// ignored, so "tu dien" finds "từ điển".</summary>
    public static IEnumerable<NotebookEntry> Filter(IEnumerable<NotebookEntry> entries, string query)
    {
        query = (query ?? "").Trim();
        if (query.Length == 0) return entries;
        string wanted = Fold(query);
        return entries.Where(entry => Fold(entry.English).Contains(wanted) || Fold(entry.Vietnamese).Contains(wanted) || Fold(entry.Source).Contains(wanted));
    }

    // Lower case without accents; đ has no accent to drop, so it becomes d by hand.
    static string Fold(string text)
    {
        var plain = new StringBuilder(text.Length);
        foreach (char c in text.Normalize(NormalizationForm.FormD))
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
                plain.Append(c is 'đ' or 'Đ' ? 'd' : char.ToLowerInvariant(c));
        return plain.ToString();
    }

    /// <summary>Front (original) and back (Vietnamese, then the source) for Anki's "Import File".</summary>
    public static string ToAnki(IEnumerable<NotebookEntry> entries)
    {
        var text = new StringBuilder("#separator:tab\n#html:false\n");
        foreach (var entry in entries)
            text.Append(Cell(entry.English)).Append('\t').Append(Cell(entry.Vietnamese))
                .Append(entry.Source.Length > 0 ? " — " + Cell(entry.Source) : "").Append('\n');
        return text.ToString();
    }

    // Tabs and line breaks would split a cell or a row.
    static string Cell(string value) => string.Join(' ', (value ?? "").Split(['\t', '\r', '\n', ' '], StringSplitOptions.RemoveEmptyEntries));
}

/// <summary>What the history lists of both windows offer: save a sentence to the notebook, copy it, and
/// save the whole session as a transcript.</summary>
public static class HistoryActions
{
    public static void Attach(ListBox history, Func<string> source, Action<string> report)
    {
        CaptionLine? Line() => history.SelectedItem as CaptionLine;
        var save = new MenuItem { Header = "Lưu vào sổ tay" };
        save.Click += (_, _) => { if (Line() is { } line) SaveToNotebook(line, source(), report); };
        var copy = new MenuItem { Header = "Chép câu (song ngữ)" };
        copy.Click += (_, _) =>
        {
            if (Line() is not { } line) return;
            try { Clipboard.SetText(line.English + "\n" + line.Vietnamese); report("Đã chép câu."); }
            catch (System.Runtime.InteropServices.COMException) { report("Bộ nhớ tạm đang bận, thử lại."); }
        };
        var menu = new ContextMenu();
        menu.Items.Add(save); menu.Items.Add(copy);
        menu.Opened += (_, _) => save.IsEnabled = copy.IsEnabled = Line() is not null;
        history.ContextMenu = menu;
        // Right-click selects the row under the pointer first, so the menu acts on it.
        history.PreviewMouseRightButtonDown += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject hit && ItemsControl.ContainerFromElement(history, hit) is ListBoxItem item) item.IsSelected = true;
        };
        // Only a double-click on a row: one on the scroll bar must not save whatever row was selected.
        history.MouseDoubleClick += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject hit && ItemsControl.ContainerFromElement(history, hit) is ListBoxItem { Content: CaptionLine line })
                SaveToNotebook(line, source(), report);
        };
        history.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.S && Line() is { } line) { SaveToNotebook(line, source(), report); e.Handled = true; }
        };
        System.Windows.Automation.AutomationProperties.SetHelpText(history, "Nhấn đúp, phím S hoặc chuột phải để lưu câu vào sổ tay.");
    }

    static void SaveToNotebook(CaptionLine line, string source, Action<string> report)
    {
        try
        {
            report(Notebook.Add(line.English, line.Vietnamese, source)
                ? "Đã lưu câu vào sổ tay. Mở Sổ tay ở thanh bên để ôn hoặc xuất sang Anki."
                : "Câu này đã có trong sổ tay.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { report("Không ghi được sổ tay: " + ex.Message); }
    }

    /// <summary>The session as text, oldest first: time, original, Vietnamese.</summary>
    public static string Transcript(IEnumerable<CaptionLine> newestFirst, string title)
    {
        var text = new StringBuilder($"{title}\r\nLưu lúc {DateTime.Now:dd/MM/yyyy HH:mm}\r\n\r\n");
        foreach (var line in newestFirst.Reverse())
            text.Append('[').Append(line.Time).Append("]\r\n").Append(line.English).Append("\r\n").Append(line.Vietnamese).Append("\r\n\r\n");
        return text.ToString();
    }

    public static void SaveTranscript(Window owner, IReadOnlyCollection<CaptionLine> history, string title, Action<string> report)
    {
        if (history.Count == 0) { report("Lịch sử đang trống, chưa có gì để lưu."); return; }
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = $"Bien-ban-{DateTime.Now:yyyy-MM-dd-HHmm}.txt", Filter = "Văn bản|*.txt", AddExtension = true
        };
        if (dialog.ShowDialog(owner) != true) return;
        try { File.WriteAllText(dialog.FileName, Transcript(history, title), new UTF8Encoding(true)); report($"Đã lưu biên bản {history.Count} câu: {Path.GetFileName(dialog.FileName)}"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { report("Không lưu được biên bản: " + ex.Message); }
    }
}

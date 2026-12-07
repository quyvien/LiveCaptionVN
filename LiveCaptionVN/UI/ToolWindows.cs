using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LiveCaptionVN;

// Small windows opened from the rail. One of each at a time.
static class ToolWindows
{
    static GlossaryWindow? glossary;
    static NotebookWindow? notebook;
    public static void ShowGlossary(Window? owner) => Show(ref glossary, () => new GlossaryWindow(), owner);
    public static void ShowNotebook(Window? owner) => Show(ref notebook, () => new NotebookWindow(), owner);
    static void Show<T>(ref T? window, Func<T> create, Window? owner) where T : Window
    {
        if (window is { IsLoaded: true }) { window.Activate(); return; }
        var made = window = create();
        if (owner is { IsVisible: true }) made.Owner = owner;
        made.Show();
    }

    internal static Window Shell(Window window, string title, double width, double height)
    {
#pragma warning disable WPF0001
        window.ThemeMode = ThemeMode.Light;
#pragma warning restore WPF0001
        window.Resources.MergedDictionaries.Add(Theme.Resources);
        window.Title = title + " • LiveCaptionVN"; window.Icon = Theme.AppIcon;
        window.Width = width; window.Height = height; window.MinWidth = 520; window.MinHeight = 380;
        window.Background = Theme.Brush("Paper"); window.Foreground = Theme.Brush("Ink");
        window.FontFamily = Theme.Font("UiFont"); window.FontSize = 14;
        window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        return window;
    }
    internal static TextBlock Heading(string text) => new()
    { Text = text, FontFamily = Theme.Font("CaptionFont"), FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
    internal static Button Button(string text, bool primary = false) => new()
    { Content = text, Style = Theme.Style(primary ? "PrimaryButton" : "ActionButton"), Margin = new Thickness(0, 0, 8, 0) };
}

/// <summary>Edits the term list the local translators apply: "english = tiếng Việt" per line.</summary>
sealed class GlossaryWindow : Window
{
    private readonly TextBox editor = new()
    {
        AcceptsReturn = true, AcceptsTab = false, TextWrapping = TextWrapping.Wrap, FontSize = 15,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        FontFamily = Theme.Font("UiFont"), Padding = new Thickness(8)
    };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    private bool dirty;

    public GlossaryWindow()
    {
        ToolWindows.Shell(this, "Từ điển thuật ngữ", 720, 560);
        var root = new DockPanel { Margin = new Thickness(28, 22, 28, 22) };
        var head = new StackPanel();
        head.Children.Add(ToolWindows.Heading("Từ điển thuật ngữ"));
        head.Children.Add(new TextBlock
        {
            Text = "Mỗi dòng một thuật ngữ: tiếng Anh = tiếng Việt. App dịch câu như thường nhưng luôn dùng đúng chữ bạn chọn cho thuật ngữ đó. " +
                   "Áp dụng cho câu tiếng Anh dịch sau khi lưu; các câu đã dịch trước của video đang mở giữ bản cũ.",
            Style = Theme.Style("Note"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12)
        });
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        var save = ToolWindows.Button("Lưu", primary: true);
        save.Click += (_, _) => Save();
        var close = ToolWindows.Button("Đóng");
        close.Click += (_, _) => Close();
        actions.Children.Add(save); actions.Children.Add(close);
        var bottom = new StackPanel();
        bottom.Children.Add(status); bottom.Children.Add(actions);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);
        System.Windows.Automation.AutomationProperties.SetName(editor, "Danh sách thuật ngữ");
        root.Children.Add(editor);
        Content = root;
        editor.Text = Glossary.ReadText();
        editor.TextChanged += (_, _) => { dirty = true; Describe(); };
        Describe();
        Closing += (_, e) =>
        {
            if (!dirty) return;
            var answer = MessageBox.Show(this, "Lưu thay đổi của từ điển thuật ngữ?", "LiveCaptionVN", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Cancel) e.Cancel = true;
            else if (answer == MessageBoxResult.Yes && !Save()) e.Cancel = true;
        };
    }

    private void Describe()
    {
        var terms = Glossary.Parse(editor.Text, out int invalid);
        status.Text = $"{terms.Count} thuật ngữ" + (invalid > 0 ? $" • {invalid} dòng thiếu dấu = hoặc thiếu một bên, sẽ bị bỏ qua" : "")
            + (dirty ? " • chưa lưu" : "");
        status.Foreground = invalid > 0 ? Theme.Brush("Oxblood") : Theme.Brush("Faint");
    }

    private bool Save()
    {
        try
        {
            Glossary.Save(editor.Text);
            dirty = false; Describe();
            status.Text += " • đã lưu";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            status.Text = "Không lưu được: " + ex.Message; status.Foreground = Theme.Brush("Oxblood");
            return false;
        }
    }
}

/// <summary>The saved sentences: review, remove, export for Anki.</summary>
sealed class NotebookWindow : Window
{
    private readonly ListBox list = new()
    {
        Background = Brushes.Transparent, BorderBrush = Theme.Brush("Rule"), BorderThickness = new Thickness(0, 1, 0, 0),
        HorizontalContentAlignment = HorizontalAlignment.Stretch, SelectionMode = SelectionMode.Extended
    };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Style = null };
    private readonly CheckBox hide = new() { Content = "Che bản dịch (tự kiểm tra)", Margin = new Thickness(0, 0, 0, 10) };

    public NotebookWindow()
    {
        ToolWindows.Shell(this, "Sổ tay", 820, 640);
        var root = new DockPanel { Margin = new Thickness(28, 22, 28, 22) };
        var head = new StackPanel();
        head.Children.Add(ToolWindows.Heading("Sổ tay học tiếng Anh"));
        head.Children.Add(new TextBlock
        {
            Text = "Câu bạn lưu từ lịch sử phụ đề (nhấn đúp, phím S hoặc chuột phải vào một câu). Xuất ra tệp để nhập vào Anki làm thẻ ghi nhớ.",
            Style = Theme.Style("Note"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12)
        });
        hide.Checked += (_, _) => Refresh(); hide.Unchecked += (_, _) => Refresh();
        head.Children.Add(hide);
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        var export = ToolWindows.Button("Xuất cho Anki…", primary: true);
        export.Click += (_, _) => Export();
        var remove = ToolWindows.Button("Xóa câu đã chọn");
        remove.Click += (_, _) => Remove();
        var close = ToolWindows.Button("Đóng");
        close.Click += (_, _) => Close();
        actions.Children.Add(export); actions.Children.Add(remove); actions.Children.Add(close);
        var bottom = new StackPanel();
        status.FontSize = 12.5; status.Foreground = Theme.Brush("Faint");
        bottom.Children.Add(status); bottom.Children.Add(actions);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        System.Windows.Automation.AutomationProperties.SetName(list, "Câu trong sổ tay");
        list.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Delete) Remove(); };
        root.Children.Add(list);
        Content = root;
        Action changed = () => Dispatcher.BeginInvoke(Refresh);
        Notebook.Changed += changed;
        Closed += (_, _) => Notebook.Changed -= changed;
        Refresh();
    }

    private void Refresh()
    {
        var entries = Notebook.Read();
        list.Items.Clear();
        foreach (var entry in entries.Reverse())
        {
            var item = new StackPanel { Margin = new Thickness(0, 8, 0, 8), Tag = entry };
            item.Children.Add(new TextBlock { Text = entry.English, FontFamily = Theme.Font("CaptionFont"), FontWeight = FontWeights.Bold, FontSize = 15, TextWrapping = TextWrapping.Wrap });
            var vietnamese = new TextBlock { Text = hide.IsChecked == true ? "• • •  (bỏ chọn ô che bản dịch để xem)" : entry.Vietnamese, FontFamily = Theme.Font("CaptionFont"), FontSize = 15.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            if (hide.IsChecked == true) vietnamese.Foreground = Theme.Brush("Faint");
            item.Children.Add(vietnamese);
            string when = entry.Saved == default ? "" : entry.Saved.ToString("dd/MM/yyyy");
            item.Children.Add(new TextBlock { Text = string.Join(" • ", new[] { entry.Source, when }.Where(x => x.Length > 0)), FontSize = 12, Foreground = Theme.Brush("Faint"), Margin = new Thickness(0, 2, 0, 0) });
            System.Windows.Automation.AutomationProperties.SetName(item, entry.English);
            list.Items.Add(new ListBoxItem { Content = item, Tag = entry });
        }
        status.Text = entries.Count == 0 ? "Sổ tay đang trống." : $"{entries.Count} câu • tệp: {Notebook.FilePath}";
    }

    private void Remove()
    {
        var chosen = list.SelectedItems.Cast<ListBoxItem>().Select(item => (NotebookEntry)item.Tag).ToHashSet();
        if (chosen.Count == 0) { status.Text = "Chọn câu cần xóa trước."; return; }
        try { Notebook.Write(Notebook.Read().Where(entry => !chosen.Contains(entry))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { status.Text = "Không ghi được sổ tay: " + ex.Message; }
    }

    private void Export()
    {
        var entries = Notebook.Read();
        if (entries.Count == 0) { status.Text = "Sổ tay đang trống, chưa có gì để xuất."; return; }
        var dialog = new Microsoft.Win32.SaveFileDialog { FileName = "LiveCaptionVN-so-tay.txt", Filter = "Tệp Anki (tab)|*.txt", AddExtension = true };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, Notebook.ToAnki(entries), new UTF8Encoding(false));
            status.Text = $"Đã xuất {entries.Count} thẻ. Trong Anki: Tệp → Nhập, chọn tệp này.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { status.Text = "Không xuất được: " + ex.Message; }
    }
}

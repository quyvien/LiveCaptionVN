using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace LiveCaptionVN;

public enum RailMode { Live, YouTube, Video }

// The oxblood bookcloth rail shared by every window: brand, the three modes, overlay.
public sealed class AppRail : Border
{
    private readonly Dictionary<RailMode, RadioButton> items = [];
    private readonly TextBlock[] values = new TextBlock[3];
    private bool syncing;
    private readonly StackPanel updateNotice;
    private readonly TextBlock updateText;
    private Action? restartNow;
    public event Action<RailMode>? Navigate;
    public event Action? OverlayRequested;

    public AppRail()
    {
        Resources.MergedDictionaries.Add(Theme.Resources);
        Width = 248;
        Background = Theme.Brush("Oxblood");
        var root = new DockPanel { LastChildFill = false };
        Child = root;

        var brand = new Border { BorderBrush = Theme.Brush("RailRule"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(22, 22, 22, 20) };
        var brandText = new StackPanel();
        brandText.Children.Add(new TextBlock { Text = "LiveCaptionVN", FontFamily = Theme.Font("CaptionFont"), FontSize = 19, FontWeight = FontWeights.Bold, Foreground = System.Windows.Media.Brushes.White });
        brandText.Children.Add(new TextBlock { Text = "Lồng tiếng Việt ngay trên máy", FontFamily = Theme.Font("UiFont"), FontSize = 12, Margin = new Thickness(0, 4, 0, 0), Foreground = Theme.Brush("RailMuted") });
        var brandRow = new DockPanel();
        var mark = Theme.LogoMark(44);
        mark.Margin = new Thickness(-6, -2, 6, 0); mark.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(mark, Dock.Left);
        brandRow.Children.Add(mark);
        brandRow.Children.Add(brandText);
        brand.Child = brandRow;
        DockPanel.SetDock(brand, Dock.Top);
        root.Children.Add(brand);

        var nav = new StackPanel { Margin = new Thickness(10, 14, 10, 0) };
        AutomationLabel(nav, "Chế độ");
        foreach (var (mode, title, sub) in new[]
        {
            (RailMode.YouTube, "YouTube & web", "YouTube, Netflix, Udemy, Coursera"),
            (RailMode.Live, "Nghe trực tiếp", "Mọi âm thanh trên máy"),
            (RailMode.Video, "Video & SRT", "Tệp video trong máy")
        })
        {
            var item = new RadioButton { Content = title, Tag = sub, GroupName = "rail-" + GetHashCode(), Style = Theme.Style("RailNav") };
            item.Checked += (_, _) => { if (!syncing) Navigate?.Invoke(mode); };
            items[mode] = item;
            nav.Children.Add(item);
        }
        DockPanel.SetDock(nav, Dock.Top);
        root.Children.Add(nav);

        var bottom = new StackPanel { Margin = new Thickness(16, 0, 16, 18) };
        updateText = new TextBlock { FontFamily = Theme.Font("UiFont"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 0, 8), Foreground = Theme.Brush("RailText") };
        var restartButton = new Button { Content = "Khởi động lại để cập nhật", Style = Theme.Style("RailButton"), Padding = new Thickness(12, 6, 12, 6), FontFamily = Theme.Font("UiFont"), FontSize = 12.5 };
        restartButton.Click += (_, _) => restartNow?.Invoke();
        updateNotice = new StackPanel { Margin = new Thickness(0, 0, 0, 12), Visibility = Visibility.Collapsed };
        updateNotice.Children.Add(updateText); updateNotice.Children.Add(restartButton);
        bottom.Children.Add(updateNotice);
        // Shared by every mode: the term list the translators apply and the learner's notebook.
        foreach (var (icon, text, tip, open) in new (string, string, string, Action)[]
        {
            ("", "Từ điển thuật ngữ", "Chọn cách dịch cố định cho tên riêng và thuật ngữ", () => ToolWindows.ShowGlossary(Window.GetWindow(this))),
            ("", "Sổ tay", "Câu đã lưu từ lịch sử phụ đề; xuất sang Anki", () => ToolWindows.ShowNotebook(Window.GetWindow(this)))
        })
        {
            var tool = new Button { Style = Theme.Style("RailButton"), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 0, 8), ToolTip = tip };
            var toolContent = new StackPanel { Orientation = Orientation.Horizontal };
            toolContent.Children.Add(new TextBlock { Text = icon, FontFamily = Theme.Font("IconFont"), FontSize = 14, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            toolContent.Children.Add(new TextBlock { Text = text, FontFamily = Theme.Font("UiFont"), FontSize = 14 });
            tool.Content = toolContent;
            AutomationLabel(tool, text);
            tool.Click += (_, _) => open();
            bottom.Children.Add(tool);
        }
        var overlay =new Button { Style = Theme.Style("RailButton"), Padding = new Thickness(12, 8, 12, 8), ToolTip = "Cửa sổ phụ đề nổi trên video, kéo thả và ghim được" };
        var overlayContent = new StackPanel { Orientation = Orientation.Horizontal };
        overlayContent.Children.Add(new TextBlock { Text = "", FontFamily = Theme.Font("IconFont"), FontSize = 14, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        overlayContent.Children.Add(new TextBlock { Text = "Phụ đề nổi", FontFamily = Theme.Font("UiFont"), FontSize = 14 });
        overlay.Content = overlayContent;
        overlay.Click += (_, _) => OverlayRequested?.Invoke();
        bottom.Children.Add(overlay);
        // What will be heard and seen this session.
        var summary = new Grid { Margin = new Thickness(2, 14, 0, 0) };
        summary.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
        summary.ColumnDefinitions.Add(new ColumnDefinition());
        string[] labels = ["Giọng", "Tốc độ", "Phụ đề nổi"];
        for (int i = 0; i < labels.Length; i++)
        {
            summary.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = new TextBlock { Text = labels[i], FontFamily = Theme.Font("UiFont"), FontSize = 12.5, Margin = new Thickness(0, 0, 0, 5), Foreground = Theme.Brush("RailMuted") };
            Grid.SetRow(label, i);
            summary.Children.Add(label);
            var value = new TextBlock { FontFamily = Theme.Font("UiFont"), FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Theme.Brush("RailText") };
            Grid.SetRow(value, i); Grid.SetColumn(value, 1);
            summary.Children.Add(value);
            values[i] = value;
        }
        bottom.Children.Add(summary);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);
    }

    // Marks the current page without raising Navigate.
    public RailMode Active
    {
        set { syncing = true; try { items[value].IsChecked = true; } finally { syncing = false; } }
    }

    public void ShowUpdateNotice(string text, Action restart) { updateText.Text = text; restartNow = restart; updateNotice.Visibility = Visibility.Visible; }
    public void SetState(RailMode mode, string text) => items[mode].Tag = text;
    public void SetSummary(string voice, string tempo, bool overlay)
    {
        values[0].Text = voice; values[1].Text = tempo; values[2].Text = overlay ? "Đang mở" : "Tắt";
    }

    private static void AutomationLabel(FrameworkElement element, string name) =>
        System.Windows.Automation.AutomationProperties.SetName(element, name);
}

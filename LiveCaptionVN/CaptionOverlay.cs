using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LiveCaptionVN;

// Floating captions over any video: ink ground so contrast never depends on the picture.
public sealed class CaptionOverlay : Window
{
    private const string Empty = "Phụ đề sẽ hiện ở đây khi phiên bắt đầu.";
    private readonly TextBlock english = new() { FontSize = 18, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0xD9, 0xD6, 0xD0)) };
    private readonly TextBlock vietnamese = new() { FontSize = 27, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White, Margin = new Thickness(0, 6, 0, 0) };
    private readonly TextBlock state = new() { FontSize = 13.5, FontStyle = FontStyles.Italic, Margin = new Thickness(0, 6, 0, 0), Foreground = new SolidColorBrush(Color.FromRgb(0x9F, 0xC0, 0xE0)) };
    private readonly Button mute = new() { Content = "Tắt giọng đọc", VerticalAlignment = VerticalAlignment.Center };
    public CaptionOverlay(Action toggleVoice)
    {
#pragma warning disable WPF0001 // Fluent dark theme for native check boxes on the ink ground.
        ThemeMode = ThemeMode.Dark;
#pragma warning restore WPF0001
        Resources.MergedDictionaries.Add(Theme.Resources);
        Title = "Phụ đề nổi • LiveCaptionVN"; Icon = Theme.AppIcon; Width = 760; MinWidth = 380; MinHeight = 150; MaxHeight = 520; Topmost = true;
        SizeToContent = SizeToContent.Height; // The whole sentence shows; the window grows instead of clipping.
        Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1A, 0x19));
        english.FontFamily = vietnamese.FontFamily = state.FontFamily = Theme.Font("CaptionFont");
        english.FontWeight = FontWeights.Bold;

        var root = new DockPanel { Margin = new Thickness(20, 12, 20, 16) };
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(tools, Dock.Top);
        var pin = new CheckBox { Content = "Ghim trên cùng", IsChecked = true, Margin = new Thickness(0, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center };
        pin.Checked += (_, _) => Topmost = true; pin.Unchecked += (_, _) => Topmost = false;
        var bilingual = new CheckBox { Content = "Song ngữ", IsChecked = true, Margin = new Thickness(0, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center };
        bilingual.Checked += (_, _) => english.Visibility = Visibility.Visible;
        bilingual.Unchecked += (_, _) => english.Visibility = Visibility.Collapsed;
        mute.Style = Theme.Style("OverlayButton");
        mute.Click += (_, _) => toggleVoice();
        tools.Children.Add(pin); tools.Children.Add(bilingual); tools.Children.Add(mute);
        root.Children.Add(tools);

        var text = new StackPanel();
        text.Children.Add(english); text.Children.Add(vietnamese); text.Children.Add(state);
        root.Children.Add(new ScrollViewer { Content = text, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = new Border { BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x36, 0x33)), BorderThickness = new Thickness(1), Child = root };
        text.MouseLeftButtonDown += (_, e) => { if (e.OriginalSource is TextBlock) { try { DragMove(); } catch (InvalidOperationException) { } } };
        Update("", "");
    }

    public void Update(string en, string vi, string reading = "")
    {
        bool empty = string.IsNullOrWhiteSpace(en) && string.IsNullOrWhiteSpace(vi);
        english.Text = en;
        vietnamese.Text = empty ? Empty : vi;
        vietnamese.Opacity = empty ? .6 : 1;
        vietnamese.FontSize = empty ? 18 : vi.Length > 110 ? 23 : 27;
        english.FontSize = en.Length > 140 ? 16 : 18;
        state.Text = empty ? "" : reading;
    }

    // The button names the action it will take.
    public bool Reading { set => mute.Content = value ? "Tắt giọng đọc" : "Bật giọng đọc"; }
}

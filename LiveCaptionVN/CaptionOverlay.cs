using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace LiveCaptionVN;

public sealed class CaptionOverlay : Window
{
    private readonly TextBlock english = new() { FontSize = 20, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock vietnamese = new() { FontSize = 25, FontWeight = FontWeights.SemiBold, Foreground = Brushes.LightGreen, TextWrapping = TextWrapping.Wrap };
    public CaptionOverlay(Action mute)
    {
        Title = "Phụ đề nổi • LiveCaptionVN"; Width = 720; Height = 220; MinWidth = 360; MinHeight = 160;
        Background = new SolidColorBrush(Color.FromRgb(24, 29, 37)); Topmost = true;
        var panel = new StackPanel { Margin = new Thickness(14) };
        var tools = new WrapPanel();
        var pin = new CheckBox { Content = "Ghim", IsChecked = true, Foreground = Brushes.White, Margin = new Thickness(5) };
        pin.Checked += (_, _) => Topmost = true; pin.Unchecked += (_, _) => Topmost = false;
        var bilingual = new CheckBox { Content = "Song ngữ", IsChecked = true, Foreground = Brushes.White, Margin = new Thickness(5) };
        bilingual.Checked += (_, _) => english.Visibility = Visibility.Visible;
        bilingual.Unchecked += (_, _) => english.Visibility = Visibility.Collapsed;
        var button = new Button { Content = "Bật/tắt giọng đọc", Margin = new Thickness(8, 0, 0, 6) };
        button.Click += (_, _) => mute(); tools.Children.Add(pin); tools.Children.Add(bilingual); tools.Children.Add(button);
        panel.Children.Add(tools); panel.Children.Add(english); panel.Children.Add(vietnamese);
        var scroll = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Content = scroll;
        panel.MouseLeftButtonDown += (_, e) => { if (e.OriginalSource is TextBlock) { try { DragMove(); } catch (InvalidOperationException) { } } };
    }
    public void Update(string en, string vi) { english.Text = en; vietnamese.Text = vi; }
}

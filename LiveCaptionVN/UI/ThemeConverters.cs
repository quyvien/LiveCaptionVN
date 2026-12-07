using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace LiveCaptionVN;

// Reading states are free text from the pipelines; colour follows their meaning.
public sealed class ReadingBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        string text = value as string ?? "";
        string key = text.StartsWith("Bỏ đọc", StringComparison.Ordinal) || text.StartsWith("Lỗi", StringComparison.Ordinal) ? "Skipped"
            : text.StartsWith("Cắt giọng", StringComparison.Ordinal) || text.Contains("hủy", StringComparison.OrdinalIgnoreCase) ? "Late"
            : text.StartsWith("Đang", StringComparison.Ordinal) ? "Reading"
            : "Faint";
        return Theme.Resources[key] as Brush ?? Brushes.Gray;
    }
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

// History stores HH:mm:ss.fff for diagnostics; entries show seconds only.
public sealed class ShortTimeConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is string { Length: > 8 } text ? text[..8] : value ?? "";
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

internal static class Theme
{
    private static ImageSource? appIcon;
    // The logo (branding/logo.svg) as the title-bar and taskbar icon of code-built windows.
    internal static ImageSource AppIcon => appIcon ??= System.Windows.Media.Imaging.BitmapFrame.Create(
        new Uri("pack://application:,,,/LiveCaptionVN;component/LiveCaptionVN.ico", UriKind.Absolute));
    // The logo's speech bubble and four bars, drawn as vectors for the oxblood rail.
    internal static FrameworkElement LogoMark(double size)
    {
        var canvas = new System.Windows.Controls.Canvas { Width = 128, Height = 128 };
        var paper = new SolidColorBrush(Color.FromRgb(0xF6, 0xF6, 0xF3));
        var oxblood = new SolidColorBrush(Color.FromRgb(0x6B, 0x1E, 0x24));
        canvas.Children.Add(new System.Windows.Shapes.Path { Fill = paper,
            Data = Geometry.Parse("M24 34h80a8 8 0 0 1 8 8v40a8 8 0 0 1-8 8H56l-16 14V90H24a8 8 0 0 1-8-8V42a8 8 0 0 1 8-8z") });
        foreach (var (x, y, h) in new[] { (38.0, 56.0, 16.0), (52, 48, 32), (66, 52, 24), (80, 58, 12) })
        {
            var bar = new System.Windows.Shapes.Rectangle { Width = 8, Height = h, RadiusX = 4, RadiusY = 4, Fill = oxblood };
            System.Windows.Controls.Canvas.SetLeft(bar, x); System.Windows.Controls.Canvas.SetTop(bar, y);
            canvas.Children.Add(bar);
        }
        return new System.Windows.Controls.Viewbox { Width = size, Height = size, Child = canvas };
    }
    private static ResourceDictionary? dictionary;
    internal static ResourceDictionary Resources => dictionary ??= Load();

    private static ResourceDictionary Load()
    {
        var resources = new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/LiveCaptionVN;component/Theme.xaml", UriKind.Absolute)
        };
        // High contrast: the palette yields to the user's Windows colours (styles read brushes dynamically).
        if (SystemParameters.HighContrast)
        {
            var map = new Dictionary<string, Brush>
            {
                ["Oxblood"] = SystemColors.HighlightBrush, ["OxbloodHover"] = SystemColors.HotTrackBrush, ["OxbloodPressed"] = SystemColors.HighlightBrush,
                ["RailRule"] = SystemColors.HighlightTextBrush, ["RailText"] = SystemColors.HighlightTextBrush, ["RailMuted"] = SystemColors.HighlightTextBrush,
                ["Paper"] = SystemColors.WindowBrush, ["Panel"] = SystemColors.WindowBrush, ["Hover"] = SystemColors.ControlBrush,
                ["Ink"] = SystemColors.WindowTextBrush, ["Muted"] = SystemColors.WindowTextBrush, ["Faint"] = SystemColors.WindowTextBrush,
                ["Rule"] = SystemColors.WindowTextBrush, ["RuleSoft"] = SystemColors.GrayTextBrush, ["Track"] = SystemColors.GrayTextBrush,
                ["Reading"] = SystemColors.HotTrackBrush, ["Late"] = SystemColors.WindowTextBrush, ["Skipped"] = SystemColors.WindowTextBrush
            };
            foreach (var (key, brush) in map) resources[key] = brush;
        }
        return resources;
    }
    internal static Brush Brush(string key) => (Brush)Resources[key];
    internal static Style Style(string key) => (Style)Resources[key];
    internal static FontFamily Font(string key) => (FontFamily)Resources[key];
}

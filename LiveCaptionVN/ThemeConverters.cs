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

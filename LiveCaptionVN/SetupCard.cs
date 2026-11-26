using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace LiveCaptionVN;

/// <summary>First-run card: offers to download and install one model pack, shows progress, and recovers from errors.</summary>
internal sealed class SetupCard : Border
{
    readonly SetupPack pack;
    readonly Func<SetupService> service;
    readonly TextBlock noteText = new() { Style = Theme.Style("Note"), Margin = new Thickness(0, 4, 0, 0), MaxWidth = 620, HorizontalAlignment = HorizontalAlignment.Left };
    readonly TextBlock stepText = new() { Style = Theme.Style("Note"), Foreground = Theme.Brush("Ink"), Margin = new Thickness(0, 12, 0, 0), TextWrapping = TextWrapping.Wrap };
    readonly TextBlock errorText = new() { Foreground = Theme.Brush("Skipped"), Margin = new Thickness(0, 12, 0, 0), TextWrapping = TextWrapping.Wrap, MaxWidth = 620, HorizontalAlignment = HorizontalAlignment.Left };
    readonly ProgressBar bar = new() { Minimum = 0, Maximum = 1, Height = 4, Margin = new Thickness(0, 8, 0, 0), MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left, BorderThickness = new Thickness(0), Foreground = Theme.Brush("Reading"), Background = Theme.Brush("Track") };
    readonly Button primary = new() { Style = Theme.Style("PrimaryButton"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 0), MinWidth = 140 };
    readonly Button cancel = new() { Content = "Hủy", Style = Theme.Style("ActionButton"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 0), MinWidth = 96 };
    CancellationTokenSource? running;

    public event Action? Installed;

    internal Button Primary => primary;
    internal Button CancelButton => cancel;
    internal string ErrorMessage => errorText.Visibility == Visibility.Visible ? errorText.Text : "";
    internal string StepMessage => stepText.Text;
    internal bool IsRunning => running is not null;

    public SetupCard(SetupPack pack, Func<SetupService> service)
    {
        this.pack = pack; this.service = service;
        BorderBrush = Theme.Brush("Rule"); BorderThickness = new Thickness(1);
        Background = Theme.Brush("Panel"); Padding = new Thickness(24, 22, 24, 22);
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = pack == SetupPack.YouTube ? "Cần cài gói YouTube" : "Cần cài gói Nghe trực tiếp",
            FontFamily = Theme.Font("CaptionFont"), FontSize = 17, FontWeight = FontWeights.SemiBold,
        });
        noteText.Text = pack == SetupPack.YouTube
            ? "Tải một lần, khoảng 1,3 GB: giọng đọc tiếng Việt và mô hình dịch chạy trên máy."
            : "Tải thêm khoảng 2,7 GB: nhận dạng giọng nói và dịch chạy trên máy, không gửi âm thanh đi đâu.";
        stack.Children.Add(noteText);
        if (pack == SetupPack.Live)
            stack.Children.Add(new TextBlock { Text = "NLLB-200: chỉ dùng phi thương mại (CC-BY-NC-4.0)", Style = Theme.Style("Note"), FontSize = 12, Margin = new Thickness(0, 4, 0, 0) });
        stack.Children.Add(stepText); stack.Children.Add(bar); stack.Children.Add(errorText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(primary);
        cancel.Margin = new Thickness(8, 14, 0, 0);
        buttons.Children.Add(cancel);
        stack.Children.Add(buttons);
        Child = stack;
        primary.Click += async (_, _) => await RunAsync();
        cancel.Click += (_, _) => running?.Cancel();
        System.Windows.Automation.AutomationProperties.SetName(bar, "Tiến độ cài đặt");
        ShowIdle();
    }

    void ShowIdle(string? error = null)
    {
        running = null;
        stepText.Visibility = bar.Visibility = cancel.Visibility = Visibility.Collapsed;
        errorText.Visibility = error is null ? Visibility.Collapsed : Visibility.Visible;
        errorText.Text = error ?? "";
        primary.Content = error is null ? "Tải và cài đặt" : "Thử lại";
        primary.Visibility = Visibility.Visible;
    }

    async Task RunAsync()
    {
        if (running is not null) return;
        var cts = running = new CancellationTokenSource();
        errorText.Visibility = Visibility.Collapsed;
        primary.Visibility = Visibility.Collapsed;
        stepText.Visibility = bar.Visibility = cancel.Visibility = Visibility.Visible;
        stepText.Text = "Đang chuẩn bị…"; bar.Value = 0;
        var progress = new Progress<SetupProgress>(p =>
        {
            if (running != cts) return;
            stepText.Text = string.IsNullOrWhiteSpace(p.Detail) ? p.Step : $"{p.Step} — {p.Detail}";
            bar.Value = p.Fraction;
        });
        try
        {
            await service().InstallAsync(pack, progress, cts.Token);
        }
        catch (OperationCanceledException) { ShowIdle(); return; }
        catch (UserMessageException ex) { ShowIdle(ex.Message); return; }
        catch (Exception ex)
        {
            ShowIdle("Cài đặt thất bại: " + ex.Message); return;
        }
        running = null;
        Installed?.Invoke();
    }
}

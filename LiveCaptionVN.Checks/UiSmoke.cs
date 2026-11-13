using System.Windows;
using System.Windows.Controls;
using LiveCaptionVN;

internal static class UiSmoke
{
    public static void Run()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Dispatcher.InvokeAsync(async () =>
            {
                MainWindow? window = null;
                string? key = Environment.GetEnvironmentVariable("SPEECH_KEY");
                string? region = Environment.GetEnvironmentVariable("SPEECH_REGION");
                try
                {
                    Environment.SetEnvironmentVariable("SPEECH_KEY", null);
                    Environment.SetEnvironmentVariable("SPEECH_REGION", null);
                    window = new MainWindow();
                    window.Show();
                    T Control<T>(string name) where T : class => (T)window.FindName(name);
                    var start = Control<Button>("StartButton");
                    var stop = Control<Button>("StopButton");
                    var mode = Control<ComboBox>("ModeBox");
                    var status = Control<TextBlock>("StatusText");
                    var history = Control<ListBox>("HistoryList");
                    void Assert(bool value, string message)
                    {
                        if (!value) throw new Exception("WPF FAIL: " + message);
                        Console.WriteLine("PASS WPF: " + message);
                    }
                    async Task Until(Func<bool> condition)
                    {
                        var deadline = DateTime.UtcNow.AddSeconds(5);
                        while (!condition())
                        {
                            if (DateTime.UtcNow > deadline) throw new TimeoutException("WPF state transition timeout");
                            await Task.Delay(20);
                        }
                    }
                    Assert(window.Title == "LiveCaptionVN" && mode.SelectedIndex == 1 && start.IsEnabled && !stop.IsEnabled, "Window initializes with mock selected and stopped");
                    start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => status.Text.StartsWith("Đang mô phỏng"));
                    Assert(!start.IsEnabled && stop.IsEnabled && !mode.IsEnabled, "Running mock locks mode and enables Stop");
                    await Until(() => Control<TextBlock>("EnglishText").Text == "Welcome to L");
                    Assert(history.Items.Count == 0, "Partial updates visible without adding history");
                    await Until(() => history.Items.Count == 1);
                    Assert(Control<TextBlock>("VietnameseText").Text == "Chào mừng bạn đến với LiveCaptionVN." && Control<TextBlock>("ResultKind").Text == "ĐÃ CHỐT", "Final bilingual text and bound history visible");
                    stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => start.IsEnabled);
                    string stoppedText = Control<TextBlock>("EnglishText").Text;
                    await Task.Delay(800);
                    Assert(Control<TextBlock>("EnglishText").Text == stoppedText && history.Items.Count == 1 && !stop.IsEnabled, "Stopped UI stays stable");
                    start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => status.Text.StartsWith("Đang mô phỏng"));
                    Assert(history.Items.Count == 0, "New session clears old history");
                    stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => start.IsEnabled);
                    mode.SelectedIndex = 2;
                    Assert(Control<TextBlock>("PrivacyText").Text.Contains("gửi tới Azure"), "Azure transmission notice shown before Start");
                    start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => status.Text.StartsWith("Lỗi:"));
                    Assert(status.Text.Contains("SPEECH_KEY") && start.IsEnabled && !stop.IsEnabled, "Missing Azure config leaves UI recoverable");
                    mode.SelectedIndex = 1;
                    start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => status.Text.StartsWith("Đang mô phỏng"));
                    window.Close();
                    await Until(() => !window.IsVisible);
                    Assert(!window.IsVisible, "Closing active mock releases session without hang");

                    // Inject events from a fake capture/cloud session. No device or network is
                    // touched; these assertions exercise the actual WPF lifecycle coordinator.
                    var fakes = new List<FakeSession>();
                    window = new MainWindow(_ =>
                    {
                        var fake = new FakeSession();
                        fakes.Add(fake);
                        return fake;
                    });
                    window.Show();
                    start = Control<Button>("StartButton"); stop = Control<Button>("StopButton");
                    mode = Control<ComboBox>("ModeBox"); status = Control<TextBlock>("StatusText");
                    history = Control<ListBox>("HistoryList");
                    mode.SelectedIndex = 2;
                    start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Assert(status.Text.StartsWith("Đang kết nối") && !start.IsEnabled, "Azure mode displays connecting before startup completes");
                    start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => status.Text.StartsWith("Đang nghe"));
                    Assert(fakes.Count == 1 && fakes[0].StartCount == 1, "Duplicate Start during transition cannot create a second session");
                    var first = fakes[0];
                    first.SendLevel(0);
                    await Until(() => status.Text.Contains("chờ âm thanh"));
                    Assert(stop.IsEnabled && !status.Text.Contains("Lỗi"), "Silent capture stays running and waits for audio");
                    first.SendLevel(0.2);
                    await Until(() => Control<ProgressBar>("LevelBar").Value == 20);
                    Assert(status.Text.Contains("nhận âm thanh"), "Synthetic capture event updates meter and listening state");
                    await Task.Delay(1100);
                    first.SendLevel(0);
                    await Until(() => status.Text.Contains("chờ âm thanh"));
                    Assert(Control<ProgressBar>("LevelBar").Value == 0, "Silence resets meter and returns to waiting");
                    first.SendCaption(new("live-1", "Partial", "Dịch tạm", false));
                    await Until(() => Control<TextBlock>("VietnameseText").Text == "Dịch tạm");
                    Assert(history.Items.Count == 0, "Temporary translation replaces Vietnamese line without history");
                    first.SendCaption(new("live-1", "Final", "Dịch chốt", true));
                    first.SendCaption(new("live-1", "Final", "Dịch chốt", true));
                    await Until(() => history.Items.Count == 1);
                    Assert(Control<TextBlock>("ResultKind").Text == "ĐÃ CHỐT", "Duplicate injected finals produce one bound history row");
                    first.Break("Mất mạng giả lập.");
                    first.Break("Lỗi lặp từ cùng phiên.");
                    await Until(() => start.IsEnabled);
                    Assert(status.Text.StartsWith("Lỗi:") && first.StopCount == 1 && !stop.IsEnabled, "Cancellation stops once and leaves UI ready to recover");
                    start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => status.Text.StartsWith("Đang nghe"));
                    first.SendCaption(new("late", "OLD SESSION", "OLD SESSION", true));
                    first.SendLevel(0.9); first.Break("Lỗi cũ.");
                    await Task.Delay(150);
                    Assert(history.Items.Count == 0 && Control<ProgressBar>("LevelBar").Value == 0 && stop.IsEnabled, "Late events from released session cannot mutate or stop new session");
                    stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => start.IsEnabled);
                    Assert(fakes[1].StopCount == 1 && status.Text.StartsWith("Đã dừng"), "Manual Stop releases replacement session");
                    start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => start.IsEnabled);
                    Assert(fakes.Count == 3 && fakes[2].StopCount == 1, "Stop requested during connecting completes after startup without leaking session");
                    start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => status.Text.StartsWith("Đang nghe"));
                    window.Close();
                    await Until(() => !window.IsVisible);
                    Assert(fakes[3].StopCount == 1, "Window close releases active fake capture/cloud session");
                }
                catch (Exception ex) { failure = ex; }
                finally
                {
                    Environment.SetEnvironmentVariable("SPEECH_KEY", key);
                    Environment.SetEnvironmentVariable("SPEECH_REGION", region);
                    window?.Close();
                    app.Shutdown();
                }
            });
            app.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(35))) throw new TimeoutException("WPF smoke test timed out");
        if (failure is not null) throw new Exception("WPF smoke test failed", failure);
    }
}

internal sealed class FakeSession : CaptionSession
{
    public int StartCount { get; private set; }
    public int StopCount { get; private set; }
    public override async Task StartAsync() { StartCount++; await Task.Delay(100); }
    public override async Task StopAsync() { StopCount++; await Task.Delay(50); }
    public void SendLevel(double peak) => Meter(peak);
    public void SendCaption(CaptionUpdate update) => Emit(update);
    public void Break(string message) => Fail(message);
}

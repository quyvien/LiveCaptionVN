using System.ComponentModel;
using System.Windows;
using System.Diagnostics;
using System.Windows.Controls;

namespace LiveCaptionVN;

public partial class MainWindow : Window
{
    private readonly CaptionState captions = new();
    private readonly SemaphoreSlim transition = new(1, 1);
    private readonly AudioActivity activity = new();
    private readonly Stopwatch sessionClock = new();
    private readonly Func<int, CaptionSession> createSession;
    private readonly Func<IReadbackAudio> createReadbackAudio;
    private SpeechReadback? readback;
    private Action<string>? onReadingStatus;
    private long readingGeneration;
    private bool uiReady;
    private Action? detachSession;
    private CaptionSession? session;
    private long generation;
    private bool closing;
    private bool allowClose;

    public MainWindow() : this(mode => mode == 1 ? new MockSession() : new SystemAudioSession(mode == 2)) { }

    internal MainWindow(Func<int, CaptionSession> createSession, Func<IReadbackAudio>? createReadbackAudio = null)
    {
        this.createSession = createSession;
        this.createReadbackAudio = createReadbackAudio ?? (() => new AzureReadbackAudio());
        InitializeComponent();
        HistoryList.ItemsSource = captions.History;
        uiReady = true;
        UpdatePrivacy();
    }

    private void Mode_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (IsInitialized) UpdatePrivacy();
    }

    private void UpdatePrivacy()
    {
        PrivacyText.Text = ModeBox.SelectedIndex switch
        {
            2 => "Khi bấm Bắt đầu, âm thanh hệ thống được gửi tới Azure Speech để dịch. Nguồn thu hiển thị bên dưới; app không lưu âm thanh ra đĩa.",
            0 => "Chỉ thu sau khi bấm Bắt đầu. Xử lý tại máy; không gửi lên mạng, không lưu âm thanh ra đĩa.",
            _ => "Câu mẫu để kiểm tra giao diện. Không thu âm. Khi bật đọc, văn bản tiếng Việt được gửi tới Azure TTS và cần khóa Azure."
        };
        if (ReadCheck.IsChecked == true && ModeBox.SelectedIndex != 1)
            PrivacyText.Text += " Khi đọc, process loopback thu các đầu ra hệ thống và loại tiếng của app cùng tiến trình con. Văn bản tiếng Việt gửi tới Azure TTS.";
    }

    private void OnUi(long id, Action action)
    {
        if (Dispatcher.HasShutdownStarted) return;
        Dispatcher.BeginInvoke(new Action(() => { if (id == generation && !closing) action(); }));
    }

    private void RenderCaption()
    {
        EnglishText.Text = captions.English;
        VietnameseText.Text = captions.Vietnamese;
        ResultKind.Text = captions.IsFinal ? "ĐÃ CHỐT" : "TẠM THỜI • ĐANG CẬP NHẬT";
    }

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (!await transition.WaitAsync(0)) return;
        try
        {
            if (session is not null || closing) return;
            StartButton.IsEnabled = false; ModeBox.IsEnabled = false; StopButton.IsEnabled = true;
            int mode = ModeBox.SelectedIndex;
            StatusText.Text = mode == 2 ? "Đang kết nối — Azure Speech…" : "Đang khởi động…";
            DeviceText.Text = "";
            activity.Reset(); sessionClock.Restart();
            captions.Reset(); RenderCaption();
            long id = ++generation;
            CaptionSession created = createSession(mode);
            session = created;
            Action<CaptionUpdate> onCaption = value => OnUi(id, () =>
            {
                bool newFinal = captions.Apply(value);
                RenderCaption();
                if (newFinal) readback?.Enqueue(value, SelectedVoice());
            });
            Action<double> onLevel = value => OnUi(id, () =>
            {
                LevelBar.Value = value * 100; LevelText.Text = $"{value * 100:0}%";
                bool hasSound = activity.Observe(value, sessionClock.Elapsed);
                StatusText.Text = created.IsConnecting ? "Đang kết nối — Azure Speech…"
                    : hasSound ? "Đang nghe — nhận âm thanh hệ thống." : "Đang nghe — chờ âm thanh từ video…";
            });
            Action<string> onInfo = value => OnUi(id, () => DeviceText.Text = value);
            Action<string> onFailure = value => OnUi(id, () => _ = StopSessionAsync(value, id));
            created.Caption += onCaption;
            created.Level += onLevel;
            created.Info += onInfo;
            created.Failed += onFailure;
            detachSession = () =>
            {
                created.Caption -= onCaption;
                created.Level -= onLevel;
                created.Info -= onInfo;
                created.Failed -= onFailure;
            };
            await Task.Run(created.StartAsync);
            if (!closing && ReadCheck.IsChecked == true) await ConfigureReadingAsync();
            if (!closing) StatusText.Text = mode == 1 ? "Đang mô phỏng — phụ đề mẫu, không phải bản dịch từ video."
                : created.IsConnecting ? "Đang kết nối — Azure Speech…" : "Đang nghe — chờ âm thanh từ video…";
        }
        catch (Exception ex)
        {
            string message = ex is UserMessageException ? ex.Message : "Không thể khởi động. Kiểm tra thiết bị đầu ra, cấu hình Azure và kết nối mạng.";
            ++generation;
            try { await ReleaseSessionAsync(); } catch { }
            StatusText.Text = $"Lỗi: {message}"; SetIdle();
        }
        finally { transition.Release(); }
    }

    private async void Stop_Click(object sender, RoutedEventArgs e)
    {
        readback?.Cancel();
        await StopSessionAsync();
    }

    private async Task ReleaseSessionAsync()
    {
        var previous = session; session = null;
        detachSession?.Invoke(); detachSession = null;
        try { await StopReadingAsync(); }
        finally { if (previous is not null) await Task.Run(previous.StopAsync); }
    }

    private void SetIdle()
    {
        LevelBar.Value = 0; LevelText.Text = "0%";
        StartButton.IsEnabled = !closing; ModeBox.IsEnabled = !closing; StopButton.IsEnabled = false;
        DeviceText.Text = "Không thu âm.";
        sessionClock.Stop(); activity.Reset();
    }

    private async Task StopSessionAsync(string? error = null, long? expectedGeneration = null)
    {
        await transition.WaitAsync();
        try
        {
            if (session is null || (expectedGeneration.HasValue && generation != expectedGeneration.Value)) return;
            ++generation;
            StopButton.IsEnabled = false;
            readback?.Cancel();
            StatusText.Text = "Đang dừng và giải phóng tài nguyên…";
            try
            {
                await ReleaseSessionAsync();
                StatusText.Text = error is null ? "Đã dừng — có thể Bắt đầu phiên mới." : $"Lỗi: {error}";
            }
            catch { StatusText.Text = "Lỗi khi đóng phiên. Hãy kiểm tra thiết bị/kết nối trước khi mở lại."; }
            SetIdle();
        }
        finally { transition.Release(); }
    }

    private async void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (allowClose) return;
        e.Cancel = true;
        if (closing) return;
        closing = true; StartButton.IsEnabled = false;
        readback?.Cancel();
        await StopSessionAsync();
        allowClose = true; Close();
    }

    private string SelectedVoice() => (VoiceBox.SelectedItem as ComboBoxItem)?.Tag as string ?? AzureReadbackAudio.HoaiMy;

    private async Task StopReadingAsync()
    {
        ++readingGeneration;
        var previous = readback; readback = null;
        if (previous is not null)
        {
            if (onReadingStatus is not null) previous.Status -= onReadingStatus;
            previous.Cancel();
            await previous.StopAsync();
        }
        onReadingStatus = null;
        ReadingText.Text = "Đọc bản dịch đã dừng; hàng đợi đã xóa.";
    }

    private async Task ConfigureReadingAsync()
    {
        await StopReadingAsync();
        if (ReadCheck.IsChecked != true || session is null || closing) return;
        try
        {
            // Validate Azure before changing capture. Merely checking the box while idle
            // never opens a device or sends text/audio.
            var output = createReadbackAudio();
            ReadingText.Text = "Đang thiết lập đọc bản dịch an toàn…";
            string? unavailable = await Task.Run(session.PrepareReadingAsync);
            if (unavailable is not null) { ReadingText.Text = unavailable; return; }
            if (ReadCheck.IsChecked != true || closing) return;
            long epoch = ++readingGeneration;
            long id = generation;
            readback = new SpeechReadback(output);
            onReadingStatus = text => OnUi(id, () => { if (epoch == readingGeneration) ReadingText.Text = text; });
            readback.Status += onReadingStatus;
            readback.Start();
            ReadingText.Text = "Đọc bản dịch bật — chờ câu mới đã chốt. Không đọc lại lịch sử.";
        }
        catch (Exception ex)
        {
            ReadingText.Text = "Đọc tự động không khả dụng: " + (ex is UserMessageException ? ex.Message : "Không thể thiết lập giọng đọc; phụ đề tiếp tục.");
        }
    }

    private async void ReadSettings_Changed(object sender, RoutedEventArgs e)
    {
        if (!uiReady) return;
        // Cancel immediately; do not wait for an in-progress capture transition.
        readback?.Cancel();
        await transition.WaitAsync();
        try
        {
            UpdatePrivacy();
            if (session is not null) await ConfigureReadingAsync();
            else ReadingText.Text = ReadCheck.IsChecked == true ? "Sẽ đọc câu mới đã chốt sau khi Bắt đầu; cần Azure TTS." : "Đọc bản dịch tắt.";
        }
        finally { transition.Release(); }
    }
}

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
    private Action? detachSession;
    private CaptionSession? session;
    private long generation;
    private bool closing;
    private bool allowClose;

    public MainWindow() : this(mode => mode == 1 ? new MockSession() : new SystemAudioSession(mode == 2)) { }

    internal MainWindow(Func<int, CaptionSession> createSession)
    {
        this.createSession = createSession;
        InitializeComponent();
        HistoryList.ItemsSource = captions.History;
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
            2 => "Khi bấm Bắt đầu, toàn bộ âm thanh từ đầu ra mặc định được gửi tới Azure Speech để dịch. App không lưu âm thanh ra đĩa.",
            0 => "Chỉ thu sau khi bấm Bắt đầu. Xử lý tại máy; không gửi lên mạng, không lưu âm thanh ra đĩa.",
            _ => "Câu mẫu để kiểm tra giao diện. Không thu âm, không cần khóa Azure. Thanh âm lượng giữ ở 0%."
        };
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
            Action<CaptionUpdate> onCaption = value => OnUi(id, () => { captions.Apply(value); RenderCaption(); });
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

    private async void Stop_Click(object sender, RoutedEventArgs e) => await StopSessionAsync();

    private async Task ReleaseSessionAsync()
    {
        var previous = session; session = null;
        detachSession?.Invoke(); detachSession = null;
        if (previous is not null) await Task.Run(previous.StopAsync);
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
        await StopSessionAsync();
        allowClose = true; Close();
    }
}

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
    private readonly bool revealAzureOptions;
    private SpeechReadback? readback;
    private VieNeuReadbackAudio? localSpeech;
    private readonly bool builtInAudio;
    private const string PiperVoice = "piper-vi_VN-vais1000-medium";
    private volatile int localTempoIndex;
    private CaptionOverlay? overlay;
    private VideoWindow? videoWindow;
    private Action<string>? onReadingStatus;
    private long readingGeneration;
    private bool uiReady;
    private Action? detachSession;
    private CaptionSession? session;
    private long generation;
    private bool closing;
    private bool allowClose;
    private bool stopRequested;
    private bool preparingReading;
    private readonly Queue<(CaptionUpdate Caption, string Voice, DateTimeOffset At)> earlySpeech = new();

    public MainWindow() : this(mode => mode switch { 1 => new MockSession(), 3 => new LocalSession(), _ => new SystemAudioSession(mode == 2) }) { }

    internal MainWindow(Func<int, CaptionSession> createSession, Func<IReadbackAudio>? createReadbackAudio = null, bool revealAzureOptions = false)
    {
        this.createSession = createSession;
        builtInAudio = createReadbackAudio is null;
        this.createReadbackAudio = createReadbackAudio ?? CreateReadbackAudio;
        InitializeComponent();
        LocalVoiceBox.SelectedIndex = VieNeuReadbackAudio.IsInstalled(LocalModels.Discover()) ? 0 : 2;
        var arguments = Environment.GetCommandLineArgs();
        this.revealAzureOptions = revealAzureOptions || arguments.Contains("--azure");
        AzureModeItem.Visibility = this.revealAzureOptions ? Visibility.Visible : Visibility.Collapsed;
        AzureModeItem.IsEnabled = this.revealAzureOptions;
        HoaiMyItem.Visibility = NamMinhItem.Visibility = this.revealAzureOptions ? Visibility.Visible : Visibility.Collapsed;
        if (arguments.Contains("--azure")) ModeBox.SelectedIndex = 2;
        if (arguments.Contains("--mock")) { ModeBox.SelectedIndex = 1; ReadCheck.IsChecked = false; }
        HistoryList.ItemsSource = captions.History;
        UpdateModeControls();
        uiReady = true;
        UpdatePrivacy();
    }

    private void Overlay_Click(object sender, RoutedEventArgs e)
    {
        if (overlay is null)
        {
            overlay = new CaptionOverlay(() => ReadCheck.IsChecked = ReadCheck.IsChecked != true);
            overlay.Closed += (_, _) => overlay = null;
            overlay.Show();
        }
        else overlay.Activate();
        RenderCaption();
    }

    private async void Video_Click(object sender, RoutedEventArgs e)
    {
        if (videoWindow is not null) { videoWindow.Activate(); return; }
        stopRequested = true; session?.RequestStop(); CancelReading();
        await StopSessionAsync();
        if (closing || videoWindow is not null) return;
        overlay?.Close();
        videoWindow = new VideoWindow();
        videoWindow.Closed += (_, _) => videoWindow = null;
        videoWindow.Fallback += () => { ModeBox.SelectedIndex = 3; StatusText.Text = "Phát YouTube, rồi bấm Bắt đầu để phiên dịch trực tiếp."; Activate(); };
        videoWindow.Show();
    }

    private void Mode_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (uiReady) { UpdateModeControls(); UpdatePrivacy(); }
    }

    private void UpdateModeControls()
    {
        bool local = ModeBox.SelectedIndex == 3;
        bool azure = ModeBox.SelectedIndex == 2 && revealAzureOptions;
        VoiceBox.Visibility = azure ? Visibility.Visible : Visibility.Collapsed;
        VoiceBox.IsEnabled = azure;
        LocalVoiceBox.Visibility = LocalTempoBox.Visibility = local ? Visibility.Visible : Visibility.Collapsed;
        ReadCheck.IsEnabled = ToggleVoiceButton.IsEnabled = local || azure;
        if (!local && !azure) ReadCheck.IsChecked = false;
        ReadingText.Text = local ? "Giọng đã chọn sẽ đọc trên máy khi bấm Bắt đầu, không cần khóa API."
            : azure ? "Giọng đọc dùng Azure TTS; cần SPEECH_KEY và SPEECH_REGION."
            : ModeBox.SelectedIndex == 1 ? "Mô phỏng chỉ hiển thị phụ đề mẫu, không thu âm hoặc gọi dịch vụ."
            : "Chỉ kiểm tra mức âm thanh hệ thống, không phát giọng đọc.";
    }

    private void UpdatePrivacy()
    {
        PrivacyText.Text = ModeBox.SelectedIndex switch
        {
            3 => "Whisper.net, NLLB-200 và giọng đọc đã chọn đều chạy trên máy. Không cần khóa API và không lưu âm thanh thu ra đĩa.",
            2 => "Khi bấm Bắt đầu, âm thanh hệ thống được gửi tới Azure Speech để dịch. Nguồn thu hiển thị bên dưới; app không lưu âm thanh ra đĩa.",
            0 => "Chỉ thu sau khi bấm Bắt đầu. Xử lý tại máy; không gửi lên mạng, không lưu âm thanh ra đĩa.",
            _ => "Câu mẫu để kiểm tra giao diện. Không thu âm. Khi bật đọc, văn bản tiếng Việt được gửi tới Azure TTS và cần khóa Azure."
        };
        if (ReadCheck.IsChecked == true && ModeBox.SelectedIndex == 3)
            PrivacyText.Text += " Process loopback loại tiếng của app và tiến trình con trên mọi đầu ra.";
        else if (ReadCheck.IsChecked == true && ModeBox.SelectedIndex != 1)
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
        overlay?.Update(captions.English, captions.Vietnamese);
    }

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (!await transition.WaitAsync(0)) return;
        try
        {
            if (session is not null || closing) return;
            if (videoWindow is not null) { StatusText.Text = "Đóng cửa sổ Xem video trước khi phiên dịch trực tiếp."; return; }
            Diagnostics.Mark("live_start");
            stopRequested = false;
            preparingReading = ReadCheck.IsChecked == true;
            earlySpeech.Clear();
            StartButton.IsEnabled = false; ModeBox.IsEnabled = false; StopButton.IsEnabled = true;
            int mode = ModeBox.SelectedIndex;
            StatusText.Text = mode == 2 ? "Đang kết nối — Azure Speech…" : mode == 3 ? "Đang nạp model trên máy…" : "Đang khởi động…";
            DeviceText.Text = "";
            activity.Reset(); sessionClock.Restart();
            captions.Reset(); RenderCaption();
            long id = ++generation;
            CaptionSession created = createSession(mode);
            created.ReadbackRequested = ReadCheck.IsChecked == true;
            session = created;
            if (created is LocalSession local && builtInAudio && created.ReadbackRequested)
            {
                if (SelectedVoice() == PiperVoice) _ = local.GetPiperAudio();
                else _ = WarmLocalSpeechAsync(localSpeech ??= new VieNeuReadbackAudio(LocalModels.Discover()));
            }
            Action<CaptionUpdate> onCaption = value => OnUi(id, () =>
            {
                bool newFinal = captions.Apply(value);
                if (newFinal) { Diagnostics.Mark("caption_ui_assigned", value.Id); captions.MarkReading(value.Id, ReadCheck.IsChecked == true ? "Đang chờ đọc" : "Chỉ phụ đề"); }
                RenderCaption();
                if (newFinal && ReadCheck.IsChecked == true && !stopRequested)
                {
                    if (readback is not null) readback.Enqueue(value, SelectedVoice());
                    else if (preparingReading)
                    {
                        if (earlySpeech.Count >= 3) captions.MarkReading(earlySpeech.Dequeue().Caption.Id, "Bỏ đọc • khởi động chưa xong");
                        earlySpeech.Enqueue((value, SelectedVoice(), DateTimeOffset.UtcNow));
                    }
                }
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
            if (!closing && !stopRequested && ReadCheck.IsChecked == true) await ConfigureReadingAsync();
            if (!closing) StatusText.Text = mode == 1 ? "Đang mô phỏng — phụ đề mẫu, không phải bản dịch từ video."
                : created.IsConnecting ? "Đang kết nối — Azure Speech…" : "Đang nghe — chờ âm thanh từ video…";
        }
        catch (Exception ex)
        {
            string message = ex is UserMessageException ? ex.Message : "Không thể khởi động. Kiểm tra thiết bị đầu ra và cấu hình của chế độ đã chọn.";
            ++generation;
            try { await ReleaseSessionAsync(); } catch { }
            StatusText.Text = stopRequested || closing ? "Đã dừng khởi động phiên." : $"Lỗi: {message}"; SetIdle();
        }
        finally { transition.Release(); }
    }

    private async void Stop_Click(object sender, RoutedEventArgs e)
    {
        stopRequested = true;
        session?.RequestStop();
        CancelReading();
        await StopSessionAsync();
    }

    private async Task ReleaseSessionAsync()
    {
        var previous = session; session = null;
        previous?.RequestStop();
        detachSession?.Invoke(); detachSession = null;
        CancelReading();
        var oldSpeech = localSpeech; localSpeech = null;
        oldSpeech?.Abort();
        try { await StopReadingAsync(); }
        finally
        {
            try { if (oldSpeech is not null) await oldSpeech.DisposeAsync(); }
            finally { if (previous is not null) await Task.Run(previous.StopAsync); }
        }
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
            stopRequested = true;
            CancelReading();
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
        overlay?.Close();
        if (videoWindow is not null) await videoWindow.ShutdownAsync();
        session?.RequestStop();
        CancelReading();
        await StopSessionAsync();
        allowClose = true;
        // Stop may complete synchronously when startup failed. Close only after the
        // current Closing event unwinds, otherwise WPF rejects recursive Close().
        _ = Dispatcher.BeginInvoke(new Action(Close));
    }

    private string SelectedVoice() => ModeBox.SelectedIndex == 3
        ? (LocalVoiceBox.SelectedItem as ComboBoxItem)?.Tag as string ?? PiperVoice
        : (VoiceBox.SelectedItem as ComboBoxItem)?.Tag as string ?? AzureReadbackAudio.HoaiMy;

    private IReadbackAudio CreateReadbackAudio()
    {
        if (session is not LocalSession local) return new AzureReadbackAudio(session?.SpeechSettings);
        if (SelectedVoice() == PiperVoice) return local.GetPiperAudio();
        return localSpeech ??= new VieNeuReadbackAudio(LocalModels.Discover());
    }

    private static async Task WarmLocalSpeechAsync(VieNeuReadbackAudio audio)
    {
        try { await audio.WarmUpAsync(); }
        catch { /* Readback reports the startup error if the selected voice is used. */ }
    }

    private void ToggleVoice_Click(object sender, RoutedEventArgs e) => ReadCheck.IsChecked = ReadCheck.IsChecked != true;
    private void LocalTempo_Changed(object sender, SelectionChangedEventArgs e)
        => localTempoIndex = ((ComboBox)sender).SelectedIndex;

    private double LocalTempo() => localTempoIndex switch { 1 => 1, 2 => 1.15, 3 => 1.25, _ => 0 };

    private void CancelReading()
    {
        preparingReading = false;
        while (earlySpeech.TryDequeue(out var pending)) captions.MarkReading(pending.Caption.Id, "Đã hủy đọc");
        readback?.Cancel();
        foreach (var line in captions.History.Where(x => x.Reading is "Đang chờ đọc" or "Đang tạo giọng" or "Đang đọc")) line.Reading = "Đã hủy đọc";
    }

    private async Task StopReadingAsync(bool keepEarlySpeech = false)
    {
        if (!keepEarlySpeech) { preparingReading = false; earlySpeech.Clear(); }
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
        await StopReadingAsync(keepEarlySpeech: true);
        if (ReadCheck.IsChecked != true || session is null || closing || stopRequested)
        {
            preparingReading = false; earlySpeech.Clear(); return;
        }
        preparingReading = true;
        try
        {
            // Validate Azure before changing capture. Merely checking the box while idle
            // never opens a device or sends text/audio.
            var output = createReadbackAudio();
            ReadingText.Text = "Đang thiết lập đọc bản dịch an toàn…";
            string? unavailable = await Task.Run(session.PrepareReadingAsync);
            if (unavailable is not null) { ReadingText.Text = unavailable; return; }
            if (ReadCheck.IsChecked != true || closing || stopRequested) return;
            long epoch = ++readingGeneration;
            long id = generation;
            readback = new SpeechReadback(output, localTempo: ModeBox.SelectedIndex == 3 ? LocalTempo : null);
            onReadingStatus = text => OnUi(id, () => { if (epoch == readingGeneration) ReadingText.Text = text; });
            readback.Status += onReadingStatus;
            readback.Progress += (captionId, text) => OnUi(id, () => { if (epoch == readingGeneration) captions.MarkReading(captionId, text); });
            readback.Start();
            while (earlySpeech.TryDequeue(out var early)) readback.Enqueue(early.Caption, early.Voice, early.At);
            ReadingText.Text = "Đọc bản dịch bật — chờ câu mới đã chốt. Không đọc lại lịch sử.";
        }
        catch (Exception ex)
        {
            ReadingText.Text = "Đọc tự động không khả dụng: " + (ex is UserMessageException ? ex.Message : "Không thể thiết lập giọng đọc; phụ đề tiếp tục.");
        }
        finally { preparingReading = false; earlySpeech.Clear(); }
    }

    private async void ReadSettings_Changed(object sender, RoutedEventArgs e)
    {
        if (!uiReady) return;
        ToggleVoiceButton.Content = ReadCheck.IsChecked == true ? "Tắt giọng đọc" : "Bật giọng đọc";
        // Cancel immediately; do not wait for an in-progress capture transition.
        CancelReading();
        await transition.WaitAsync();
        try
        {
            UpdatePrivacy();
            if (session is not null) await ConfigureReadingAsync();
            else ReadingText.Text = ReadCheck.IsChecked == true ? (ModeBox.SelectedIndex == 3 ? "Sẽ đọc bằng giọng đã chọn trên máy sau khi Bắt đầu." : "Sẽ đọc câu mới đã chốt sau khi Bắt đầu; cần Azure TTS.") : "Đọc bản dịch tắt.";
        }
        finally { transition.Release(); }
    }
}

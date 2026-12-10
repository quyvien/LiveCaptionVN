using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace LiveCaptionVN;

public sealed class VideoWindow : Window
{
    public event Action? Fallback;
    private readonly MediaElement media = new() { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, Height = 300, Stretch = Stretch.Uniform };
    private readonly TextBlock status = new() { Text = "Mở video và tệp SRT, hoặc kết nối YouTube.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6) };
    private readonly TextBlock sourceStatus = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6) };
    private readonly TextBlock english = new() { FontSize = 20, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock vietnamese = new() { FontSize = 24, Foreground = Brushes.DarkGreen, TextWrapping = TextWrapping.Wrap };
    private readonly Slider seek = new() { Minimum = 0, Maximum = 1, Margin = new Thickness(6) };
    private readonly TextBlock clock = new() { Margin = new Thickness(6) };
    private readonly TextBox pair = new() { IsReadOnly = true, MinWidth = 340, Visibility = Visibility.Collapsed };
    private readonly CheckBox read = new() { Content = "Đọc bản dịch", IsChecked = true, Margin = new Thickness(8) };
    private readonly CaptionState captions = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly CancellationTokenSource lifetime = new();
    private readonly SemaphoreSlim lifecycle = new(1, 1);
    private IReadOnlyList<SubtitleCue> source = [];
    private LocalWorker? worker;
    private VideoDubEngine? engine;
    private BrowserBridge? bridge;
    private CaptionOverlay? overlay;
    private bool playing, dragging, closing, allowClose, browserMode, manualSrt, trackMode;
    private double rate = 1, previousPosition;
    private string browserId = "";
    private string? trackLanguage; // Language of the loaded browser track, when the player named it.
    private static string Primary(string tag) => tag.Split('-', '_')[0];
    private BrowserSnapshot? browser;
    private readonly Stopwatch lastBrowser = new();
    private Guid browserSession;
    private long browserGeneration;
    private long lastLiveCue;
    private long browserRevision;
    private BrowserDub? browserDub;
    private YouTubeLocalBackend? youtubeLocal;
    private (Func<SubtitleCue, CancellationToken, Task<string>> Translate, IReadbackAudio Audio)? browserBackend;
    internal const string AutoVoice = "Tự động";
    // Dialogue: a turn marker ("- ", ">>") hands the line to the other voice.
    internal const string DialogueVoice = "Hai giọng (hội thoại)";
    // Cloned from a few seconds of the video's own speaker, sent by the extension when asked.
    internal const string SpeakerVoice = "Giọng người nói";
    // Per video, UI thread only: the cloned voice, the reason enrolment failed, enrolments running.
    private readonly Dictionary<string, string> speakerByVideo = new(), speakerFailed = new();
    private readonly HashSet<string> speakerEnrolling = new();
    private bool speakerModels;
    // Seams for checks; the defaults use the real YouTube backend.
    internal Func<string, byte[], int, CancellationToken, Task<string>>? EnrollSpeaker;
    internal Action? WarmSpeaker;
    internal Func<string, bool>? SpeakerVoiceAlive;
    internal Func<bool>? SpeakerModelsPresent;
    private volatile string selectedVoice = AutoVoice;
    private IReadOnlyDictionary<string, int> speakers = new Dictionary<string, int>();
    // On-screen captions (no full track): turns are followed as the lines arrive. Read off the UI thread.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> liveSpeakers = new();
    private int liveSpeaker;
    private string? videoPath;
    private SavedDub? savedDub;
    private CancellationTokenSource? saving;
    private Task savingTask = Task.CompletedTask;
    private Button? saveDubButton, transcribeButton, deleteDubButton;
    private string? engineSavedKey; // Which saved dub the engine plays; null for a live backend.
    // The voice actually used (Tự động resolves it from the speaker's pitch). Read off the UI thread.
    private volatile string effectiveVoice = VieNeuReadbackAudio.DefaultVoice;
    private readonly VoiceGenderTracker speakerGender = new();
    private readonly ComboBox youtubeVoice = new()
    {
        ItemsSource = new[] { AutoVoice, DialogueVoice, SpeakerVoice, VieNeuReadbackAudio.DefaultVoice, VieNeuReadbackAudio.FemaleVoice },
        SelectedIndex = 0, Visibility = Visibility.Collapsed, MinWidth = 100,
        Margin = new Thickness(4), ToolTip = "Giọng đọc. Tự động: giọng nữ khi người nói là nữ, giọng nam khi là nam. Hai giọng: mỗi lượt hội thoại (dấu - hoặc >> trong phụ đề) đổi sang giọng còn lại. Giọng người nói: đọc bằng giọng giống người trong video, lấy từ vài giây đầu họ nói."
    };
    private long playRequest;
    private Task? shutdownTask;
    private readonly Dictionary<string, string> readingStates = [];
    private readonly Func<CancellationToken, Task<IVideoPreparation>>? createBackend;
    private readonly Func<(Func<SubtitleCue, CancellationToken, Task<string>>, IReadbackAudio)> createBrowserBackend;
    internal MediaElement Player => media;
    internal double CurrentPosition => media.Position.TotalSeconds;
    internal bool SetupCardVisible => setupHost.Visibility == Visibility.Visible;
    internal bool PairingVisible => pairingPanel.Visibility == Visibility.Visible;
    internal SetupCard? YouTubeSetupCard => youtubeCard;
    internal SetupCard? LiveSetupCard => liveCard;
    internal SetupCard? ShownSetupCard => setupHost.Visibility == Visibility.Visible ? setupHost.Child as SetupCard : null;
    internal bool PrepareEnabled => prepareButton?.IsEnabled == true;
    internal string? SaveDubLabel => saveDubButton?.Visibility == Visibility.Visible ? saveDubButton.Content as string : null;
    internal bool TranscribeOffered => transcribeButton?.Visibility == Visibility.Visible;
    internal bool DeleteDubOffered => deleteDubButton?.Visibility == Visibility.Visible;
    internal bool PlayingSavedDub => engine is not null && engineSavedKey is not null;
    internal int SourceCount => source.Count;
    internal bool PlayEnabled => playButton?.IsEnabled == true;

    public VideoWindow() : this(null) { }
    internal VideoWindow(Func<CancellationToken, Task<IVideoPreparation>>? createBackend,
        Func<(Func<SubtitleCue, CancellationToken, Task<string>>, IReadbackAudio)>? createBrowserBackend = null,
        Func<bool>? youtubePackPresent = null, Func<SetupService>? setupService = null, Func<bool>? livePackPresent = null)
    {
        // An injected backend (checks) does not use the live pack, so only the real backend needs it.
        livePackMissing = !(livePackPresent ?? (() => createBackend is not null || LocalModels.Discover().HasLivePack))();
        this.createBackend = createBackend;
        this.createBrowserBackend = createBrowserBackend ?? (() =>
        {
            var backend = youtubeLocal = new YouTubeLocalBackend(LocalModels.Discover());
            return (backend.TranslateAsync, backend);
        });
        youtubePackMissing = !(youtubePackPresent ?? (() => LocalModels.Discover().HasYouTubePack))();
        this.setupService = setupService ?? (() => new SetupService(LocalModels.Discover()));
        BuildLayout();
        // The file opens after OpenLocalFile has said what it found (SRT, saved dub, none): keep that.
        media.MediaOpened += (_, _) => { if (media.NaturalDuration.HasTimeSpan) seek.Maximum = media.NaturalDuration.TimeSpan.TotalSeconds; if (string.IsNullOrEmpty(status.Text)) status.Text = "Video đã mở. Chuẩn bị bản dịch rồi Bắt đầu."; };
        media.MediaEnded += (_, _) => { playing = false; Tick(); };
        media.MediaFailed += (_, e) => { Pause(); status.Text = "Không mở được video: " + e.ErrorException.Message + " • Thử MP4 H.264/AAC."; };
        seek.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => { dragging = true; Pause(); }));
        seek.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => { dragging = false; SeekTo(seek.Value); }));
        seek.PreviewMouseLeftButtonUp += (_, _) => { if (!dragging && !browserMode) SeekTo(seek.Value); };
        seek.KeyUp += (_, _) => { if (!browserMode) SeekTo(seek.Value); };
        read.Checked += (_, _) => { engine?.SetReading(true); Tick(); };
        read.Unchecked += (_, _) => { engine?.SetReading(false); Tick(); };
        timer.Tick += (_, _) => Tick(); timer.Start();
        Closing += OnClosing;
        ApplyMode();
    }

    // Same shell as the main window: oxblood rail, page bar, the mode's work area,
    // the current entry (English headword, Vietnamese sense) and the history column.
    private readonly AppRail rail = new();
    private readonly TextBlock pageTitle = new();
    private readonly Border pairingPanel = new();
    private readonly Border setupHost = new() { BorderBrush = Theme.Brush("Rule"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(28, 22, 28, 24), Background = Theme.Brush("Paper") };
    private bool youtubePackMissing, livePackMissing;
    private SetupCard? speakerCard;
    private Func<SetupCard>? makeSpeakerCard;
    private SetupCard? youtubeCard, liveCard;
    private Button? prepareButton, playButton;
    private Func<SetupService> setupService = null!;
    private readonly Border playerPanel = new();
    private Border now = new();
    private readonly TextBlock nowLabel = new();
    private string nowId = "";
    private System.Windows.Data.ListCollectionView? historyView;
    private readonly ComboBox languageBox = new()
    {
        Width = 150, Margin = new Thickness(0, 0, 10, 0), DisplayMemberPath = "Name", SelectedValuePath = "Code",
        ItemsSource = SourceLanguages.Choices,
        ToolTip = "Ngôn ngữ của phụ đề gốc. Phụ đề của trình phát đã ghi ngôn ngữ thì app theo đó; Tự nhận diện đoán từ nội dung."
    };
    private readonly ComboBox speeds = new() { Width = 92, ItemsSource = new[] { .5, .75, 1, 1.25, 1.5, 2 }, SelectedItem = 1d, ToolTip = "Tốc độ video", ItemStringFormat = "{0}×" };
    private readonly Button copy = new() { Content = "Chép mã" };
    private readonly Button muteButton = new() { Content = "Tắt giọng đọc" };
    private readonly Button stopSession = new() { Content = "Dừng phiên" };
    private readonly ProgressBar progress = new() { Minimum = 0, Maximum = 1, Visibility = Visibility.Collapsed };
    private readonly TextBlock entryNumber = new();
    private readonly Border wipeTrack = new() { Height = 3, Margin = new Thickness(0, 14, 0, 0) };
    private readonly System.Windows.Shapes.Rectangle wipeFill = new() { HorizontalAlignment = HorizontalAlignment.Left, RenderTransformOrigin = new Point(0, 0.5), RenderTransform = new ScaleTransform(0, 1) };
    private readonly Border emptyPlayer = new();
    private SubtitleCue? entryCue;
    private void BuildLayout()
    {
#pragma warning disable WPF0001 // Fluent theme gives native Windows 11 combo boxes, check boxes and scroll bars.
        ThemeMode = ThemeMode.Light;
#pragma warning restore WPF0001
        Resources.MergedDictionaries.Add(Theme.Resources);
        Title = "LiveCaptionVN • YouTube và video"; Icon = Theme.AppIcon; Width = 1180; Height = 880; MinWidth = 900; MinHeight = 680;
        Background = Theme.Brush("Paper"); Foreground = Theme.Brush("Ink"); FontFamily = Theme.Font("UiFont"); FontSize = 14;
        var shell = new Grid();
        shell.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        shell.ColumnDefinitions.Add(new ColumnDefinition());
        Content = shell;
        rail.Navigate += mode => ShowMode(mode);
        rail.OverlayRequested += ShowOverlay;
        shell.Children.Add(rail);

        var main = new Grid();
        foreach (var height in new[] { GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star) })
            main.RowDefinitions.Add(new RowDefinition { Height = height });
        Grid.SetColumn(main, 1);
        shell.Children.Add(main);

        // Page bar: title, source and status on the left; voice, speed and reading on the right.
        var bar = new Border { Background = Theme.Brush("Panel"), BorderBrush = Theme.Brush("Rule"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(28, 14, 28, 14) };
        var barDock = new DockPanel();
        bar.Child = barDock;
        var barTools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
        DockPanel.SetDock(barTools, Dock.Right);
        youtubeVoice.Width = 150; youtubeVoice.Margin = new Thickness(0, 0, 10, 0);
        System.Windows.Automation.AutomationProperties.SetName(youtubeVoice, "Giọng đọc");
        youtubeVoice.SelectionChanged += (_, _) =>
        {
            selectedVoice = (string?)youtubeVoice.SelectedItem ?? AutoVoice;
            if (selectedVoice == SpeakerVoice) RefreshSpeakerModels();
            UpdateEffectiveVoice();
            if (selectedVoice == SpeakerVoice) status.Text = SpeakerStatus();
            ApplyMode(); // Shows or hides the speaker-voice install card.
        };
        speeds.Margin = new Thickness(0, 0, 14, 0);
        speeds.SelectionChanged += (_, _) => { if (browserMode) { status.Text = "Đổi tốc độ ngay trên trình phát của trang; tiện ích sẽ đồng bộ."; return; } rate = (double)speeds.SelectedItem; media.SpeedRatio = rate; Tick(true); SyncVoice(); };
        read.Margin = new Thickness(0); read.VerticalAlignment = VerticalAlignment.Center;
        read.Visibility = Visibility.Collapsed; // State holder; the page bar shows it as a button.
        muteButton.Style = Theme.Style("ActionButton"); muteButton.Margin = new Thickness(0, 0, 8, 0);
        muteButton.Click += (_, _) => read.IsChecked = read.IsChecked != true;
        read.Checked += (_, _) => SyncVoice(); read.Unchecked += (_, _) => SyncVoice();
        stopSession.Style = Theme.Style("PrimaryButton"); stopSession.MinWidth = 112;
        stopSession.Click += (_, _) => _ = StopAsync();
        languageBox.SelectedValue = SourceLanguages.Selected;
        System.Windows.Automation.AutomationProperties.SetName(languageBox, "Ngôn ngữ phụ đề");
        languageBox.SelectionChanged += (_, _) =>
        {
            if (languageBox.SelectedValue is not string code || code == SourceLanguages.Selected) return;
            SourceLanguages.Selected = code;
            RetranslateUntagged();
        };

        barTools.Children.Add(youtubeVoice); barTools.Children.Add(speeds); barTools.Children.Add(read); barTools.Children.Add(muteButton); barTools.Children.Add(stopSession);
        barDock.Children.Add(barTools);
        var heading = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        pageTitle.FontFamily = Theme.Font("CaptionFont"); pageTitle.FontSize = 20; pageTitle.FontWeight = FontWeights.SemiBold;
        sourceStatus.Style = Theme.Style("Note"); sourceStatus.Foreground = Theme.Brush("Ink"); sourceStatus.Margin = new Thickness(0, 3, 0, 0);
        status.Style = Theme.Style("Note"); status.Margin = new Thickness(0, 2, 0, 0);
        // Docked, not stacked: a long status wraps within the bar instead of running off its edge.
        var progressRow = new DockPanel { Margin = new Thickness(0, 2, 0, 0) };
        progress.Width = 140; progress.Height = 4; progress.Margin = new Thickness(10, 0, 0, 0); progress.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(progress, Dock.Right);
        progress.Foreground = Theme.Brush("Reading"); progress.Background = Theme.Brush("Track"); progress.BorderThickness = new Thickness(0);
        System.Windows.Automation.AutomationProperties.SetName(progress, "Tiến độ dịch trước");
        status.Margin = new Thickness(0);
        progressRow.Children.Add(progress); progressRow.Children.Add(status);
        // The subtitle language sits under the status, not with the bar's controls: at the 900 DIP minimum width
        // the right-docked controls already take most of the bar.
        var languageRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        languageRow.Children.Add(new TextBlock { Text = "Ngôn ngữ phụ đề", Style = Theme.Style("Note"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        languageBox.Margin = new Thickness(0);
        languageRow.Children.Add(languageBox);
        heading.Children.Add(pageTitle); heading.Children.Add(sourceStatus); heading.Children.Add(progressRow); heading.Children.Add(languageRow);
        barDock.Children.Add(heading);
        main.Children.Add(bar);

        // YouTube before pairing: three steps and the code, with the copy action next to it.
        pairingPanel.BorderBrush = Theme.Brush("Rule"); pairingPanel.BorderThickness = new Thickness(0, 0, 0, 1);
        pairingPanel.Padding = new Thickness(28, 22, 28, 24); pairingPanel.Background = Theme.Brush("Paper");
        var pairing = new StackPanel { MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left };
        pairing.Children.Add(new TextBlock { Text = "Ghép nối với Chrome hoặc Edge", FontFamily = Theme.Font("CaptionFont"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) });
        string[] steps =
        [
            "Cài tiện ích LiveCaptionVN, rồi tải lại tab video (YouTube, Netflix, Udemy hoặc Coursera).",
            "Chép mã bên dưới, mở tiện ích trên tab video, dán mã và bấm “Dịch video này”.",
            "Bật phụ đề (CC) trên trình phát: tiếng Anh, Nhật, Hàn, Trung, Pháp, Đức, Tây Ban Nha, Nga, Thái hoặc Bồ Đào Nha. App sẽ dịch trước toàn bộ phụ đề của video."
        ];
        for (int i = 0; i < steps.Length; i++)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var number = new TextBlock { Text = (i + 1).ToString(), Width = 26, FontFamily = Theme.Font("CaptionFont"), FontWeight = FontWeights.Bold, Foreground = Theme.Brush("Oxblood") };
            row.Children.Add(number);
            row.Children.Add(new TextBlock { Text = steps[i], TextWrapping = TextWrapping.Wrap, FontSize = 14 });
            pairing.Children.Add(row);
        }
        var codeRow = new DockPanel { Margin = new Thickness(26, 8, 0, 0) };
        copy.Style = Theme.Style("PrimaryButton"); copy.Margin = new Thickness(10, 0, 0, 0); copy.MinWidth = 104;
        copy.Click += (_, _) => CopyPairingCode();
        DockPanel.SetDock(copy, Dock.Right);
        codeRow.Children.Add(copy);
        pair.MinWidth = 0; pair.FontFamily = new FontFamily("Cascadia Mono, Consolas"); pair.FontSize = 14; pair.Padding = new Thickness(8, 6, 8, 6);
        pair.VerticalContentAlignment = VerticalAlignment.Center;
        System.Windows.Automation.AutomationProperties.SetName(pair, "Mã ghép nối");
        codeRow.Children.Add(pair);
        pairing.Children.Add(codeRow);
        pairingPanel.Child = pairing;
        // The mode's work area: pairing (YouTube), the install card for the mode's pack, the player (Video & SRT).
        var work = new StackPanel();
        Grid.SetRow(work, 1);
        main.Children.Add(work);
        work.Children.Add(pairingPanel);

        // Before a pack exists, its install card shows here: the YouTube card takes the pairing panel's place,
        // the live card sits above the player, whose Prepare/Play wait for it.
        work.Children.Add(setupHost);
        SetupCard MakeCard(SetupPack pack, Action installed)
        {
            var card = new SetupCard(pack, () => setupService()) { HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = 760 };
            card.Installed += () => { installed(); ApplyMode(); };
            return card;
        }
        if (youtubePackMissing) youtubeCard = MakeCard(SetupPack.YouTube, () => youtubePackMissing = false);
        if (livePackMissing) liveCard = MakeCard(SetupPack.Live, () => livePackMissing = false);
        // With the pack in place, "Giọng người nói" may still need its ~71 MB: the same card fetches only that.
        makeSpeakerCard = () => speakerCard ??= MakeCard(SetupPack.YouTube, () => { RefreshSpeakerModels(); UpdateEffectiveVoice(); status.Text = SpeakerStatus(); });

        // Video & SRT: the player, its seek bar and the transport actions.
        playerPanel.BorderBrush = Theme.Brush("Rule"); playerPanel.BorderThickness = new Thickness(0, 0, 0, 1);
        playerPanel.Padding = new Thickness(28, 16, 28, 14);
        var player = new StackPanel();
        media.Height = 300;
        var screen = new Border { Background = Brushes.Black, Child = media };
        player.Children.Add(screen);
        // Before a file opens, the player is an empty state with its one action, not a black block.
        emptyPlayer.BorderBrush = Theme.Brush("Rule"); emptyPlayer.BorderThickness = new Thickness(1);
        emptyPlayer.Background = Theme.Brush("Panel"); emptyPlayer.Padding = new Thickness(24, 22, 24, 22);
        var emptyText = new StackPanel();
        emptyText.Children.Add(new TextBlock { Text = "Chưa mở video", FontFamily = Theme.Font("CaptionFont"), FontSize = 17, FontWeight = FontWeights.SemiBold });
        emptyText.Children.Add(new TextBlock { Text = "Mở một video trong máy; app tự nhận tệp SRT cùng tên, chuẩn bị bản dịch và giọng đọc trước khi phát.", Style = Theme.Style("Note"), Margin = new Thickness(0, 4, 0, 14), MaxWidth = 620, HorizontalAlignment = HorizontalAlignment.Left });
        var openFirst = new Button { Content = "Mở video trong máy", Style = Theme.Style("PrimaryButton"), HorizontalAlignment = HorizontalAlignment.Left };
        openFirst.Click += (_, _) => OpenVideo();
        emptyText.Children.Add(openFirst);
        emptyPlayer.Child = emptyText;
        player.Children.Add(emptyPlayer);
        seek.Margin = new Thickness(0, 10, 0, 6);
        System.Windows.Automation.AutomationProperties.SetName(seek, "Vị trí video");
        player.Children.Add(seek);
        var transport = new WrapPanel();
        Button Action(string text, Action action, bool primary = false)
        {
            var b = new Button { Content = text, Style = Theme.Style(primary ? "PrimaryButton" : "ActionButton"), Margin = new Thickness(0, 0, 8, 0) };
            b.Click += (_, _) => action(); transport.Children.Add(b); return b;
        }
        Action("Mở video trong máy", OpenVideo);
        Action("Mở SRT", OpenSrt);
        prepareButton = Action("Chuẩn bị", () => _ = PrepareSafelyAsync());
        playButton = Action("Bắt đầu / tiếp tục", () => _ = PlayAsync(), primary: true);
        Action("Tạm dừng", Pause);
        Action("Dừng", () => _ = StopAsync());
        saveDubButton = Action("Lưu bản lồng tiếng", () => _ = SaveDubAsync());
        saveDubButton.ToolTip = "Dịch và tạo giọng cho cả video, lưu cạnh tệp video để lần sau xem ngay, không cần mạng hay nạp model. Bấm lần nữa để dừng.";
        transcribeButton = Action("Tạo phụ đề từ âm thanh", () => _ = TranscribeAsync());
        transcribeButton.ToolTip = "Video chưa có SRT: Whisper nghe cả video trên máy và lưu thành tệp SRT cùng tên.";
        deleteDubButton = Action("Xóa bản đã lưu", () => _ = DeleteSavedDubAsync());
        deleteDubButton.ToolTip = "Xóa giọng đọc đã lưu của video này để lấy lại dung lượng. Video và phụ đề không bị xóa.";
        player.Children.Add(transport);
        transportRow = transport;
        playerPanel.Child = player;
        work.Children.Add(playerPanel);

        // The current entry, set like the main window's.
        now = new Border { Background = Theme.Brush("Panel"), BorderBrush = Theme.Brush("Rule"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(28, 20, 28, 20) };
        var nowGrid = new Grid();
        nowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
        nowGrid.ColumnDefinitions.Add(new ColumnDefinition());
        entryNumber.FontFamily = Theme.Font("CaptionFont"); entryNumber.FontWeight = FontWeights.Bold; entryNumber.FontSize = 15;
        entryNumber.Foreground = Theme.Brush("Oxblood"); entryNumber.Margin = new Thickness(0, 4, 0, 0);
        System.Windows.Automation.AutomationProperties.SetName(entryNumber, "Số câu");
        nowGrid.Children.Add(entryNumber);
        nowGrid.RowDefinitions.Add(new RowDefinition()); nowGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        nowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
        var texts = new StackPanel { Margin = new Thickness(0, 0, 24, 0) };
        english.Style = Theme.Style("Headword"); english.FontSize = 20;
        vietnamese.Style = Theme.Style("Sense"); vietnamese.Margin = new Thickness(0, 10, 0, 0);
        vietnamese.ClearValue(TextBlock.ForegroundProperty); english.ClearValue(TextBlock.ForegroundProperty);
        texts.Children.Add(english); texts.Children.Add(vietnamese);
        // Reading wipe: how far the video clock is through this sentence's slot.
        wipeTrack.Background = Theme.Brush("Track");
        wipeFill.Fill = Theme.Brush("Reading"); wipeFill.Height = 3;
        wipeFill.SetBinding(WidthProperty, new System.Windows.Data.Binding(nameof(ActualWidth)) { Source = wipeTrack });
        wipeTrack.Child = wipeFill;
        Grid.SetRow(wipeTrack, 1); Grid.SetColumn(wipeTrack, 1); wipeTrack.Margin = new Thickness(0, 12, 24, 0);
        nowGrid.Children.Add(wipeTrack); // Below the scroll area so long sentences never hide it.
        var scroller = new ScrollViewer { Content = texts, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetColumn(scroller, 1);
        nowGrid.Children.Add(scroller);
        var side = new Border { BorderBrush = Theme.Brush("Rule"), BorderThickness = new Thickness(1, 0, 0, 0), Padding = new Thickness(20, 2, 0, 0) };
        Grid.SetColumn(side, 2); Grid.SetRowSpan(side, 2);
        clock.Style = Theme.Style("Note"); clock.Margin = new Thickness(0, 8, 0, 0);
        nowLabel.Style = Theme.Style("UsageLabel");
        var sideStack = new StackPanel(); sideStack.Children.Add(nowLabel); sideStack.Children.Add(clock);
        side.Child = sideStack;
        nowGrid.Children.Add(side);
        now.Child = nowGrid;
        Grid.SetRow(now, 2);
        main.Children.Add(now);

        var head = new DockPanel { Margin = new Thickness(28, 16, 28, 6) };
        var saveTranscript = new Button { Content = "Lưu biên bản…", Style = Theme.Style("ActionButton"), ToolTip = "Lưu các câu đã đọc (mốc video, câu gốc, bản dịch) thành tệp văn bản" };
        saveTranscript.Click += (_, _) => HistoryActions.SaveTranscript(this, captions.History, "Biên bản • " + sourceStatus.Text, text => status.Text = text);
        DockPanel.SetDock(saveTranscript, Dock.Right);
        head.Children.Add(saveTranscript);
        head.Children.Add(new TextBlock { Text = "LỊCH SỬ", Style = Theme.Style("SectionHead"), VerticalAlignment = VerticalAlignment.Bottom });
        head.Children.Add(new TextBlock { Text = "mới nhất trước · nhấn đúp một câu để lưu vào sổ tay", Style = Theme.Style("Note"), FontSize = 12, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Bottom });
        Grid.SetRow(head, 3);
        main.Children.Add(head);
        var history = new ListBox
        {
            ItemsSource = historyView = new System.Windows.Data.ListCollectionView(captions.History) { Filter = line => ((CaptionLine)line).Id != nowId }, Background = Brushes.Transparent, BorderBrush = Theme.Brush("Rule"), BorderThickness = new Thickness(0, 1, 0, 0),
            Margin = new Thickness(28, 0, 28, 0), ItemTemplate = (DataTemplate)Theme.Resources["EntryTemplate"],
            ItemContainerStyle = Theme.Style("EntryItem"), HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(history, ScrollBarVisibility.Disabled);
        System.Windows.Automation.AutomationProperties.SetName(history, "Lịch sử phụ đề");
        HistoryActions.Attach(history, () => sourceStatus.Text.Split(" • ")[0], text => status.Text = text);
        Grid.SetRow(history, 4);
        main.Children.Add(history);
    }

    private WrapPanel? transportRow;

    private static string VideoTime(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"mm\:ss");
    }

    // Page bar progress in the user's terms: sentences translated ahead, never internal counters.
    private void ShowProgress(VideoDubEngine current)
    {
        if (saving is not null) return; // The save or transcription reports its own progress meanwhile.
        // An emptied browser track (subtitle language switch) keeps the status that explains it.
        if (current.CueCount == 0) { if (!browserMode) status.Text = ""; progress.Visibility = Visibility.Collapsed; return; }
        bool staged = trackMode;
        int done = staged ? current.TranslatedCount : current.ReadyCount;
        status.Text = staged ? $"Đã dịch trước {done}/{current.CueCount} câu" : $"{current.CueCount} câu phụ đề • đã chuẩn bị giọng {done} câu sắp tới";
        progress.Visibility = staged ? Visibility.Visible : Visibility.Collapsed;
        progress.Value = staged ? (double)done / current.CueCount : 0;
    }

    // § number and reading wipe for the sentence on screen.
    private void ShowEntry(SubtitleCue? cue)
    {
        entryCue = cue;
        int index = cue is null ? -1 : IndexOf(cue);
        entryNumber.Text = index < 0 ? "" : $"§ {index + 1}";
        wipeTrack.Visibility = cue is null ? Visibility.Collapsed : Visibility.Visible;
        UpdateWipe(previousPosition);
    }
    private int IndexOf(SubtitleCue cue)
    {
        for (int i = 0; i < source.Count; i++) if (ReferenceEquals(source[i], cue) || source[i].Id == cue.Id) return i;
        return -1;
    }
    private void UpdateWipe(double position)
    {
        if (entryCue is not { } cue || cue.End <= cue.Start) { ((ScaleTransform)wipeFill.RenderTransform).ScaleX = 0; return; }
        ((ScaleTransform)wipeFill.RenderTransform).ScaleX = Math.Clamp((position - cue.Start) / (cue.End - cue.Start), 0, 1);
    }

    private void UpdateEffectiveVoice()
    {
        string? cloned = selectedVoice == SpeakerVoice ? SpeakerName() : null;
        effectiveVoice = cloned ?? (selectedVoice is AutoVoice or DialogueVoice or SpeakerVoice ? speakerGender.Voice : selectedVoice);
        // The extension collects a sample only while this is true (read in every /state reply).
        bool want = speakerModels && SpeakerVoiceState == "collecting" && browserSession != Guid.Empty && browserId.Length > 0;
        if (bridge is not null) bridge.WantVoiceSample = want;
        // Load the cloning models while the extension collects ~8 s of speech (the backend does it once).
        if (want) (WarmSpeaker ?? (() => youtubeLocal?.WarmSpeakerVoice()))();
        SyncVoice();
    }
    internal void SelectVoice(string voice) => youtubeVoice.SelectedItem = voice;
    private void RefreshSpeakerModels() => speakerModels = (SpeakerModelsPresent ?? (() => LocalModels.Discover().HasSpeakerVoice))();
    // The cloned voice of the video on screen, if the worker still has it.
    private string? SpeakerName()
    {
        if (!speakerByVideo.TryGetValue(browserId, out var name)) return null;
        if ((SpeakerVoiceAlive ?? (voice => youtubeLocal?.KnowsVoice(voice) == true))(name)) return name;
        speakerByVideo.Remove(browserId);
        return null;
    }
    internal string SpeakerVoiceState => selectedVoice != SpeakerVoice ? "off"
        : speakerEnrolling.Contains(browserId) ? "enrolling"
        : SpeakerName() is not null ? "ready"
        : speakerFailed.ContainsKey(browserId) ? "failed" : "collecting";
    private string SpeakerStatus() => SpeakerVoiceState switch
    {
        "ready" => "Giọng người nói • đã sẵn sàng",
        "enrolling" => "Giọng người nói • đang tạo giọng từ mẫu…",
        "failed" => $"Giọng người nói • không lấy được giọng ({speakerFailed[browserId]}), đọc bằng {effectiveVoice}",
        _ when !speakerModels => "Giọng người nói cần thêm khoảng 71 MB mô hình. Bấm “Tải và cài đặt” ngay bên dưới.",
        _ => "Giọng người nói • đang lấy mẫu…",
    };
    // A sample may arrive after the viewer moved on: it is enrolled for its own video only.
    internal async Task AcceptVoiceSampleAsync(BrowserVoiceSample sample, byte[] pcm)
    {
        string id = sample.VideoId;
        if (sample.SessionId != browserSession || id != browserId) return;
        if (SpeakerName() is not null || speakerEnrolling.Contains(id) || speakerFailed.ContainsKey(id)) return;
        var enroll = EnrollSpeaker ?? (youtubeLocal is { } local ? local.EnrollSpeakerAsync : null);
        if (enroll is null)
        {
            // Say so and stop asking: the extension sends one sample per request and would wait for ever.
            speakerFailed[id] = "chưa có bộ đọc VieNeu trên máy";
            UpdateEffectiveVoice();
            if (selectedVoice == SpeakerVoice) status.Text = SpeakerStatus();
            return;
        }
        Guid session = browserSession;
        speakerEnrolling.Add(id);
        UpdateEffectiveVoice();
        if (selectedVoice == SpeakerVoice) status.Text = SpeakerStatus();
        try { speakerByVideo[id] = await enroll(id, pcm, sample.SampleRate, CancellationToken.None); }
        catch (Exception ex)
        {
            Diagnostics.Mark("speaker_voice_failed", detail: new { ex.Message });
            if (browserSession == session) speakerFailed[id] = ex is UserMessageException ? ex.Message.TrimEnd('.') : "lỗi mô hình trên máy";
        }
        finally { speakerEnrolling.Remove(id); }
        if (closing) return;
        UpdateEffectiveVoice();
        if (id == browserId && selectedVoice == SpeakerVoice) status.Text = SpeakerStatus();
    }
    // The voice for one sentence: in dialogue mode the second speaker takes the other voice.
    internal string VoiceFor(SubtitleCue cue)
    {
        string first = effectiveVoice;
        if (selectedVoice != DialogueVoice || (speakers.TryGetValue(cue.Id, out var turn) ? turn : liveSpeakers.GetValueOrDefault(cue.Id)) == 0) return first;
        return first == VieNeuReadbackAudio.FemaleVoice ? VieNeuReadbackAudio.DefaultVoice : VieNeuReadbackAudio.FemaleVoice;
    }
    private string VoiceLabel() => selectedVoice == SpeakerVoice
        ? (effectiveVoice.StartsWith(VieNeuReadbackAudio.SpeakerPrefix, StringComparison.Ordinal) ? "Giọng người nói" : $"Giọng người nói • {effectiveVoice} (chờ mẫu)")
        : selectedVoice == AutoVoice ? $"Tự động • {effectiveVoice}"
        : selectedVoice == DialogueVoice ? $"Hai giọng • {effectiveVoice} trước" : selectedVoice;
    private void SyncVoice()
    {
        bool on = read.IsChecked == true;
        muteButton.Content = on ? "Tắt giọng đọc" : "Bật giọng đọc";
        if (overlay is not null) overlay.Reading = on;
        rail.SetSummary(!on ? "Tắt" : browserMode ? VoiceLabel() : "Piper", browserMode ? "Theo khoảng câu" : $"Video {rate:0.##}×", overlay is not null);
    }

    // The current entry's usage label: its reading state, coloured like the history's.
    private void ShowNowState(string id, string fallback)
    {
        bool changed = nowId != id;
        nowId = id;
        if (changed) historyView?.Refresh(); // The sentence on screen joins the history once its turn ends.
        // The whole current sentence always shows: long ones step down a size instead of clipping.
        bool longSense = vietnamese.Text.Length > 110;
        vietnamese.FontSize = longSense ? 24 : 30; vietnamese.LineHeight = longSense ? 32 : 40;
        english.FontSize = english.Text.Length > 140 ? 17 : 20; english.LineHeight = english.FontSize * 1.4;
        string? state = readingStates.GetValueOrDefault(id);
        string? row = captions.History.FirstOrDefault(x => x.Id == id)?.Reading;
        if (state is null && row is not null && row != "Chưa đọc") state = row;
        string text = string.IsNullOrEmpty(english.Text) ? "" : state ?? fallback;
        nowLabel.Text = text;
        overlay?.Update(english.Text, vietnamese.Text, text);
        nowLabel.Foreground = (Brush)new ReadingBrushConverter().Convert(text, typeof(Brush), null, System.Globalization.CultureInfo.CurrentCulture);
    }

    private void CopyPairingCode()
    {
        if (bridge is null) ConnectBrowser();
        if (bridge is null) return; // ConnectBrowser explained why (port in use).
        Clipboard.SetText(bridge.Token);
        status.Text = "Đã chép mã. Dán vào tiện ích LiveCaptionVN trên tab video.";
    }

    // Rail navigation inside this window; "Nghe trực tiếp" hands back to the main window.
    internal void ShowMode(RailMode mode)
    {
        if (mode == RailMode.Live) { _ = UseLiveAsync(); return; }
        if (mode == RailMode.YouTube && !browserMode) ConnectBrowser();
        if (mode == RailMode.Video && browserMode)
        {
            EndBrowser(); browserMode = false; manualSrt = false; browserId = "";
            LoadSource([]);
            pair.Visibility = Visibility.Collapsed;
            sourceStatus.Text = "Chưa mở video";
            status.Text = "Mở video trong máy; app tự nhận SRT cùng tên, hoặc mở tệp SRT.";
        }
        ApplyMode();
    }

    private void ApplyMode()
    {
        bool paired = browserMode && browserSession != Guid.Empty;
        rail.Active = browserMode ? RailMode.YouTube : RailMode.Video;
        rail.SetState(RailMode.YouTube, paired ? "Đã ghép nối với trình duyệt" : browserMode ? "Chờ ghép nối" : "YouTube, Netflix, Udemy, Coursera");
        pageTitle.Text = browserMode ? "YouTube & web" : "Video & SRT";
        pairingPanel.Visibility = browserMode && !paired && !youtubePackMissing ? Visibility.Visible : Visibility.Collapsed;
        // Each page shows its own pack's card; a running install keeps going while the other page is shown.
        var card = browserMode ? (youtubePackMissing ? youtubeCard : selectedVoice == SpeakerVoice && !speakerModels ? makeSpeakerCard?.Invoke() : null)
            : (livePackMissing ? liveCard : null);
        if (setupHost.Child != card) setupHost.Child = card;
        setupHost.Visibility = card is null ? Visibility.Collapsed : Visibility.Visible;
        if (prepareButton is not null) prepareButton.IsEnabled = !livePackMissing || SavedDubMatches; // A saved dub plays without the live pack.
        if (playButton is not null) playButton.IsEnabled = !livePackMissing || SavedDubMatches;
        playerPanel.Visibility = browserMode ? Visibility.Collapsed : Visibility.Visible;
        now.Visibility = (browserMode ? paired : source.Count > 0) ? Visibility.Visible : Visibility.Collapsed;
        youtubeVoice.Visibility = browserMode ? Visibility.Visible : Visibility.Collapsed;
        speeds.Visibility = browserMode ? Visibility.Collapsed : Visibility.Visible;
        copy.IsEnabled = bridge is not null;
        stopSession.Visibility = paired ? Visibility.Visible : Visibility.Collapsed;
        bool hasVideo = media.Source is not null;
        if (media.Parent is FrameworkElement screen) screen.Visibility = hasVideo ? Visibility.Visible : Visibility.Collapsed;
        seek.Visibility = hasVideo ? Visibility.Visible : Visibility.Collapsed;
        if (transportRow is not null) transportRow.Visibility = hasVideo ? Visibility.Visible : Visibility.Collapsed;
        emptyPlayer.Visibility = hasVideo ? Visibility.Collapsed : Visibility.Visible;
        if (engine is null || engine.CueCount == 0) progress.Visibility = Visibility.Collapsed;
        bool busy = saving is not null;
        if (saveDubButton is not null)
        {
            saveDubButton.Visibility = !browserMode && videoPath is not null && (source.Count > 0 || busy) ? Visibility.Visible : Visibility.Collapsed;
            saveDubButton.Content = busy && savingKind == "dub" ? "Dừng lưu" : SavedDubMatches ? "Lưu lại bản lồng tiếng" : "Lưu bản lồng tiếng";
            saveDubButton.IsEnabled = (busy ? savingKind == "dub" : !livePackMissing || createBackend is not null);
        }
        if (transcribeButton is not null)
        {
            transcribeButton.Visibility = !browserMode && videoPath is not null && (source.Count == 0 || busy && savingKind == "asr") ? Visibility.Visible : Visibility.Collapsed;
            transcribeButton.Content = busy && savingKind == "asr" ? "Dừng tạo phụ đề" : "Tạo phụ đề từ âm thanh";
            transcribeButton.IsEnabled = busy ? savingKind == "asr" : !livePackMissing;
        }
        if (deleteDubButton is not null)
            deleteDubButton.Visibility = !browserMode && !busy && savedDub is not null ? Visibility.Visible : Visibility.Collapsed;
        SyncVoice();
    }

    private string savingKind = "";
    private void CancelSaving() { saving?.Cancel(); }

    // Translates and voices the whole video once, beside the video file; playback can go on meanwhile.
    internal Task SaveDubAsync()
    {
        if (saving is not null) { if (savingKind == "dub") CancelSaving(); return savingTask; }
        if (videoPath is null || source.Count == 0) { status.Text = "Mở video có phụ đề trước khi lưu bản lồng tiếng."; return Task.CompletedTask; }
        return savingTask = RunSavingAsync("dub", async token =>
        {
            IVideoPreparation backend;
            await lifecycle.WaitAsync(token);
            try { backend = createBackend is not null ? await createBackend(token) : await GetLocalBackendAsync(); }
            finally { lifecycle.Release(); }
            var cues = source; string video = videoPath;
            status.Text = "Đang lưu bản lồng tiếng: dịch và tạo giọng cho cả video…";
            var eta = new Eta();
            var dub = await DubLibrary.SaveAsync(video, cues, backend, "piper", SourceLanguages.Selected,
                new Progress<(int Done, int Total)>(p =>
                {
                    if (saving is null || savingKind != "dub") return;
                    double fraction = (double)p.Done / p.Total;
                    status.Text = $"Đang lưu bản lồng tiếng {p.Done}/{p.Total} câu{eta.Text(fraction)} • có thể xem tiếp trong lúc chờ";
                    progress.Visibility = Visibility.Visible; progress.Value = fraction;
                }),
                token);
            if (video == videoPath) savedDub = dub;
            status.Text = $"Đã lưu bản lồng tiếng {dub.Cues.Count} câu cạnh video và phụ đề tiếng Việt {dub.Srt}. Lần sau mở video là xem được ngay, không cần mạng.";
        });
    }

    // A video with no subtitles: Whisper listens to the whole soundtrack and writes an SRT beside it.
    internal Task TranscribeAsync()
    {
        if (saving is not null) { if (savingKind == "asr") CancelSaving(); return savingTask; }
        if (videoPath is null) { status.Text = "Mở video trong máy trước."; return Task.CompletedTask; }
        return savingTask = RunSavingAsync("asr", async token =>
        {
            string video = videoPath, srt = VideoTranscriber.SrtPathFor(video);
            string language = SourceLanguages.Selected;
            status.Text = $"Đang nghe cả video bằng Whisper trên máy ({SourceLanguages.SelectedPhrase})… việc này mất vài phút.";
            var eta = new Eta();
            var cues = await VideoTranscriber.TranscribeAsync(video, LocalModels.Discover(), language,
                new Progress<double>(p =>
                {
                    if (saving is null || savingKind != "asr") return;
                    progress.Visibility = Visibility.Visible; progress.Value = p;
                    status.Text = $"Đang tạo phụ đề từ âm thanh {p:P0}{eta.Text(p)}";
                }), token);
            // Written aside and moved into place whole: a stop or a failed write never leaves a half SRT,
            // and an SRT that appeared meanwhile is never replaced.
            string temp = srt + ".tmp";
            try
            {
                await File.WriteAllTextAsync(temp, VideoTranscriber.ToSrt(cues), new System.Text.UTF8Encoding(true), token);
                File.Move(temp, srt, overwrite: false);
            }
            catch (IOException) when (File.Exists(srt)) { throw new UserMessageException("Đã có tệp " + Path.GetFileName(srt) + "; mở nó bằng nút Mở SRT."); }
            finally { try { File.Delete(temp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
            if (video != videoPath) return;
            LoadSrt(srt);
            status.Text = $"Đã tạo {cues.Count} câu phụ đề và lưu {Path.GetFileName(srt)} cạnh video. Bấm Bắt đầu để xem lồng tiếng.";
        });
    }

    // Removes this video's saved voices after asking; the video, its SRT and the Vietnamese SRT stay.
    internal async Task DeleteSavedDubAsync(bool confirm = true)
    {
        if (saving is not null || videoPath is null || savedDub is null) return;
        string video = videoPath;
        if (confirm && MessageBox.Show(this,
                $"Xóa bản lồng tiếng đã lưu của “{Path.GetFileName(video)}” ({savedDub.Cues.Count} câu)?\n\nVideo và các tệp phụ đề vẫn được giữ. Muốn có lại giọng đọc thì phải lưu lại từ đầu.",
                "LiveCaptionVN", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        if (PlayingSavedDub) await StopAsync(); // Its voices are about to go.
        try
        {
            DubLibrary.Delete(video);
            if (video != videoPath) return;
            savedDub = null;
            status.Text = "Đã xóa bản lồng tiếng đã lưu. Video và phụ đề vẫn còn; bấm Chuẩn bị để lồng tiếng trực tiếp.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { status.Text = "Không xóa được bản lồng tiếng: " + ex.Message; }
        ApplyMode();
    }

    /// <summary>Time left for a long job, from how fast this run has gone; nothing until it can tell.</summary>
    internal sealed class Eta(Func<TimeSpan>? clock = null)
    {
        private readonly Func<TimeSpan> clock = clock ?? StartClock();
        private TimeSpan startTime; private double startFraction = -1;
        static Func<TimeSpan> StartClock() { var watch = Stopwatch.StartNew(); return () => watch.Elapsed; }
        public string Text(double fraction)
        {
            // A resumed save starts part way: measure from the first report of this run.
            if (startFraction < 0) { startFraction = fraction; startTime = clock(); return ""; }
            return Remaining(clock() - startTime, startFraction, fraction);
        }
        internal static string Remaining(TimeSpan elapsed, double startFraction, double fraction)
        {
            double done = fraction - startFraction;
            if (elapsed < TimeSpan.FromSeconds(5) || done < 0.02 || fraction >= 1) return "";
            double seconds = elapsed.TotalSeconds * (1 - fraction) / done;
            return seconds < 60 ? " • còn dưới 1 phút"
                : seconds < 90 * 60 ? $" • còn khoảng {Math.Round(seconds / 60, MidpointRounding.AwayFromZero):0} phút"
                : $" • còn khoảng {seconds / 3600:0.#} giờ";
        }
    }

    private async Task RunSavingAsync(string kind, Func<CancellationToken, Task> work)
    {
        var cts = saving = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        savingKind = kind; ApplyMode();
        try { await work(cts.Token); }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            if (!closing) status.Text = kind == "dub" ? "Đã dừng lưu • lần sau bấm lại sẽ làm tiếp từ câu đang dở." : "Đã dừng tạo phụ đề.";
        }
        catch (Exception ex) when (ex is UserMessageException or IOException or UnauthorizedAccessException)
        {
            if (!closing) status.Text = (kind == "dub" ? "Không lưu được bản lồng tiếng: " : "Không tạo được phụ đề: ") + ex.Message;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Diagnostics.Mark(kind == "dub" ? "dub_save_failed" : "transcribe_failed", detail: new { error = ex.GetType().Name });
            if (!closing) status.Text = kind == "dub" ? "Không lưu được bản lồng tiếng. Kiểm tra model/runtime trên máy." : "Không tạo được phụ đề. Kiểm tra mô hình Whisper.";
        }
        finally
        {
            saving = null; savingKind = ""; cts.Dispose();
            if (!closing) { progress.Visibility = Visibility.Collapsed; ApplyMode(); }
        }
    }
    private void Ui(Action action) { if (!closing && !Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(new Action(() => { if (!closing) action(); })); }
    private void ShowOverlay()
    {
        if (overlay is null) { overlay = new CaptionOverlay(() => read.IsChecked = read.IsChecked != true); overlay.Closed += (_, _) => { overlay = null; SyncVoice(); }; overlay.Show(); SyncVoice(); }
        else overlay.Activate();
        overlay.Update(english.Text, vietnamese.Text);
    }
    private void OpenVideo()
    {
        var dialog = new OpenFileDialog { Filter = "Video|*.mp4;*.wmv;*.mov;*.m4v;*.avi|Tất cả|*.*" };
        if (dialog.ShowDialog(this) != true) return;
        OpenLocalFile(dialog.FileName);
    }
    internal void OpenLocalFile(string path)
    {
        EndBrowser(); Pause(); browserMode = false; browserId = ""; manualSrt = false;
        CancelSaving();
        youtubeVoice.Visibility = Visibility.Collapsed;
        videoPath = Path.GetFullPath(path);
        savedDub = DubLibrary.Find(videoPath);
        media.Source = new Uri(videoPath); media.Pause(); media.Position = TimeSpan.Zero; previousPosition = 0;
        sourceStatus.Text = Path.GetFileName(path); ApplyMode();
        LoadSource([]);
        string srt = Path.ChangeExtension(path, ".srt");
        if (File.Exists(srt)) LoadSrt(srt);
        else if (savedDub is not null)
        {
            // The saved dub carries its own sentences: it plays even when the SRT is gone.
            LoadSource(DubLibrary.Cues(savedDub)); manualSrt = true;
            sourceStatus.Text += " • bản lồng tiếng đã lưu";
            status.Text = $"Có bản lồng tiếng đã lưu ({savedDub.Cues.Count} câu) • bấm Bắt đầu để xem ngay, không cần nạp model.";
        }
        else status.Text = "Chưa có SRT. Bấm “Tạo phụ đề từ âm thanh”, mở SRT, hoặc chuyển sang Phiên dịch trực tiếp.";
        ApplyMode();
    }
    // A saved dub only plays for the subtitles it was made from.
    // Made from these subtitles, translated from the language now chosen (a corrected language means a new dub).
    private bool SavedDubMatches => savedDub is not null && source.Count > 0 && savedDub.Source == DubLibrary.Fingerprint(source)
        && savedDub.Language == SourceLanguages.Selected;
    private void OpenSrt()
    {
        var dialog = new OpenFileDialog { Filter = "Phụ đề SRT|*.srt" };
        if (dialog.ShowDialog(this) == true) LoadSrt(dialog.FileName);
    }
    private void LoadSrt(string path)
    {
        try
        {
            if (new FileInfo(path).Length > 8_000_000) throw new FormatException("SRT vượt 8 MB.");
            var parsed = TimedSubtitles.ParseSrt(File.ReadAllText(path));
            ResetBrowserCaptions(); LoadSource(parsed); manualSrt = true;
            status.Text = SavedDubMatches
                ? $"Đã nạp {source.Count} đoạn từ SRT • có bản lồng tiếng đã lưu, bấm Bắt đầu để xem ngay."
                : $"Đã nạp {source.Count} đoạn từ SRT. Bấm Chuẩn bị; có thể chờ các đoạn đầu sẵn sàng trước khi phát.";
            sourceStatus.Text += " • SRT: " + Path.GetFileName(path);
            ApplyMode();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException) { status.Text = "Không đọc được SRT: " + ex.Message; }
    }
    private void LoadSource(IReadOnlyList<SubtitleCue> cues)
    {
        source = cues; trackMode = false; readingStates.Clear(); captions.Reset(); english.Text = ""; vietnamese.Text = "";
        speakers = DialogueTurns.Assign(cues);
        liveSpeakers.Clear(); liveSpeaker = 0;
        // Ids repeat between subtitle files (srt-0…): a saved dub's engine must never read another source's cues.
        if (engine is not null && engineSavedKey is not null)
        {
            var old = engine; engine = null; engineSavedKey = null;
            _ = old.DisposeAsync().AsTask();
        }
        ShowEntry(null); nowLabel.Text = "";
        engine?.Load(source); Tick(true);
        ApplyMode();
    }
    // Cues whose source named no language (SRT files, untagged tracks) were translated from the chosen language:
    // after a change, drop their prepared translations and audio so they are translated again.
    internal void RetranslateUntagged()
    {
        if (source.Count == 0 || source.All(cue => cue.Language is not null)) return;
        bool track = trackMode;
        LoadSource(source.ToList());
        trackMode = track; ApplyMode();
        status.Text = $"Đã đổi ngôn ngữ phụ đề sang {(SourceLanguages.Find(SourceLanguages.Selected)?.Phrase ?? SourceLanguages.AutoName.ToLowerInvariant())} • dịch lại từ vị trí hiện tại.";
    }
    internal async Task PrepareSafelyAsync()
    {
        await lifecycle.WaitAsync();
        try
        {
            bool fromSaved = !browserMode && SavedDubMatches;
            string? savedKey = fromSaved ? DubLibrary.FolderFor(videoPath!) + "|" + savedDub!.Source : null;
            // A saved dub plays only its own sentences: another dub, or a live backend, gets a new engine.
            if (engine is not null && engineSavedKey != savedKey) { var old = engine; engine = null; await old.DisposeAsync(); }
            if (closing || engine is not null) return;
            if (browserMode && !manualSrt && !trackMode) return;
            if (source.Count == 0) { status.Text = "Thiếu phụ đề nguồn. Mở SRT, hoặc chuyển sang phiên dịch trực tiếp."; return; }
            IVideoPreparation backend;
            if (fromSaved)
            {
                backend = new SavedDubPreparation(DubLibrary.FolderFor(videoPath!), savedDub!);
                status.Text = "Phát bản lồng tiếng đã lưu • không cần nạp model.";
            }
            else if (trackMode && browserBackend is { } youtube)
            {
                status.Text = $"Đang dịch trước phụ đề YouTube bằng {Translator} • VieNeu-TTS trên máy…";
                // The real backend keeps its own cache (sentences translated before come back at once) and
                // translates the look-ahead eight sentences per model pass.
                backend = new BrowserTrackPreparation(youtube.Translate, youtube.Audio, () => effectiveVoice, VoiceFor,
                    youtubeLocal is { } local ? local.TranslateManyAsync : null);
            }
            else if (trackMode) { status.Text = "Backend YouTube chưa sẵn sàng. Bấm Dịch video này trong tiện ích."; return; }
            else
            {
                status.Text = "Đang nạp NLLB + Piper trên máy…";
                if (createBackend is not null) backend = await createBackend(lifetime.Token);
                else backend = await GetLocalBackendAsync();
            }
            if (closing) return;
            captions.Reset(); readingStates.Clear();
            engine = new VideoDubEngine(backend);
            engineSavedKey = savedKey;
            if (trackMode) { engine.CurrentVoice = () => effectiveVoice; engine.CueVoice = VoiceFor; }
            var current = engine;
            current.Status += _ => Ui(() => { if (engine == current) ShowProgress(current); });
            current.Caption += value =>
            {
                // Tick is on the UI thread; this assignment precedes scheduled playback.
                if (engine != current || closing) return;
                english.Text = value.English; vietnamese.Text = value.Vietnamese;
                if (value.IsFinal && captions.Apply(value, VideoTime(source.FirstOrDefault(x => x.Id == value.Id)?.Start ?? previousPosition))
                    && readingStates.TryGetValue(value.Id, out var known))
                    captions.MarkReading(value.Id, known);
                ShowNowState(value.Id, value.IsFinal ? "đã dịch trước" : "đang chuẩn bị bản dịch");
                ShowEntry(source.FirstOrDefault(x => x.Id == value.Id));
                overlay?.Update(value.English, value.Vietnamese, nowLabel.Text);
            };
            current.Progress += (id, text) => Ui(() => { if (engine == current) { readingStates[id] = text; captions.MarkReading(id, text); if (id == nowId) ShowNowState(id, text); } });
            current.Prepared += cue => Ui(() =>
            {
                if (engine != current || !source.Contains(cue.Cue)) return;
                // History is a reading record: prepared cues wait for their turn, they get no row yet.
                readingStates.TryAdd(cue.Cue.Id, "Đã chuẩn bị • chờ mốc video");
            });
            current.SetReading(read.IsChecked == true); current.Load(source); Tick(true);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (worker is not null) { await worker.DisposeAsync(); worker = null; }
            status.Text = ex is UserMessageException ? ex.Message : "Không nạp được backend trên máy. Kiểm tra model/runtime.";
        }
        finally { lifecycle.Release(); }
    }
    private async Task<LocalVideoPreparation> GetLocalBackendAsync()
    {
        if (worker is null)
        {
            var models = LocalModels.Discover();
            models.Validate();
            worker = new LocalWorker(models);
            await worker.StartAsync(lifetime.Token);
        }
        return new LocalVideoPreparation(worker);
    }
    internal async Task PlayAsync()
    {
        if (browserMode) { if (manualSrt) await PrepareSafelyAsync(); return; }
        if (media.Source is null) { status.Text = "Mở video trong máy trước."; return; }
        long request = ++playRequest;
        await PrepareSafelyAsync();
        var current = engine;
        if (current is not null)
        {
            try { await current.WaitForOpeningCueAsync(media.Position.TotalSeconds, lifetime.Token); }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { return; }
        }
        if (closing || request != playRequest || current != engine) return;
        media.SpeedRatio = rate; playing = true; media.Play(); Tick();
    }
    internal void Pause() { ++playRequest; playing = false; media.Pause(); Tick(); }
    internal void SeekTo(double seconds)
    {
        if (browserMode) { status.Text = "Tua trực tiếp trên trình phát của trang."; return; }
        ++playRequest;
        media.Position = TimeSpan.FromSeconds(Math.Clamp(seconds, 0, seek.Maximum)); Tick(true);
    }
    private void Tick(bool discontinuity = false)
    {
        if (closing) return;
        double position = media.Position.TotalSeconds, speed = rate;
        bool isPlaying = playing;
        if (browserMode)
        {
            if (browser is null) return;
            bool fresh = lastBrowser.Elapsed.TotalSeconds < .8;
            isPlaying = fresh && !browser.Paused && !browser.Seeking;
            speed = browser.Rate;
            position = browser.Position + (isPlaying ? lastBrowser.Elapsed.TotalSeconds * speed : 0);
            if (!fresh)
            {
                ResetBrowserCaptions();
                browser = null;
                status.Text = "Mất cập nhật từ tab video. Kiểm tra tiện ích/tab.";
            }
            browserDub?.SetPlayback(isPlaying && !manualSrt && !trackMode, read.IsChecked == true);
        }
        if (!dragging && !browserMode) seek.Value = Math.Clamp(position, 0, seek.Maximum);
        clock.Text = $"{position:0.00} giây • {speed:0.##}× • {(browserMode ? $"đồng hồ {BrowserSites.Name(browserId)}" : "đồng hồ video cục bộ")}";
        if (!browserMode || manualSrt || trackMode)
            engine?.Tick(position, isPlaying, speed, discontinuity || position < previousPosition - .25 || Math.Abs(position - previousPosition) > 1);
        UpdateWipe(position);
        previousPosition = position;
    }
    internal string? BrowserToken => bridge?.Token;
    internal IReadOnlyList<CaptionLine> CaptionHistory => captions.History;
    internal string BrowserSourceStatus => sourceStatus.Text;
    internal string StatusText => status.Text;
    internal bool BrowserTrackLoaded => trackMode;
    internal void ConnectBrowser()
    {
        CancelSaving(); // Its controls live on the Video & SRT page.
        EndBrowser(); Pause(); browserMode = true; manualSrt = false; browserId = ""; LoadSource([]);
        youtubeVoice.Visibility = Visibility.Visible;
        if (bridge is null)
        {
            var candidate = new BrowserBridge();
            try { candidate.Start(); bridge = candidate; }
            catch (System.Net.Sockets.SocketException) { _ = candidate.DisposeAsync(); status.Text = "Cổng 18765 đang bận. Đóng phiên kết nối cũ rồi thử lại."; ApplyMode(); return; }
            bridge.Snapshot += snapshot => Ui(() => AcceptBrowser(snapshot));
            bridge.VoiceSample += (sample, pcm) => Ui(() => _ = AcceptVoiceSampleAsync(sample, pcm));
        }
        pair.Text = bridge.Token; pair.Visibility = Visibility.Visible;
        sourceStatus.Text = "Chưa ghép nối với trình duyệt";
        status.Text = "";
        ApplyMode();
    }
    private void AcceptBrowser(BrowserSnapshot snapshot)
    {
        if (!browserMode) return;
        if (snapshot.Started)
        {
            if (browserSession == snapshot.SessionId) return;
            EndBrowser(); browserSession = snapshot.SessionId; browserId = ""; browserGeneration = 0; manualSrt = false;
            if (bridge is not null) bridge.CurrentSession = browserSession;
            LoadSource([]);
            status.Text = "";
            if (browserDub is null) PrepareBrowser();
            else status.Text = TranslatorStatus;
            if (youtubeLocal is { } backend) _ = WarmBrowserAsync(backend);
            ApplyMode();
            return;
        }
        if (browserSession == Guid.Empty || snapshot.SessionId != browserSession) return;
        if (snapshot.Stopped)
        {
            EndBrowser();
            engine?.Tick(previousPosition, false, rate);
            status.Text = "Đã ngắt phiên trình duyệt.";
            return;
        }
        bool reconnected = browser is null;
        double expected = browser is null ? snapshot.Position : browser.Position + (!browser.Paused && !browser.Seeking ? lastBrowser.Elapsed.TotalSeconds * browser.Rate : 0);
        bool changed = snapshot.VideoId != browserId;
        if (snapshot.Generation < browserGeneration) return;
        bool reset = changed || snapshot.Generation != browserGeneration || snapshot.Seeking;
        browser = snapshot; lastBrowser.Restart();
        if (changed)
        {
            browserId = snapshot.VideoId; manualSrt = false; LoadSource([]); sourceStatus.Text = "Video " + BrowserSites.Name(browserId);
            speakerGender.Reset(); RefreshSpeakerModels(); UpdateEffectiveVoice();
        }
        else if (snapshot.Seeking) speakerGender.Seeked();
        // A cloned voice can vanish (new worker): check on every sample while it is the choice.
        if (!changed && selectedVoice == SpeakerVoice) UpdateEffectiveVoice();
        if (snapshot.Pitch is { Length: > 0 } pitch && speakerGender.Add(pitch))
        {
            UpdateEffectiveVoice();
            Diagnostics.Mark("voice_gender", detail: new { female = speakerGender.Female, hz = speakerGender.MedianHz, snapshot.Position });
            if (selectedVoice == AutoVoice)
                status.Text = $"Tự động: người nói giọng {(speakerGender.Female == true ? "nữ" : "nam")} • đọc bằng {effectiveVoice}";
        }
        if (reset)
        {
            if (changed || snapshot.Generation != browserGeneration) lastLiveCue = 0;
            ResetBrowserCaptions();
            browserGeneration = snapshot.Generation;
        }
        Tick(reset || Math.Abs(snapshot.Position - expected) > .6);
        if (!manualSrt && snapshot.Captions is { Length: > 0 } track) LoadTrack(track, snapshot.CaptionLanguage);
        // The viewer switched to subtitles in another language and no file for them has arrived: leave the old
        // track and translate the captions on screen until a full track in the new language comes.
        if (trackMode && !manualSrt && trackLanguage is not null && snapshot.CaptionLanguage is { } shown
            && !string.Equals(Primary(trackLanguage), Primary(shown), StringComparison.OrdinalIgnoreCase))
        {
            ResetBrowserCaptions(); LoadSource([]);
            status.Text = $"Đã đổi phụ đề sang {SourceLanguages.Find(shown)?.Phrase ?? shown} • dịch phụ đề đang hiện cho tới khi có bản đầy đủ.";
        }
        if (manualSrt) return;
        if (reconnected && status.Text.StartsWith("Mất cập nhật", StringComparison.Ordinal)) status.Text = "";
        sourceStatus.Text = $"Video {BrowserSites.Name(browserId)} • " + (snapshot.CaptionStatus switch
        {
            "enable" => $"Bật phụ đề (CC) trên {BrowserSites.Name(browserId)}: tiếng Anh, Nhật, Hàn, Trung…",
            "unavailable" => "Video không có phụ đề bằng ngôn ngữ app dịch được",
            "active" => "Đang nhận phụ đề" + (SourceLanguages.Find(snapshot.CaptionLanguage) is { } heard ? " " + heard.Phrase : ""),
            _ => "Đang chờ phụ đề"
        });
        if (trackMode)
        {
            // The whole track is known; on-screen captions would only duplicate it.
            sourceStatus.Text = $"Video {BrowserSites.Name(browserId)} • Đã nhận toàn bộ phụ đề ({source.Count} câu)";
            return;
        }
        if (snapshot.Seeking || snapshot.LiveCaptions is null) return;
        foreach (var cue in snapshot.LiveCaptions)
        {
            var item = new SubtitleCue($"{browserSession:N}-{browserGeneration}-{cue.Id}", cue.Start ?? cue.Observed,
                cue.End ?? cue.Observed, cue.Text, cue.Language ?? snapshot.CaptionLanguage);
            bool duplicate = cue.Id <= lastLiveCue;
            Diagnostics.Mark("youtube_cc_received", item.Id, new { videoId = snapshot.VideoId,
                snapshot.Position, snapshot.Rate, cue.Observed, cue.Start, cue.End, cue.ObservedAgeMs, duplicate });
            if (duplicate) continue;
            lastLiveCue = cue.Id;
            Diagnostics.Mark("youtube_cc_final", item.Id, new { english = Diagnostics.CaptureYouTube ? cue.Text : null, cue.Continues });
            string? continues = cue.Continues is long prefixId ? $"{browserSession:N}-{browserGeneration}-{prefixId}" : null;
            if (DialogueTurns.StartsTurn(item.English)) liveSpeaker = 1 - liveSpeaker;
            liveSpeakers[item.Id] = liveSpeaker;
            browserDub?.Add(item, DateTimeOffset.UtcNow, continues);
        }
    }
    private void LoadTrack(BrowserCue[] pieces, string? language)
    {
        var cues = YouTubeTrack.ToCues(pieces, $"{browserSession:N}-{browserId}").Select(cue => cue with { Language = language }).ToList();
        if (cues.Count == 0) return;
        ResetBrowserCaptions();
        LoadSource(cues); trackMode = true; trackLanguage = language;
        Diagnostics.Mark("youtube_track_loaded", detail: new { pieces = pieces.Length, cues = cues.Count });
        status.Text = $"Đã nhận {cues.Count} câu phụ đề {BrowserSites.Name(browserId)} • đang dịch trước";
        _ = PrepareSafelyAsync();
    }
    private void PrepareBrowser()
    {
        try
        {
            var (translate, audio) = createBrowserBackend();
            browserBackend = (translate, audio);
            status.Text = TranslatorStatus;
            browserDub = new BrowserDub(translate, audio,
                update =>
                {
                    captions.Apply(update, VideoTime(previousPosition));
                    english.Text = update.English; vietnamese.Text = update.Vietnamese;
                    ShowNowState(update.Id, "đã dịch");
                    overlay?.Update(update.English, update.Vietnamese);
                },
                (id, text) => Ui(() => { captions.MarkReading(id, text); if (id == nowId) ShowNowState(id, text); }),
                text =>
                {
                    long revision = Interlocked.Read(ref browserRevision);
                    Ui(() => { if (revision == browserRevision && browserSession != Guid.Empty) status.Text = text; });
                },
                VoiceFor); // On-screen captions follow dialogue turns too.
        }
        catch (Exception ex)
        {
            status.Text = ex is UserMessageException ? ex.Message : "Không khởi tạo được backend YouTube trên máy.";
        }
    }
    private void ResetBrowserCaptions()
    {
        Interlocked.Increment(ref browserRevision);
        browserDub?.Reset();
        english.Text = ""; vietnamese.Text = "";
        overlay?.Update("", "");
    }
    private string Translator => youtubeLocal?.EnglishTranslator ?? "bộ dịch trên máy";
    internal string TranslatorName => Translator;
    // Without the live pack, English goes to OPUS-MT: say once how to get the better translator.
    private string TranslatorStatus => youtubeLocal is { UsesNllbForEnglish: false }
        ? "OPUS-MT • VieNeu-TTS v3 Turbo trên máy • cài gói Nghe trực tiếp để dịch bằng NLLB-200, chính xác hơn nhiều"
        : $"{Translator} • VieNeu-TTS v3 Turbo trên máy";
    private async Task WarmBrowserAsync(YouTubeLocalBackend backend)
    {
        try { await backend.WarmUpAsync(read.IsChecked == true); }
        catch (Exception ex)
        {
            if (youtubeLocal == backend && browserSession != Guid.Empty)
                status.Text = ex is UserMessageException ? ex.Message : "Không nạp được model YouTube trên máy.";
        }
    }
    private void EndBrowser()
    {
        if (browserSession == Guid.Empty) return;
        bridge?.EndSession(browserSession);
        if (bridge is not null) { bridge.CurrentSession = Guid.Empty; bridge.WantVoiceSample = false; }
        browserSession = Guid.Empty; browser = null; lastLiveCue = 0;
        ResetBrowserCaptions();
        browserDub?.SetPlayback(false, read.IsChecked == true);
        ApplyMode();
    }
    internal void SetPlaybackRate(double value)
    {
        rate = value; media.SpeedRatio = value; Tick(true);
    }
    internal async Task StopAsync()
    {
        // A running save uses the worker this stop is about to close: end it first. Its progress is kept.
        CancelSaving();
        try { await savingTask; } catch { /* Reported by RunSavingAsync. */ }
        EndBrowser();
        ++playRequest;
        playing = false; media.Stop();
        engine?.Tick(previousPosition, false, rate);
        worker?.Abort();
        var oldYoutube = youtubeLocal; youtubeLocal = null; browserBackend = null;
        speakerByVideo.Clear(); speakerFailed.Clear(); // Cloned voices live in the worker being closed.
        var oldBrowser = browserDub; browserDub = null;
        oldYoutube?.Abort();
        await lifecycle.WaitAsync();
        try
        {
            var old = engine; engine = null; engineSavedKey = null;
            if (old is not null) await old.DisposeAsync();
            if (oldBrowser is not null) await oldBrowser.StopAsync();
            if (oldYoutube is not null) await oldYoutube.DisposeAsync();
            if (worker is not null) { await worker.DisposeAsync(); worker = null; }
            status.Text = browserMode ? "Đã dừng. Bấm Dịch video này trong tiện ích để mở phiên mới."
                : "Đã dừng. Bấm Chuẩn bị / Bắt đầu để mở phiên mới.";
        }
        finally { lifecycle.Release(); }
    }
    private async Task UseLiveAsync() { await ShutdownAsync(); Fallback?.Invoke(); }
    public Task ShutdownAsync() => shutdownTask ??= ShutdownCoreAsync();
    private async Task ShutdownCoreAsync()
    {
        if (allowClose) return;
        youtubeCard?.Cancel(); liveCard?.Cancel();
        closing = true; timer.Stop(); playing = false; media.Stop(); media.Close(); overlay?.Close(); lifetime.Cancel(); worker?.Abort();
        if (bridge is not null) { await bridge.DisposeAsync(); bridge = null; }
        await StopAsync(); allowClose = true; _ = Dispatcher.BeginInvoke(new Action(Close));
    }
    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        youtubeCard?.Cancel(); liveCard?.Cancel();
        if (allowClose) return;
        e.Cancel = true;
        if (closing) return;
        await ShutdownAsync();
    }
}

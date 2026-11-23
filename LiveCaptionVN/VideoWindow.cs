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
    private readonly TextBlock status = new() { Text = "Mở video và SRT tiếng Anh, hoặc kết nối YouTube.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6) };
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
    private BrowserSnapshot? browser;
    private readonly Stopwatch lastBrowser = new();
    private Guid browserSession;
    private long browserGeneration;
    private long lastLiveCue;
    private long browserRevision;
    private BrowserDub? browserDub;
    private YouTubeLocalBackend? youtubeLocal;
    private (Func<SubtitleCue, CancellationToken, Task<string>> Translate, IReadbackAudio Audio)? browserBackend;
    private volatile string selectedVoice = VieNeuReadbackAudio.DefaultVoice; // Read off the UI thread.
    private readonly ComboBox youtubeVoice = new()
    {
        ItemsSource = new[] { VieNeuReadbackAudio.DefaultVoice, VieNeuReadbackAudio.FemaleVoice },
        SelectedIndex = 0, Visibility = Visibility.Collapsed, MinWidth = 100,
        Margin = new Thickness(4), ToolTip = "Giọng đọc YouTube trên máy"
    };
    private long playRequest;
    private Task? shutdownTask;
    private readonly Dictionary<string, string> readingStates = [];
    private readonly Func<CancellationToken, Task<IVideoPreparation>>? createBackend;
    private readonly Func<(Func<SubtitleCue, CancellationToken, Task<string>>, IReadbackAudio)> createBrowserBackend;
    internal MediaElement Player => media;
    internal double CurrentPosition => media.Position.TotalSeconds;

    public VideoWindow() : this(null) { }
    internal VideoWindow(Func<CancellationToken, Task<IVideoPreparation>>? createBackend,
        Func<(Func<SubtitleCue, CancellationToken, Task<string>>, IReadbackAudio)>? createBrowserBackend = null)
    {
        this.createBackend = createBackend;
        this.createBrowserBackend = createBrowserBackend ?? (() =>
        {
            var backend = youtubeLocal = new YouTubeLocalBackend(LocalModels.Discover());
            return (backend.TranslateAsync, backend);
        });
        Title = "Xem video • LiveCaptionVN"; Width = 1080; Height = 860; MinWidth = 720; MinHeight = 650;
        var root = new DockPanel { Margin = new Thickness(16) }; Content = root;
        var tools = new WrapPanel(); DockPanel.SetDock(tools, Dock.Top); root.Children.Add(tools);
        Button Add(string text, Action action)
        {
            var b = new Button { Content = text, Margin = new Thickness(3), Padding = new Thickness(9, 6, 9, 6) };
            b.Click += (_, _) => action(); tools.Children.Add(b); return b;
        }
        Add("Mở video trong máy", OpenVideo);
        Add("Mở SRT tiếng Anh", OpenSrt);
        Add("Chuẩn bị", () => _ = PrepareSafelyAsync());
        Add("Bắt đầu / tiếp tục", () => _ = PlayAsync());
        Add("Tạm dừng", Pause);
        Add("Dừng", () => _ = StopAsync());
        Add("Kết nối YouTube", ConnectBrowser);
        Add("Chuyển sang trực tiếp", () => _ = UseLiveAsync());
        Add("Phụ đề nổi", ShowOverlay);
        tools.Children.Add(read);
        tools.Children.Add(youtubeVoice);
        youtubeVoice.SelectionChanged += (_, _) => selectedVoice = (string?)youtubeVoice.SelectedItem ?? VieNeuReadbackAudio.DefaultVoice;
        var speeds = new ComboBox { Width = 75, Margin = new Thickness(4), ItemsSource = new[] { .5, .75, 1, 1.25, 1.5, 2 }, SelectedItem = 1d };
        speeds.SelectionChanged += (_, _) => { if (browserMode) { status.Text = "Đổi tốc độ ngay trên YouTube; tiện ích sẽ đồng bộ."; return; } rate = (double)speeds.SelectedItem; media.SpeedRatio = rate; Tick(true); };
        tools.Children.Add(speeds);
        var bottom = new StackPanel(); DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(bottom);
        bottom.Children.Add(pair);
        var copy = new Button { Content = "Chép mã ghép nối", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(4) };
        copy.Click += (_, _) => { if (bridge is not null) { Clipboard.SetText(bridge.Token); status.Text = "Đã chép mã. Dán vào tiện ích LiveCaptionVN trên tab YouTube."; } };
        bottom.Children.Add(copy); bottom.Children.Add(sourceStatus); bottom.Children.Add(status); bottom.Children.Add(clock);
        var history = new ListBox { ItemsSource = captions.History, Height = 150, Margin = new Thickness(4) };
        var template = new DataTemplate(typeof(CaptionLine));
        var container = new FrameworkElementFactory(typeof(StackPanel));
        foreach (var property in new[] { "Time", "English", "Vietnamese", "Reading" })
        {
            var text = new FrameworkElementFactory(typeof(TextBlock));
            var binding = new System.Windows.Data.Binding(property);
            if (property == "English") binding.StringFormat = "Anh: {0}";
            if (property == "Vietnamese") binding.StringFormat = "Việt: {0}";
            text.SetBinding(TextBlock.TextProperty, binding);
            text.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
            container.AppendChild(text);
        }
        template.VisualTree = container; history.ItemTemplate = template; bottom.Children.Add(history);
        var center = new StackPanel(); root.Children.Add(center); center.Children.Add(media); center.Children.Add(seek); center.Children.Add(english); center.Children.Add(vietnamese);
        media.MediaOpened += (_, _) => { if (media.NaturalDuration.HasTimeSpan) seek.Maximum = media.NaturalDuration.TimeSpan.TotalSeconds; status.Text = "Video đã mở. Chuẩn bị bản dịch rồi Bắt đầu."; };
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
    }
    private void Ui(Action action) { if (!closing && !Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(new Action(() => { if (!closing) action(); })); }
    private void ShowOverlay()
    {
        if (overlay is null) { overlay = new CaptionOverlay(() => read.IsChecked = read.IsChecked != true); overlay.Closed += (_, _) => overlay = null; overlay.Show(); }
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
        youtubeVoice.Visibility = Visibility.Collapsed;
        media.Source = new Uri(Path.GetFullPath(path)); media.Pause(); media.Position = TimeSpan.Zero; previousPosition = 0;
        sourceStatus.Text = path;
        LoadSource([]);
        string srt = Path.ChangeExtension(path, ".srt");
        if (File.Exists(srt)) LoadSrt(srt); else status.Text = "Chưa có SRT. Mở SRT hoặc chuyển sang Phiên dịch trực tiếp (trình phát ngoài app).";
    }
    private void OpenSrt()
    {
        var dialog = new OpenFileDialog { Filter = "Phụ đề tiếng Anh|*.srt" };
        if (dialog.ShowDialog(this) == true) LoadSrt(dialog.FileName);
    }
    private void LoadSrt(string path)
    {
        try
        {
            if (new FileInfo(path).Length > 8_000_000) throw new FormatException("SRT vượt 8 MB.");
            var parsed = TimedSubtitles.ParseSrt(File.ReadAllText(path));
            ResetBrowserCaptions(); LoadSource(parsed); manualSrt = true;
            status.Text = $"Đã nạp {source.Count} đoạn từ SRT. Bấm Chuẩn bị; có thể chờ các đoạn đầu sẵn sàng trước khi phát.";
            sourceStatus.Text += " • SRT: " + Path.GetFileName(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException) { status.Text = "Không đọc được SRT: " + ex.Message; }
    }
    private void LoadSource(IReadOnlyList<SubtitleCue> cues)
    {
        source = cues; trackMode = false; readingStates.Clear(); captions.Reset(); english.Text = ""; vietnamese.Text = "";
        engine?.Load(source); Tick(true);
    }
    internal async Task PrepareSafelyAsync()
    {
        await lifecycle.WaitAsync();
        try
        {
            if (closing || engine is not null) return;
            if (browserMode && !manualSrt && !trackMode) return;
            if (source.Count == 0) { status.Text = "Thiếu phụ đề nguồn. Mở SRT, hoặc chuyển sang phiên dịch trực tiếp."; return; }
            IVideoPreparation backend;
            if (trackMode && browserBackend is { } youtube)
            {
                status.Text = "Đang dịch trước phụ đề YouTube bằng OPUS-MT • VieNeu-TTS trên máy…";
                backend = new BrowserTrackPreparation(youtube.Translate, youtube.Audio, () => selectedVoice);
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
            var current = engine;
            current.Status += text => Ui(() => { if (engine == current) status.Text = text; });
            current.Caption += value =>
            {
                // Tick is on the UI thread; this assignment precedes scheduled playback.
                if (engine != current || closing) return;
                english.Text = value.English; vietnamese.Text = value.Vietnamese;
                if (value.IsFinal) captions.Apply(value);
                overlay?.Update(value.English, value.Vietnamese);
            };
            current.Progress += (id, text) => Ui(() => { if (engine == current) { readingStates[id] = text; captions.MarkReading(id, text); } });
            current.Prepared += cue => Ui(() =>
            {
                if (engine != current || !source.Contains(cue.Cue)) return;
                captions.Apply(new(cue.Cue.Id, cue.Cue.English, cue.Vietnamese, true));
                captions.MarkReading(cue.Cue.Id, readingStates.GetValueOrDefault(cue.Cue.Id, "Đã chuẩn bị • chờ mốc video"));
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
        if (browserMode) { status.Text = "Tua trực tiếp trên YouTube."; return; }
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
                status.Text = "Mất cập nhật từ tab YouTube. Kiểm tra tiện ích/tab.";
            }
            browserDub?.SetPlayback(isPlaying && !manualSrt && !trackMode, read.IsChecked == true);
        }
        if (!dragging && !browserMode) seek.Value = Math.Clamp(position, 0, seek.Maximum);
        clock.Text = $"{position:0.00} giây • {speed:0.##}× • {(browserMode ? "đồng hồ YouTube" : "đồng hồ video cục bộ")}";
        if (!browserMode || manualSrt || trackMode)
            engine?.Tick(position, isPlaying, speed, discontinuity || position < previousPosition - .25 || Math.Abs(position - previousPosition) > 1);
        previousPosition = position;
    }
    internal string? BrowserToken => bridge?.Token;
    internal IReadOnlyList<CaptionLine> CaptionHistory => captions.History;
    internal string BrowserSourceStatus => sourceStatus.Text;
    internal void ConnectBrowser()
    {
        EndBrowser(); Pause(); browserMode = true; manualSrt = false; browserId = ""; LoadSource([]);
        youtubeVoice.Visibility = Visibility.Visible;
        if (bridge is null)
        {
            var candidate = new BrowserBridge();
            try { candidate.Start(); bridge = candidate; }
            catch (System.Net.Sockets.SocketException) { _ = candidate.DisposeAsync(); status.Text = "Cổng 18765 đang bận. Đóng phiên kết nối cũ rồi thử lại."; return; }
            bridge.Snapshot += snapshot => Ui(() => AcceptBrowser(snapshot));
        }
        pair.Text = bridge.Token; pair.Visibility = Visibility.Visible;
        sourceStatus.Text = "YouTube • ghép nối tiện ích Chrome/Edge bằng mã phía dưới";
        status.Text = "Dán mã vào tiện ích tại tab YouTube và bấm Dịch video này.";
    }
    private void AcceptBrowser(BrowserSnapshot snapshot)
    {
        if (!browserMode) return;
        if (snapshot.Started)
        {
            if (browserSession == snapshot.SessionId) return;
            EndBrowser(); browserSession = snapshot.SessionId; browserId = ""; browserGeneration = 0; manualSrt = false;
            LoadSource([]);
            status.Text = "";
            if (browserDub is null) PrepareBrowser();
            else status.Text = "OPUS-MT • VieNeu-TTS v3 Turbo trên máy";
            if (youtubeLocal is { } backend) _ = WarmBrowserAsync(backend);
            return;
        }
        if (browserSession == Guid.Empty || snapshot.SessionId != browserSession) return;
        if (snapshot.Stopped)
        {
            EndBrowser();
            engine?.Tick(previousPosition, false, rate);
            status.Text = "Đã ngắt phiên YouTube.";
            return;
        }
        bool reconnected = browser is null;
        double expected = browser is null ? snapshot.Position : browser.Position + (!browser.Paused && !browser.Seeking ? lastBrowser.Elapsed.TotalSeconds * browser.Rate : 0);
        bool changed = snapshot.VideoId != browserId;
        if (snapshot.Generation < browserGeneration) return;
        bool reset = changed || snapshot.Generation != browserGeneration || snapshot.Seeking;
        browser = snapshot; lastBrowser.Restart();
        if (changed) { browserId = snapshot.VideoId; manualSrt = false; LoadSource([]); sourceStatus.Text = "YouTube • " + browserId; }
        if (reset)
        {
            if (changed || snapshot.Generation != browserGeneration) lastLiveCue = 0;
            ResetBrowserCaptions();
            browserGeneration = snapshot.Generation;
        }
        Tick(reset || Math.Abs(snapshot.Position - expected) > .6);
        if (!manualSrt && snapshot.Captions is { Length: > 0 } track) LoadTrack(track);
        if (manualSrt) return;
        if (reconnected && status.Text.StartsWith("Mất cập nhật", StringComparison.Ordinal)) status.Text = "";
        sourceStatus.Text = "YouTube • " + browserId + " • " + (snapshot.CaptionStatus switch
        {
            "enable" => "Bật CC tiếng Anh trên YouTube",
            "unavailable" => "Video không có phụ đề tiếng Anh",
            "active" => "Đang nhận phụ đề",
            _ => "Đang chờ phụ đề"
        });
        if (trackMode)
        {
            // The whole track is known; on-screen captions would only duplicate it.
            sourceStatus.Text = $"YouTube • {browserId} • Đã nhận toàn bộ phụ đề ({source.Count} câu) • dịch trước";
            return;
        }
        if (snapshot.Seeking || snapshot.LiveCaptions is null) return;
        foreach (var cue in snapshot.LiveCaptions)
        {
            var item = new SubtitleCue($"{browserSession:N}-{browserGeneration}-{cue.Id}", cue.Start ?? cue.Observed,
                cue.End ?? cue.Observed, cue.Text);
            bool duplicate = cue.Id <= lastLiveCue;
            Diagnostics.Mark("youtube_cc_received", item.Id, new { videoId = snapshot.VideoId,
                snapshot.Position, snapshot.Rate, cue.Observed, cue.Start, cue.End, cue.ObservedAgeMs, duplicate });
            if (duplicate) continue;
            lastLiveCue = cue.Id;
            Diagnostics.Mark("youtube_cc_final", item.Id, new { english = Diagnostics.CaptureYouTube ? cue.Text : null, cue.Continues });
            string? continues = cue.Continues is long prefixId ? $"{browserSession:N}-{browserGeneration}-{prefixId}" : null;
            browserDub?.Add(item, DateTimeOffset.UtcNow, continues);
        }
    }
    private void LoadTrack(BrowserCue[] pieces)
    {
        var cues = YouTubeTrack.ToCues(pieces, $"{browserSession:N}-{browserId}");
        if (cues.Count == 0) return;
        ResetBrowserCaptions();
        LoadSource(cues); trackMode = true;
        Diagnostics.Mark("youtube_track_loaded", detail: new { pieces = pieces.Length, cues = cues.Count });
        status.Text = $"Đã nhận {cues.Count} câu phụ đề YouTube • đang dịch trước";
        _ = PrepareSafelyAsync();
    }
    private void PrepareBrowser()
    {
        try
        {
            var (translate, audio) = createBrowserBackend();
            browserBackend = (translate, audio);
            status.Text = "OPUS-MT • VieNeu-TTS v3 Turbo trên máy";
            browserDub = new BrowserDub(translate, audio,
                update =>
                {
                    captions.Apply(update);
                    english.Text = update.English; vietnamese.Text = update.Vietnamese;
                    overlay?.Update(update.English, update.Vietnamese);
                },
                (id, text) => Ui(() => captions.MarkReading(id, text)),
                text =>
                {
                    long revision = Interlocked.Read(ref browserRevision);
                    Ui(() => { if (revision == browserRevision && browserSession != Guid.Empty) status.Text = text; });
                },
                () => (string?)youtubeVoice.SelectedItem ?? VieNeuReadbackAudio.DefaultVoice);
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
        browserSession = Guid.Empty; browser = null; lastLiveCue = 0;
        ResetBrowserCaptions();
        browserDub?.SetPlayback(false, read.IsChecked == true);
    }
    internal void SetPlaybackRate(double value)
    {
        rate = value; media.SpeedRatio = value; Tick(true);
    }
    internal async Task StopAsync()
    {
        EndBrowser();
        ++playRequest;
        playing = false; media.Stop();
        engine?.Tick(previousPosition, false, rate);
        worker?.Abort();
        var oldYoutube = youtubeLocal; youtubeLocal = null; browserBackend = null;
        var oldBrowser = browserDub; browserDub = null;
        oldYoutube?.Abort();
        await lifecycle.WaitAsync();
        try
        {
            var old = engine; engine = null;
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
        closing = true; timer.Stop(); playing = false; media.Stop(); media.Close(); overlay?.Close(); lifetime.Cancel(); worker?.Abort();
        if (bridge is not null) { await bridge.DisposeAsync(); bridge = null; }
        await StopAsync(); allowClose = true; _ = Dispatcher.BeginInvoke(new Action(Close));
    }
    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (allowClose) return;
        e.Cancel = true;
        if (closing) return;
        await ShutdownAsync();
    }
}

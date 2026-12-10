using System.Windows;
using System.Windows.Controls;
using LiveCaptionVN;

internal static class UiSmoke
{
    public static int Run()
    {
        Exception? failure = null;
        int checks = 0;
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
                        checks++;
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
                    Assert(window.Title == "LiveCaptionVN" && mode.SelectedIndex == 3 && start.IsEnabled && !stop.IsEnabled, "Window defaults to local dubbing without starting capture");
                    var localVoice = Control<ComboBox>("LocalVoiceBox");
                    string expectedVoice = VieNeuReadbackAudio.IsInstalled(LocalModels.Discover())
                        ? VieNeuReadbackAudio.DefaultVoice : "piper-vi_VN-vais1000-medium";
                    Assert(Control<CheckBox>("ReadCheck").IsChecked == true && (localVoice.SelectedItem as ComboBoxItem)?.Tag as string == expectedVoice,
                        "Local mode prefers installed VieNeu and keeps Piper available without Azure keys");
                    Assert(Control<ComboBoxItem>("AzureModeItem").Visibility == Visibility.Collapsed && !Control<ComboBoxItem>("AzureModeItem").IsEnabled,
                        "Unconfigured Azure option is hidden and disabled in normal UI");
                    Assert(Control<ComboBox>("VoiceBox").Visibility == Visibility.Collapsed && localVoice.Visibility == Visibility.Visible &&
                        localVoice.Items.Count == 3, "Local UI offers two VieNeu presets and Piper");
                    var floating = new CaptionOverlay(() => { });
                    floating.Show(); floating.Update("Hello", "Xin chào");
                    Assert(floating.Topmost && floating.IsVisible && floating.Title.Contains("Phụ đề nổi"), "Floating bilingual window opens pinned without audio capture");
                    floating.Close();
                    mode.SelectedIndex = 1;
                    Control<CheckBox>("ReadCheck").IsChecked = false;
                    start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => status.Text.StartsWith("Đang mô phỏng"));
                    Assert(!start.IsEnabled && stop.IsEnabled && !mode.IsEnabled, "Running mock locks mode and enables Stop");
                    await Until(() => Control<TextBlock>("EnglishText").Text == "Welcome to L");
                    Assert(history.Items.Count == 0, "Partial updates visible without adding history");
                    await Until(() => history.Items.Count == 1);
                    Assert(Control<TextBlock>("VietnameseText").Text == "Chào mừng bạn đến với LiveCaptionVN." && Control<TextBlock>("ResultKind").Text == "đã chốt", "Final bilingual text and bound history visible");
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
                    Control<CheckBox>("ReadCheck").IsChecked = true;
                    await Until(() => Control<TextBlock>("ReadingText").Text.Contains("SPEECH_KEY"));
                    Assert(stop.IsEnabled && status.Text.StartsWith("Đang mô phỏng"), "Missing TTS config reports reading unavailable while mock captions keep running");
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
                    Assert(Control<TextBlock>("ResultKind").Text == "đã chốt", "Duplicate injected finals produce one bound history row");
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

                    var localOutput = new FakeReadbackAudio();
                    var localSession = new FakeSession();
                    window = new MainWindow(_ => localSession, () => localOutput);
                    window.Show();
                    Control<ComboBox>("LocalVoiceBox").SelectedIndex = 1;
                    Control<Button>("StartButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => Control<TextBlock>("ReadingText").Text.StartsWith("Đọc bản dịch bật"));
                    localSession.SendCaption(new("local-selected", "Hello", "Xin chào.", true));
                    await Until(() => localOutput.Played.Count == 1);
                    Assert(localOutput.Voices.Single() == VieNeuReadbackAudio.FemaleVoice,
                        "Local dubbing sends new captions to the selected Quỳnh Anh preset");
                    window.Close();
                    await Until(() => !window.IsVisible);

                    var speechOutputs = new List<FakeReadbackAudio>();
                    var speechSession = new FakeSession();
                    window = new MainWindow(_ => speechSession, () =>
                    {
                        var output = new FakeReadbackAudio(); speechOutputs.Add(output); return output;
                    }, revealAzureOptions: true);
                    window.Show();
                    start = Control<Button>("StartButton"); stop = Control<Button>("StopButton");
                    status = Control<TextBlock>("StatusText"); history = Control<ListBox>("HistoryList");
                    var reading = Control<CheckBox>("ReadCheck");
                    var voice = Control<ComboBox>("VoiceBox");
                    var speechStatus = Control<TextBlock>("ReadingText");
                    Control<ComboBox>("ModeBox").SelectedIndex = 2; // Retain Azure voice coverage.
                    Assert(Control<ComboBoxItem>("AzureModeItem").Visibility == Visibility.Visible && voice.Visibility == Visibility.Visible,
                        "Explicit Azure opt-in keeps retained backend and voice UI available");
                    Assert(reading.IsChecked == true && speechOutputs.Count == 0, "Dubbing defaults on but does not initialize TTS before Start");
                    start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => speechStatus.Text.StartsWith("Đọc bản dịch bật"));
                    Assert(speechSession.StartCount == 1 && speechSession.ReadbackRequested && speechSession.PrepareCount == 1, "One Start requests isolated capture and automatically enables the TTS worker");
                    speechSession.SendCaption(new("tts-a", "En", "Tạm", false));
                    await Task.Delay(100);
                    Assert(speechOutputs[0].Synthesized.IsEmpty && history.Items.Count == 0, "Partial caption cannot trigger TTS from WPF");
                    speechSession.SendCaption(new("tts-a", "En", "Một", true));
                    speechSession.SendCaption(new("tts-a", "En", "Một", true));
                    speechSession.SendCaption(new("tts-b", "En", "Hai", true));
                    await Until(() => speechOutputs[0].Played.Count == 1 && history.Items.Count == 2);
                    Assert(speechOutputs[0].Voices.Single() == AzureReadbackAudio.HoaiMy, "One-click dubbing reads first finalized caption using Hoai My");
                    Control<Button>("ToggleVoiceButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => speechOutputs[0].PlayCanceled);
                    Assert(speechOutputs[0].Synthesized.Count == 1 && history.Items.Count == 2, "Disabling reading cancels audio and pending speech while retaining history");
                    Assert(reading.IsChecked == false && Control<Button>("ToggleVoiceButton").Content.ToString() == "Bật giọng đọc" && speechSession.StopCount == 0, "Mute button switches to subtitles only without stopping recognition");
                    speechSession.SendCaption(new("tts-c", "En", "Ba", true));
                    await Until(() => history.Items.Count == 3);
                    Assert(speechOutputs[0].Played.Count == 1, "Captions keep updating after reading is disabled");
                    reading.IsChecked = true;
                    await Until(() => speechOutputs.Count == 2 && speechStatus.Text.StartsWith("Đọc bản dịch bật"));
                    voice.SelectedIndex = 1;
                    await Until(() => speechOutputs.Count == 3 && speechStatus.Text.StartsWith("Đọc bản dịch bật"));
                    speechSession.SendCaption(new("tts-d", "En", "Bốn", true));
                    await Until(() => speechOutputs[2].Played.Count == 1);
                    Assert(speechOutputs[2].Voices.Single() == AzureReadbackAudio.NamMinh, "Voice selector configures Nam Minh for new finalized caption");
                    speechOutputs[2].ThrowOnSynthesis = true;
                    speechSession.SendCaption(new("tts-e", "En", "Năm", true));
                    speechOutputs[2].Release();
                    await Until(() => speechStatus.Text.StartsWith("Lỗi đọc"));
                    speechSession.SendCaption(new("tts-f", "En", "Sáu", true));
                    await Until(() => history.Items.Count == 6);
                    Assert(stop.IsEnabled && !status.Text.StartsWith("Lỗi"), "TTS error leaves running subtitle session and history functional");
                    reading.IsChecked = false;
                    await Until(() => speechStatus.Text.Contains("đã dừng"));
                    speechSession.ReadingUnavailable = "Không thiết lập được process loopback — giữ phụ đề.";
                    reading.IsChecked = true;
                    await Until(() => speechStatus.Text.Contains("Không thiết lập"));
                    speechSession.SendCaption(new("tts-g", "En", "Bảy", true));
                    await Until(() => history.Items.Count == 7);
                    Assert(speechOutputs.Last().Synthesized.IsEmpty && stop.IsEnabled, "Isolation failure prevents speech but keeps caption session running");
                    reading.IsChecked = false;
                    await Until(() => speechStatus.Text.Contains("đã dừng"));
                    speechSession.ReadingUnavailable = null;
                    reading.IsChecked = true;
                    await Until(() => speechStatus.Text.StartsWith("Đọc bản dịch bật"));
                    var stopOutput = speechOutputs.Last();
                    speechSession.SendCaption(new("tts-stop", "En", "Dừng", true));
                    await Until(() => stopOutput.Played.Count == 1);
                    stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => start.IsEnabled);
                    Assert(stopOutput.PlayCanceled && speechSession.StopCount == 1, "Stop button cancels active reading and subtitle session together");
                    start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => speechStatus.Text.StartsWith("Đọc bản dịch bật"));
                    var closeOutput = speechOutputs.Last();
                    speechSession.SendCaption(new("tts-close", "En", "Đóng", true));
                    await Until(() => closeOutput.Played.Count == 1);
                    window.Close(); await Until(() => !window.IsVisible);
                    Assert(closeOutput.PlayCanceled && speechSession.StopCount == 2, "Closing window cancels active reading before releasing capture");

                    var earlySession = new FakeSession { StartupFinal = new("early", "First English sentence", "Câu đầu tiên", true) };
                    var earlyOutput = new FakeReadbackAudio();
                    window = new MainWindow(_ => earlySession, () => earlyOutput);
                    window.Show();
                    Control<Button>("StartButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => earlyOutput.Played.Count == 1);
                    Assert(earlyOutput.Played.Single() == "Câu đầu tiên" && Control<ListBox>("HistoryList").Items.Count == 1,
                        "Final arriving during startup is retained and spoken after isolation is ready");
                    window.Close(); await Until(() => !window.IsVisible);

                    // A real TTS backend may be constructed from the same validated snapshot
                    // even if process environment changes later. No caption is emitted here,
                    // therefore this never requests synthesis or opens a playback device.
                    var sharedSettings = AzureSpeechSettings.Load(name => name == "SPEECH_KEY" ? "test-only-shared-snapshot" : "southeastasia");
                    var sharedSession = new FakeSession { ProvidedSpeechSettings = sharedSettings };
                    window = new MainWindow(_ => sharedSession);
                    window.Show();
                    Control<Button>("StartButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => Control<TextBlock>("ReadingText").Text.StartsWith("Đọc bản dịch bật"));
                    Assert(sharedSession.PrepareCount == 1, "WPF TTS uses session snapshot instead of rereading absent process variables");
                    window.Close(); await Until(() => !window.IsVisible);

                    window = new MainWindow(_ => new LocalSession(new LocalModels(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "LiveCaptionVN-no-models-" + Guid.NewGuid().ToString("N")))));
                    window.Show();
                    Control<Button>("StartButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => Control<TextBlock>("StatusText").Text.StartsWith("Lỗi:"));
                    Assert(Control<TextBlock>("StatusText").Text.Contains("ggml-base.en.bin") && !Control<TextBlock>("StatusText").Text.Contains("SPEECH_KEY") && Control<Button>("StartButton").IsEnabled,
                        "Local missing-model error is recoverable without Azure credentials");
                    window.Close(); await Until(() => !window.IsVisible);
                    Assert(!window.IsVisible, "Closing after failed startup does not recursively close WPF window");

                    // First-run setup card: the repo has both packs, so normal windows show none.
                    window = new MainWindow(_ => new FakeSession());
                    window.Show();
                    Assert(((Panel)window.FindName("SetupHost")).Children.Count == 0 && Control<Button>("StartButton").IsEnabled, "No setup card when the live pack is installed");
                    window.Close(); await Until(() => !window.IsVisible);

                    string setupTemp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "LiveCaptionVN-card-" + Guid.NewGuid().ToString("N"));
                    try
                    {
                        string uvHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(SetupChecks.FakeHost.MakeZip()));
                        SetupService MakeService(string name, SetupChecks.FakeHost host) =>
                            new(new LocalModels(System.IO.Path.Combine(setupTemp, name), System.IO.Path.Combine(setupTemp, "app", "local")), host) { UvSha256 = uvHash };
                        var cardHost = new SetupChecks.FakeHost();
                        var card = new SetupCard(SetupPack.Live, () => MakeService("ok", cardHost));
                        int installed = 0; card.Installed += () => installed++;
                        var cardWindow = new Window { Content = card, Width = 700, Height = 400 };
                        cardWindow.Resources.MergedDictionaries.Add(Theme.Resources);
                        cardWindow.Show();
                        Assert(card.Primary.Content as string == "Tải và cài đặt" && !card.CancelButton.IsVisible, "Setup card offers one primary install action");
                        Assert(card.NoteMessage.Contains("Tải khoảng 2,7 GB (thêm khoảng 1 GB nếu chưa cài gói YouTube), cần khoảng 6 GB trống.") &&
                               card.LicenceMessage == "NLLB-200: chỉ dùng phi thương mại (CC-BY-NC-4.0)", "Live card states the honest download/disk size and the NLLB licence");
                        var ytText = new SetupCard(SetupPack.YouTube, () => MakeService("unused", new SetupChecks.FakeHost()));
                        Assert(ytText.NoteMessage.Contains("Tải khoảng 1,3 GB, cần khoảng 3 GB trống.") && ytText.LicenceMessage.Contains("Apache-2.0"),
                            "YouTube card states size, free space and the model licences");
                        card.Primary.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Assert(card.IsRunning && card.CancelButton.IsVisible && !card.Primary.IsVisible, "Setup card switches to running with Cancel");
                        cardWindow.UpdateLayout();
                        Assert(card.Bar.IsVisible && card.Bar.ActualWidth >= 400, "Setup progress bar has a visible width while running");
                        await Until(() => installed == 1);
                        Assert(cardHost.Calls.Count == 5 && !card.IsRunning, "Setup card runs the install to completion and raises Installed");

                        var failHost = new SetupChecks.FakeHost { FailContaining = "requirements.lock" };
                        var failCard = new SetupCard(SetupPack.Live, () => MakeService("fail", failHost));
                        cardWindow.Content = failCard;
                        failCard.Primary.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await Until(() => failCard.ErrorMessage.Length > 0);
                        Assert(failCard.ErrorMessage.Contains("thư viện") && failCard.Primary.Content as string == "Thử lại" && failCard.Primary.IsVisible, "Failed install shows the Vietnamese error and Thử lại");
                        failHost.FailContaining = null;
                        failCard.Primary.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await Until(() => failCard.ErrorMessage.Length == 0 && !failCard.IsRunning);
                        Assert(failHost.Calls.Any(c => c.EndsWith("download_models.py")), "Thử lại resumes and finishes the install");
                        int attempts = 0; var oddHost = new SetupChecks.FakeHost();
                        var oddCard = new SetupCard(SetupPack.Live, () => attempts++ == 0 ? throw new UnauthorizedAccessException("từ chối truy cập") : MakeService("odd", oddHost));
                        cardWindow.Content = oddCard;
                        oddCard.Primary.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await Until(() => oddCard.ErrorMessage.Length > 0);
                        Assert(oddCard.ErrorMessage.Contains("từ chối truy cập") && oddCard.Primary.Content as string == "Thử lại" && !oddCard.IsRunning, "Unexpected exception ends in the error state with Thử lại");
                        oddCard.Primary.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await Until(() => oddCard.ErrorMessage.Length == 0 && !oddCard.IsRunning && oddHost.Calls.Count == 5);
                        Assert(attempts == 2, "A second click after an unexpected exception runs again");

                        var stuckHost = new SetupChecks.FakeHost { Block = new TaskCompletionSource().Task };
                        var stuckCard = new SetupCard(SetupPack.Live, () => MakeService("stuck", stuckHost));
                        cardWindow.Content = stuckCard;
                        stuckCard.Primary.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await stuckHost.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                        stuckCard.Cancel();
                        await Until(() => !stuckCard.IsRunning);
                        Assert(stuckCard.Primary.IsVisible && stuckCard.ErrorMessage.Length == 0 && stuckCard.Primary.Content as string == "Tải và cài đặt",
                            "Cancel() stops a running install and returns the card to idle");
                        var afterHost = new SetupChecks.FakeHost();
                        var afterCard = new SetupCard(SetupPack.Live, () => MakeService("after-cancel", afterHost));
                        cardWindow.Content = afterCard;
                        afterCard.Primary.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await Until(() => !afterCard.IsRunning);
                        Assert(afterCard.ErrorMessage.Length == 0 && afterHost.Calls.Count == 5, "After Cancel() the install lock is free for the next install");
                        cardWindow.Close();

                        var missingHost = new SetupChecks.FakeHost();
                        window = new MainWindow(_ => new FakeSession(), livePackPresent: () => false, setupService: () => MakeService("window", missingHost));
                        window.Show();
                        var windowCard = (SetupCard)((Panel)window.FindName("SetupHost")).Children[0];
                        Assert(windowCard.Visibility == Visibility.Visible && !Control<Button>("StartButton").IsEnabled, "Missing live pack shows the card and keeps Start disabled");
                        windowCard.Primary.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await Until(() => windowCard.Visibility == Visibility.Collapsed);
                        Assert(Control<Button>("StartButton").IsEnabled, "Installed hides the card and re-enables Start");
                        window.Close(); await Until(() => !window.IsVisible);

                        var closeHost = new SetupChecks.FakeHost { Block = new TaskCompletionSource().Task };
                        window = new MainWindow(_ => new FakeSession(), livePackPresent: () => false, setupService: () => MakeService("close", closeHost));
                        window.Show();
                        var closeCard = (SetupCard)((Panel)window.FindName("SetupHost")).Children[0];
                        closeCard.Primary.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await closeHost.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                        window.Close(); await Until(() => !window.IsVisible && !closeCard.IsRunning);
                        Assert(!closeCard.IsRunning, "Closing the main window cancels a running install");

                        var ytHost = new SetupChecks.FakeHost();
                        var ytWindow = new VideoWindow(null, null, () => false, () => MakeService("yt", ytHost), livePackPresent: () => true);
                        try
                        {
                            ytWindow.Show(); ytWindow.ShowMode(RailMode.YouTube);
                            Assert(ytWindow.SetupCardVisible && !ytWindow.PairingVisible && ytWindow.YouTubeSetupCard is not null, "Missing YouTube pack shows the card in place of pairing");
                            ytWindow.YouTubeSetupCard!.Primary.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            await Until(() => !ytWindow.SetupCardVisible);
                            Assert(ytWindow.PairingVisible && ytHost.Calls.Count == 8, "Installed hides the YouTube card and shows pairing"); // 7 steps + speaker-voice models
                        }
                        finally { await ytWindow.ShutdownAsync(); }

                        var videoHost = new SetupChecks.FakeHost();
                        var videoWindow = new VideoWindow(null, null, () => true, () => MakeService("video", videoHost), livePackPresent: () => false);
                        try
                        {
                            videoWindow.Show(); videoWindow.ShowMode(RailMode.Video);
                            Assert(videoWindow.SetupCardVisible && videoWindow.ShownSetupCard == videoWindow.LiveSetupCard && videoWindow.LiveSetupCard is not null &&
                                   !videoWindow.PrepareEnabled && !videoWindow.PlayEnabled, "Missing live pack shows the live card on Video & SRT and disables Prepare/Play");
                            videoWindow.LiveSetupCard!.Primary.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            await Until(() => !videoWindow.SetupCardVisible);
                            Assert(videoWindow.PrepareEnabled && videoWindow.PlayEnabled && videoHost.Calls.Count == 5, "Installed hides the live card and enables Prepare/Play");
                        }
                        finally { await videoWindow.ShutdownAsync(); }

                        var videoCloseHost = new SetupChecks.FakeHost { Block = new TaskCompletionSource().Task };
                        var closingVideo = new VideoWindow(null, null, () => true, () => MakeService("video-close", videoCloseHost), livePackPresent: () => false);
                        closingVideo.Show();
                        closingVideo.LiveSetupCard!.Primary.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await videoCloseHost.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                        closingVideo.Close(); await Until(() => !closingVideo.IsVisible && !closingVideo.LiveSetupCard!.IsRunning);
                        Assert(!closingVideo.LiveSetupCard!.IsRunning, "Closing the video window cancels a running install");
                    }
                    finally { try { System.IO.Directory.Delete(setupTemp, true); } catch (System.IO.IOException) { } }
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
        return checks;
    }
}

internal sealed class FakeSession : CaptionSession
{
    public AzureSpeechSettings? ProvidedSpeechSettings { get; init; }
    public override AzureSpeechSettings? SpeechSettings => ProvidedSpeechSettings;
    public string? ReadingUnavailable { get; set; }
    public int PrepareCount { get; private set; }
    public override Task<string?> PrepareReadingAsync() { PrepareCount++; return Task.FromResult(ReadingUnavailable); }
    public int StartCount { get; private set; }
    public int StopCount { get; private set; }
    public CaptionUpdate? StartupFinal { get; init; }
    public override async Task StartAsync() { StartCount++; if (StartupFinal is not null) Emit(StartupFinal); await Task.Delay(100); }
    public override async Task StopAsync() { StopCount++; await Task.Delay(50); }
    public void SendLevel(double peak) => Meter(peak);
    public void SendCaption(CaptionUpdate update) => Emit(update);
    public void Break(string message) => Fail(message);
}

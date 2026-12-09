using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LiveCaptionVN;

// Real WPF window, real Whisper, fake voice: a video with no subtitles gets them made, its dub saved,
// and on the next open plays from the saved dub. Run: --library-ui <mp4> <folder for screenshots>.
internal static class LibraryUiSmoke
{
    public static void Run(string mp4, string shots)
    {
        Exception? failure = null;
        string folder = Path.Combine(Path.GetTempPath(), "LiveCaptionVN-library-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder); Directory.CreateDirectory(shots);
        string video = Path.Combine(folder, "Bài học.mp4");
        File.Copy(mp4, video);
        var thread = new Thread(() =>
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Dispatcher.InvokeAsync(async () =>
            {
                VideoWindow? window = null;
                try
                {
                    int prepared = 0;
                    var backend = new FakeBackend(() => prepared++);
                    window = new VideoWindow(_ => Task.FromResult<IVideoPreparation>(backend)) { Width = 1180, Height = 880 };
                    window.Show(); window.Player.Volume = 0;
                    async Task Until(Func<bool> predicate, int seconds = 20)
                    {
                        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
                        while (!predicate()) await Task.Delay(50, timeout.Token);
                    }
                    void Check(bool value, string name) { if (!value) throw new Exception(name); Console.WriteLine("PASS library WPF: " + name); }
                    window.OpenLocalFile(video);
                    await Until(() => window.Player.NaturalDuration.HasTimeSpan);
                    Check(window.TranscribeOffered && window.SaveDubLabel is null && window.StatusText.Contains("Tạo phụ đề từ âm thanh"),
                        "A video without subtitles offers to make them, and nothing to save yet");
                    Shot(window, Path.Combine(shots, "1-no-subtitles.png"));
                    await window.TranscribeAsync();
                    Check(File.Exists(Path.ChangeExtension(video, ".srt")) && window.SourceCount >= 5 && !window.TranscribeOffered,
                        $"Whisper made {window.SourceCount} sentences, saved the SRT beside the video and loaded it");
                    Check(window.SaveDubLabel == "Lưu bản lồng tiếng", "Once there are subtitles, the dub can be saved");
                    await window.SaveDubAsync();
                    Check(DubLibrary.Find(video) is { Complete: true } && File.Exists(DubLibrary.SrtFor(video)) && prepared == window.SourceCount
                        && window.SaveDubLabel == "Lưu lại bản lồng tiếng" && window.StatusText.StartsWith("Đã lưu bản lồng tiếng"),
                        "Saving voices every sentence once and writes the dub and a Vietnamese SRT beside the video");
                    Shot(window, Path.Combine(shots, "2-dub-saved.png"));
                    // Next time: the saved dub plays with no backend at all.
                    await window.StopAsync();
                    window.OpenLocalFile(video);
                    await window.PrepareSafelyAsync();
                    Check(window.PlayingSavedDub && window.StatusText.Contains("không cần nạp model"), "Opening the video again plays the saved dub, no model loaded");
                    int before = prepared;
                    await window.PlayAsync();
                    await Until(() => window.CurrentPosition > 1.5);
                    Check(prepared == before && window.CaptionHistory.Count + 1 >= 1, "Playback reads from the saved dub, not the backend");
                    window.Pause();
                    await window.StopAsync();
                    File.Delete(Path.ChangeExtension(video, ".srt"));
                    window.OpenLocalFile(video);
                    Check(window.SourceCount > 0 && window.StatusText.StartsWith("Có bản lồng tiếng đã lưu"), "Without the SRT, the saved dub still brings its sentences");
                    Shot(window, Path.Combine(shots, "3-reopened.png"));
                    // A computer without the live pack (a copied video and its dub) still plays the saved dub.
                    var bare = new VideoWindow(null, livePackPresent: () => false);
                    bare.Show(); bare.Player.Volume = 0;
                    bare.OpenLocalFile(video);
                    await bare.PrepareSafelyAsync();
                    Check(bare.PlayEnabled && bare.PrepareEnabled && bare.PlayingSavedDub, "Without the model pack, a saved dub can still be started");
                    await bare.ShutdownAsync();
                    // Deleting the saved dub: offered while one exists, gone after, the sentences still loaded.
                    Check(window.DeleteDubOffered, "A saved dub can be deleted");
                    await window.DeleteSavedDubAsync(confirm: false);
                    Check(!window.DeleteDubOffered && DubLibrary.Find(video) is null && window.SourceCount > 0 && File.Exists(DubLibrary.SrtFor(video))
                        && window.StatusText.StartsWith("Đã xóa bản lồng tiếng") && !window.PlayingSavedDub,
                        "Deleting the saved dub keeps the video, the Vietnamese SRT and the loaded sentences");
                    var glossary = new GlossaryWindow(); glossary.Show(); Shot(glossary, Path.Combine(shots, "4-glossary.png")); glossary.Close();
                    Notebook.Add("Ask not what your country can do for you.", "Đừng hỏi tổ quốc làm được gì cho bạn.", "YouTube");
                    Notebook.Add("Look it up in the dictionary.", "Tra trong từ điển.", "Bài học.mp4");
                    var notebook = new NotebookWindow(); notebook.Show();
                    notebook.HideTranslations(true);
                    Check(notebook.Shown == 2 && notebook.ShownVietnamese(0).StartsWith("• • •"), "Notebook: hiding translations covers every card");
                    Check(notebook.Flip(0) && notebook.ShownVietnamese(0) == "Tra trong từ điển." && notebook.ShownVietnamese(1).StartsWith("• • •"),
                        "Notebook: turning one card over shows only its translation");
                    Shot(notebook, Path.Combine(shots, "5-notebook.png"));
                    notebook.Search("tu dien");
                    Check(notebook.Shown == 1 && notebook.ShownVietnamese(0) == "Tra trong từ điển.", "Notebook: searching without accents finds the sentence and keeps it turned over");
                    Shot(notebook, Path.Combine(shots, "6-notebook-search.png"));
                    notebook.Close();
                    Console.WriteLine("Real WPF window and Whisper; the voice was a fake. Screenshots: " + shots);
                }
                catch (Exception ex) { failure = ex; }
                finally { if (window is not null) await window.ShutdownAsync(); app.Shutdown(); }
            });
            app.Run();
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        bool done = thread.Join(TimeSpan.FromMinutes(5));
        try { Directory.Delete(folder, true); } catch (IOException) { }
        if (!done) throw new TimeoutException("Library UI test timed out.");
        if (failure is not null) throw new Exception("Library UI test failed", failure);
    }

    static void Shot(Window window, string path)
    {
        window.UpdateLayout();
        if (window.Content is not FrameworkElement root) return;
        var bitmap = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(window.Background, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            context.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
        }
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path); encoder.Save(file);
    }

    sealed class FakeBackend(Action counted) : IVideoPreparation
    {
        // A short silent WAV, as Piper would return.
        static readonly byte[] Wave = MakeWave();
        public Task<PreparedCue> PrepareAsync(SubtitleCue cue, CancellationToken token)
        {
            counted();
            return Task.FromResult(new PreparedCue(cue, "Bản dịch: " + cue.English, Wave));
        }
        public Task PlayAsync(byte[] audio, CancellationToken token) => Task.CompletedTask;
        static byte[] MakeWave()
        {
            using var stream = new MemoryStream();
            using (var writer = new NAudio.Wave.WaveFileWriter(stream, new NAudio.Wave.WaveFormat(16000, 16, 1))) writer.Write(new byte[3200], 0, 3200);
            return stream.ToArray();
        }
    }
}

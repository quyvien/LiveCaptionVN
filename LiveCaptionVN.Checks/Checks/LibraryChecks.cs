using System.Collections.Concurrent;
using System.IO;
using System.Text;
using LiveCaptionVN;

// Saved dubs, the translation cache, the glossary, dialogue voices, the notebook and made subtitles.
internal static class LibraryChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        string root = Path.Combine(Path.GetTempPath(), "LiveCaptionVN-library-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            GlossaryChecks(check, root);
            await CacheChecks(check, root);
            await DubChecks(check, root);
            DialogueChecks(check);
            await DialogueVoiceChecks(check);
            NotebookChecks(check, root);
            TranscriberChecks(check);
        }
        finally { try { Directory.Delete(root, true); } catch (IOException) { } }
    }

    static void GlossaryChecks(Action<bool, string> check, string root)
    {
        var terms = Glossary.Parse("# note\nmachine learning = học máy\n  GPU=card   đồ họa \nno equals sign\n= trống\nMachine Learning = máy học\n", out int invalid);
        check(terms.Count == 2 && terms[0] == ("Machine Learning", "máy học") && terms[1] == ("GPU", "card đồ họa") && invalid == 2,
            "Glossary: comments skipped, spaces tidied, bad lines counted, a later line for the same term wins");
        Glossary.Parse("# note\nok = được\nno equals sign\n\n= trống\n", out IReadOnlyList<int> lines);
        check(lines is [3, 5] && GlossaryWindow.InvalidLines(lines) == "dòng 3, 5"
            && GlossaryWindow.InvalidLines([1, 2, 3, 4, 5, 6, 7]) == "dòng 1, 2, 3, 4, 5 và 2 dòng khác",
            "Glossary: the editor names the lines it will skip, counting blank and comment lines");
        string saved = Glossary.FilePath;
        Glossary.FilePath = Path.Combine(root, "glossary.txt");
        try
        {
            check(Glossary.Terms.Count == 0 && Glossary.Fingerprint == "" && Glossary.Request is null && Glossary.ReadText() == Glossary.Example,
                "Glossary: no file means no terms, and the editor starts from the example");
            Glossary.Save("API = giao diện lập trình\n");
            string first = Glossary.Fingerprint;
            check(Glossary.Request is [[ "API", "giao diện lập trình" ]] && first.Length == 16, "Glossary: saved terms go with each translation request");
            Glossary.Save("API = API\n");
            check(Glossary.Fingerprint != first, "Glossary: an edit changes the fingerprint, so cached translations made under the old list are not reused");
        }
        finally { Glossary.FilePath = saved; }
    }

    static async Task CacheChecks(Action<bool, string> check, string root)
    {
        string saved = TranslationCache.FilePath, savedGlossary = Glossary.FilePath;
        TranslationCache.FilePath = Path.Combine(root, "cache.jsonl");
        Glossary.FilePath = Path.Combine(root, "cache-glossary.txt");
        try
        {
            int calls = 0;
            var translate = TranslationCache.Wrap("test", (cue, _) => { calls++; return Task.FromResult("VI " + cue.English); });
            var cue = new SubtitleCue("x", 1, 2, "Hello  there.", "en");
            string a = await translate(cue, CancellationToken.None), b = await translate(cue with { Id = "y", Start = 9 }, CancellationToken.None);
            check(a == "VI Hello  there." && b == a && calls == 1, "Translation cache: the same sentence (any id or time) is translated once");
            await translate(cue with { Language = "fr" }, CancellationToken.None);
            await TranslationCache.Wrap("other", (c, _) => { calls++; return Task.FromResult("x"); })(cue, CancellationToken.None);
            check(calls == 3, "Translation cache: another source language or engine is a different entry");
            Glossary.Save("there = đó\n");
            await translate(cue, CancellationToken.None);
            check(calls == 4, "Translation cache: a glossary edit makes the sentence translate again");
            // A new run reads the file: the cache survives restarts, and a torn line is skipped.
            File.AppendAllText(TranslationCache.FilePath, "{\"K\":\"broken");
            TranslationCache.FilePath = Path.Combine(root, "elsewhere.jsonl");
            TranslationCache.FilePath = Path.Combine(root, "cache.jsonl");
            await translate(cue, CancellationToken.None);
            check(calls == 4, "Translation cache: entries are read back from disk after a restart, past a torn last line");
            // The next entry starts on its own line, so it survives the following restart too.
            await translate(new SubtitleCue("z", 1, 2, "After the crash."), CancellationToken.None);
            TranslationCache.FilePath = Path.Combine(root, "elsewhere.jsonl");
            TranslationCache.FilePath = Path.Combine(root, "cache.jsonl");
            await translate(new SubtitleCue("z", 1, 2, "After the crash."), CancellationToken.None);
            check(calls == 5, "Translation cache: an entry written after a torn line is not lost with it");
            TranslationCache.Put("k", "");
            check(!TranslationCache.TryGet("k", out _), "Translation cache: an empty translation is never kept");
            int kept = TranslationCache.Count;
            TranslationCache.Clear();
            check(kept >= 4 && TranslationCache.Count == 0, "Translation cache: the count shown beside the clear button, and zero after");
            await translate(cue, CancellationToken.None);
            check(calls == 6, "Translation cache: clearing forgets everything");
        }
        finally { TranslationCache.FilePath = saved; Glossary.FilePath = savedGlossary; }
    }

    static async Task DubChecks(Action<bool, string> check, string root)
    {
        string video = Path.Combine(root, "Bài giảng 1.mp4");
        File.WriteAllBytes(video, [0]);
        SubtitleCue[] cues = [new("srt-0", 1, 2.5, "One."), new("srt-1", 3, 4, "Two."), new("srt-2", 65.25, 70, "Three.")];
        var backend = new CountingBackend();
        var reports = new ConcurrentQueue<(int, int)>();
        using (var stop = new CancellationTokenSource())
        {
            backend.AfterPrepare = n => { if (n == 2) stop.Cancel(); };
            bool stopped = false;
            try { await DubLibrary.SaveAsync(video, cues, backend, "piper", "en", new SyncProgress<(int, int)>(reports.Enqueue), stop.Token); }
            catch (OperationCanceledException) { stopped = true; }
            check(stopped && DubLibrary.Find(video) is null, "Saved dub: a stopped save is not offered for playback");
        }
        // Resume: only the third sentence is left (the second was made before the stop took effect).
        backend.AfterPrepare = null;
        int before = backend.Prepared;
        var dub = await DubLibrary.SaveAsync(video, cues, backend, "piper", "en", new SyncProgress<(int, int)>(reports.Enqueue), CancellationToken.None);
        check(before == 2 && dub.Cues.Count == 3 && dub.Complete && backend.Prepared == 3,
            "Saved dub: saving again after a stop resumes, making only the sentences not yet written");
        var found = DubLibrary.Find(video);
        check(found is not null && found.Source == DubLibrary.Fingerprint(cues) && found.Cues[2].Vietnamese == "VI Three."
            && Directory.Exists(DubLibrary.FolderFor(video)) && DubLibrary.FolderFor(video).EndsWith("Bài giảng 1.mp4.lcvn-dub") && found.Srt == "Bài giảng 1.vi.srt",
            "Saved dub: found beside the video and tied to the subtitles it was made from");
        string srt = File.ReadAllText(DubLibrary.SrtFor(video));
        check(srt.StartsWith("1\r\n00:00:01,000 --> 00:00:02,500\r\nVI One.") && srt.Contains("3\r\n00:01:05,250 --> 00:01:10,000\r\nVI Three."),
            "Saved dub: a Vietnamese SRT is written beside the video for other players");
        var replay = new SavedDubPreparation(DubLibrary.FolderFor(video), found!);
        var prepared = await replay.PrepareAsync(DubLibrary.Cues(found!)[1], CancellationToken.None);
        check(prepared.Vietnamese == "VI Two." && Encoding.UTF8.GetString(prepared.Audio) == "audio:VI Two.",
            "Saved dub: playback reads each sentence's Vietnamese and voice from disk, with no model");
        bool foreign = false;
        try { await replay.PrepareAsync(new("other", 1, 2, "x"), CancellationToken.None); } catch (UserMessageException) { foreign = true; }
        check(foreign, "Saved dub: a sentence it does not hold is an explained error");
        check(DubLibrary.Fingerprint([.. cues.Take(2), cues[2] with { English = "Three!" }]) != found!.Source,
            "Saved dub: edited subtitles no longer match it");
        // Saving again with nothing changed reuses every sentence and may replace its own SRT.
        int beforeAgain = backend.Prepared;
        var again = await DubLibrary.SaveAsync(video, cues, backend, "piper", "en", new SyncProgress<(int, int)>(_ => { }), CancellationToken.None);
        check(backend.Prepared == beforeAgain && again.Srt == "Bài giảng 1.vi.srt", "Saved dub: saving again unchanged makes nothing new and keeps writing its own SRT");
        // A corrected source language or glossary means every sentence is made again.
        await DubLibrary.SaveAsync(video, cues, backend, "piper", "fr", new SyncProgress<(int, int)>(_ => { }), CancellationToken.None);
        check(backend.Prepared == beforeAgain + 3, "Saved dub: another source language makes every sentence again");
        // An SRT edited by hand since the dub wrote it is never replaced.
        File.WriteAllText(DubLibrary.SrtFor(video), "1\r\n00:00:01,000 --> 00:00:02,000\r\nBản tôi tự sửa.\r\n");
        var kept = await DubLibrary.SaveAsync(video, cues, backend, "piper", "fr", new SyncProgress<(int, int)>(_ => { }), CancellationToken.None);
        check(File.ReadAllText(DubLibrary.SrtFor(video)).Contains("Bản tôi tự sửa.") && kept.Srt == "Bài giảng 1.mp4.vi.srt"
            && File.Exists(Path.Combine(root, "Bài giảng 1.mp4.vi.srt")), "Saved dub: a Vietnamese SRT edited by hand is kept; the new one goes beside it");
        // Another video with the same name stem keeps its own dub.
        string twin = Path.Combine(root, "Bài giảng 1.mkv");
        File.WriteAllBytes(twin, [0]);
        check(DubLibrary.Find(twin) is null && DubLibrary.FolderFor(twin) != DubLibrary.FolderFor(video), "Saved dub: lesson.mkv does not inherit lesson.mp4's dub");
        found = DubLibrary.Find(video);
        File.Delete(Path.Combine(DubLibrary.FolderFor(video), found!.Cues[0].File));
        check(DubLibrary.Find(video) is null, "Saved dub: a missing audio file means it is not offered");
        // A manifest must not reach outside its folder.
        string manifest = Path.Combine(DubLibrary.FolderFor(video), "manifest.json");
        File.WriteAllText(manifest, File.ReadAllText(manifest).Replace("\"00002.wav\"", "\"..\\\\..\\\\secret.wav\""));
        check(DubLibrary.Find(video) is null, "Saved dub: a manifest pointing outside its folder is refused");
        // Deleting removes the voices and manifest only: the SRTs, and a file someone else put in the folder, stay.
        string folder = DubLibrary.FolderFor(video), note = Path.Combine(folder, "ghi chú.txt");
        File.WriteAllText(note, "của tôi");
        check(DubLibrary.Delete(video) && !Directory.EnumerateFiles(folder, "*.wav").Any() && !File.Exists(Path.Combine(folder, "manifest.json"))
            && File.Exists(note) && File.Exists(DubLibrary.SrtFor(video)) && File.Exists(video),
            "Saved dub: deleting removes its voices but keeps the video, the SRTs and other files");
        File.Delete(note);
        check(DubLibrary.Delete(video) && !Directory.Exists(folder) && !DubLibrary.Delete(video),
            "Saved dub: an emptied folder goes too, and deleting again is a no-op");
        // Time left: nothing until enough is done, then from this run's own pace (a resumed run starts part way).
        check(VideoWindow.Eta.Remaining(TimeSpan.FromSeconds(3), 0, .5) == "" && VideoWindow.Eta.Remaining(TimeSpan.FromMinutes(1), .5, .51) == ""
            && VideoWindow.Eta.Remaining(TimeSpan.FromSeconds(30), 0, .75) == " • còn dưới 1 phút"
            && VideoWindow.Eta.Remaining(TimeSpan.FromMinutes(2), .5, .6) == " • còn khoảng 8 phút"
            && VideoWindow.Eta.Remaining(TimeSpan.FromMinutes(10), 0, .05).StartsWith(" • còn khoảng 3")
            && VideoWindow.Eta.Remaining(TimeSpan.FromMinutes(10), 0, 1) == "",
            "Saving: the time left is estimated from this run's pace and only once there is enough to go on");
        var clock = TimeSpan.Zero;
        var eta = new VideoWindow.Eta(() => clock);
        string first = eta.Text(.4); clock = TimeSpan.FromMinutes(1);
        check(first == "" && eta.Text(.5) == " • còn khoảng 5 phút", "Saving: a resumed save measures from where this run began, not from zero");
    }

    static void DialogueChecks(Action<bool, string> check)
    {
        SubtitleCue[] lines = [new("a", 0, 1, "Hello."), new("b", 1, 2, "- Who are you?"), new("c", 2, 3, "- A friend."),
            new("d", 3, 4, "Of yours."), new("e", 4, 5, ">> Really?"), new("f", 5, 6, "-5 degrees today.")];
        var who = DialogueTurns.Assign(lines);
        check(who["a"] == 0 && who["b"] == 0 && who["c"] == 1 && who["d"] == 1 && who["e"] == 0 && who["f"] == 0,
            "Dialogue: each turn marker (- or >>) hands the line to the other speaker; a minus sign is not a turn");
        var cues = YouTubeTrack.ToCues([new(0, 1, "so we start"), new(1, 2, ">> wait what"), new(2, 3, "is that")], "t");
        check(cues.Count == 2 && cues[1].English.StartsWith(">>"), "Dialogue: a new speaker in the caption track starts a new sentence");
    }

    static async Task DialogueVoiceChecks(Action<bool, string> check)
    {
        // The second speaker's lines are made with the other voice; when the first voice changes,
        // lines far enough ahead are made again with their speaker's new voice.
        string first = VieNeuReadbackAudio.DefaultVoice;
        SubtitleCue[] lines = [new("a", 1, 2, "One."), new("b", 8, 9, "- Two."), new("c", 12, 13, "- Three.")];
        var turns = DialogueTurns.Assign(lines);
        string Other(string v) => v == VieNeuReadbackAudio.FemaleVoice ? VieNeuReadbackAudio.DefaultVoice : VieNeuReadbackAudio.FemaleVoice;
        string For(SubtitleCue cue) => turns[cue.Id] == 0 ? first : Other(first);
        var made = new ConcurrentQueue<(string Id, string Voice)>();
        var backend = new BrowserTrackPreparation((cue, _) => Task.FromResult("VI " + cue.English), new FakeAudio(made), () => first, For);
        await using var engine = new VideoDubEngine(backend) { CurrentVoice = () => first, CueVoice = For };
        engine.Load(lines);
        for (int i = 0; i < 200 && engine.ReadyCount < 3; i++) { engine.Tick(0, false, 1); await Task.Delay(10); }
        var voices = made.ToDictionary(x => x.Id, x => x.Voice);
        check(voices["a"] == VieNeuReadbackAudio.DefaultVoice && voices["b"] == VieNeuReadbackAudio.DefaultVoice && voices["c"] == VieNeuReadbackAudio.FemaleVoice,
            "Dialogue: two speakers are read with two different voices");
        first = VieNeuReadbackAudio.FemaleVoice;
        for (int i = 0; i < 200 && engine.Revoiced < 2; i++) { engine.Tick(1.5, false, 1); await Task.Delay(10); }
        var last = made.GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.Last().Voice);
        check(engine.Revoiced == 2 && last["b"] == VieNeuReadbackAudio.FemaleVoice && last["c"] == VieNeuReadbackAudio.DefaultVoice && made.Count(x => x.Id == "a") == 1,
            "Dialogue: after the first speaker's voice changes, each later line is made again with its own speaker's voice");
    }

    static void NotebookChecks(Action<bool, string> check, string root)
    {
        string saved = Notebook.FilePath;
        Notebook.FilePath = Path.Combine(root, "notebook.tsv");
        try
        {
            int changed = 0;
            Action count = () => changed++;
            Notebook.Changed += count;
            check(Notebook.Add("Break a\tleg!", "Chúc\nmay mắn!", "YouTube") && !Notebook.Add("break a leg!", "x", "y") && Notebook.Add("Hello.", "Xin chào.", ""),
                "Notebook: a sentence is saved once, whatever its case");
            var entries = Notebook.Read();
            check(entries.Count == 2 && entries[0].English == "Break a leg!" && entries[0].Vietnamese == "Chúc may mắn!" && entries[0].Saved != default && changed == 2,
                "Notebook: tabs and line breaks never split a card");
            string anki = Notebook.ToAnki(entries);
            check(anki == "#separator:tab\n#html:false\nBreak a leg!\tChúc may mắn! — YouTube\nHello.\tXin chào.\n",
                "Notebook: the Anki export is front (original) and back (Vietnamese, source)");
            Notebook.Write(entries.Skip(1));
            check(Notebook.Read() is [{ English: "Hello." }], "Notebook: removing a sentence keeps the rest");
            NotebookEntry[] many = [new("Machine learning is fun.", "Học máy rất vui.", "YouTube", default), new("Good morning.", "Chào buổi sáng.", "", default),
                new("A dictionary.", "Một cuốn từ điển.", "bài 3", default)];
            check(Notebook.Filter(many, "") .Count() == 3 && Notebook.Filter(many, "HOC MAY").Single() == many[0]
                && Notebook.Filter(many, "tu dien").Single() == many[2] && Notebook.Filter(many, "từ điển").Single() == many[2]
                && Notebook.Filter(many, "youtube").Single() == many[0] && !Notebook.Filter(many, "xyz").Any(),
                "Notebook: search ignores case and Vietnamese accents (đ too) and looks in both languages and the source");
            Notebook.Changed -= count;
        }
        finally { Notebook.FilePath = saved; }
        var transcript = HistoryActions.Transcript([new("Second.", "Thứ hai.", "00:05"), new("First.", "Thứ nhất.", "00:01")], "Biên bản");
        check(transcript.IndexOf("First.") < transcript.IndexOf("Second.") && transcript.Contains("[00:01]\r\nFirst.\r\nThứ nhất."),
            "Transcript: the session is written oldest first with time, original and Vietnamese");
    }

    static void TranscriberChecks(Action<bool, string> check)
    {
        check(VideoTranscriber.Clean(" [BLANK_AUDIO] ") == "" && VideoTranscriber.Clean("(music) Hello   there ♪") == "Hello there",
            "Made subtitles: Whisper's silence and sound marks are not sentences");
        var srt = VideoTranscriber.ToSrt([new("a", 0.5, 2, "Hi."), new("b", 3661.2, 3662, "Bye.")]);
        var back = TimedSubtitles.ParseSrt(srt);
        check(back.Count == 2 && back[1].Start == 3661.2 && back[1].English == "Bye.", "Made subtitles: the SRT written is read back with the same timings");
        check(VideoTranscriber.SrtPathFor(@"C:\v\clip.mp4").EndsWith(@"\v\clip.srt"), "Made subtitles: saved with the video's name so the next open finds them");
    }

    sealed class CountingBackend : IVideoPreparation
    {
        public int Prepared;
        public Action<int>? AfterPrepare;
        public Task<PreparedCue> PrepareAsync(SubtitleCue cue, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            int n = Interlocked.Increment(ref Prepared);
            AfterPrepare?.Invoke(n);
            return Task.FromResult(new PreparedCue(cue, "VI " + cue.English, Encoding.UTF8.GetBytes("audio:VI " + cue.English)));
        }
        public Task PlayAsync(byte[] audio, CancellationToken token) => Task.CompletedTask;
    }

    sealed class FakeAudio(ConcurrentQueue<(string Id, string Voice)> made) : IReadbackAudio
    {
        public Task<byte[]> SynthesizeAsync(string text, string voice, CancellationToken token)
        {
            made.Enqueue((text.Replace("VI ", "").Replace("- ", "") switch { "One." => "a", "Two." => "b", _ => "c" }, voice));
            return Task.FromResult(Encoding.UTF8.GetBytes(text));
        }
        public Task PlayAsync(byte[] audio, CancellationToken token) => Task.CompletedTask;
    }

    sealed class SyncProgress<T>(Action<T> report) : IProgress<T> { public void Report(T value) => report(value); }
}

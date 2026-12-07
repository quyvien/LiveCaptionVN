using System.Diagnostics;
using System.IO;
using LiveCaptionVN;

// Real models, no playback: Whisper makes subtitles for a media file, then NLLB + Piper save its dub
// with a glossary term applied. Run: --library-smoke <media file>. Writes only into a temp copy's folder.
internal static class LibrarySmoke
{
    public static async Task RunAsync(string media)
    {
        var models = LocalModels.Discover(); models.Validate();
        string folder = Path.Combine(Path.GetTempPath(), "LiveCaptionVN-library-smoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string video = Path.Combine(folder, Path.GetFileName(media));
        File.Copy(media, video);
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        var watch = Stopwatch.StartNew();
        var cues = await VideoTranscriber.TranscribeAsync(video, models, "en", new Progress<double>(), timeout.Token);
        Console.WriteLine($"PASS made subtitles: {cues.Count} sentences in {watch.Elapsed.TotalSeconds:0.0}s");
        foreach (var cue in cues) Console.WriteLine($"  {cue.Start,6:0.00}-{cue.End,6:0.00}  {cue.English}");
        File.WriteAllText(VideoTranscriber.SrtPathFor(video), VideoTranscriber.ToSrt(cues));
        var reread = TimedSubtitles.ParseSrt(File.ReadAllText(VideoTranscriber.SrtPathFor(video)));
        if (reread.Count != cues.Count) throw new Exception("SRT round trip lost sentences");

        Glossary.Save("country = tổ quốc\n");
        await using var worker = new LocalWorker(models);
        await worker.StartAsync(timeout.Token);
        watch.Restart();
        var dub = await DubLibrary.SaveAsync(video, reread, new LocalVideoPreparation(worker), "piper", "en", new Progress<(int, int)>(), timeout.Token);
        Console.WriteLine($"PASS saved dub: {dub.Cues.Count} sentences in {watch.Elapsed.TotalSeconds:0.0}s → {DubLibrary.FolderFor(video)}");
        foreach (var cue in dub.Cues) Console.WriteLine($"  {cue.Vietnamese}");
        if (DubLibrary.Find(video) is null) throw new Exception("Saved dub not found after saving");
        bool glossed = dub.Cues.Any(cue => cue.English.Contains("country", StringComparison.OrdinalIgnoreCase));
        if (glossed && !dub.Cues.Any(cue => cue.Vietnamese.Contains("tổ quốc", StringComparison.OrdinalIgnoreCase)))
            throw new Exception("Glossary term 'country' did not come out as 'tổ quốc'");
        Console.WriteLine(glossed ? "PASS glossary: 'country' came out as 'tổ quốc'" : "SKIP glossary: no sentence says 'country'");
        // A second run on the same subtitles is served from disk: no model needed.
        var replay = new SavedDubPreparation(DubLibrary.FolderFor(video), DubLibrary.Find(video)!);
        var first = await replay.PrepareAsync(DubLibrary.Cues(dub)[0], timeout.Token);
        Console.WriteLine($"PASS replay from disk: {first.Audio.Length} bytes for \"{first.Vietnamese}\"");
        Console.WriteLine("Folder: " + folder);
    }
}

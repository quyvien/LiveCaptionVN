using System.Diagnostics;
using LiveCaptionVN;

// Real models: the YouTube backend translates a caption track ahead in batches, then again from its cache.
// Run: --youtube-translate-smoke. Uses a temporary translation cache; prints the translator and timings.
internal static class YouTubeTranslateSmoke
{
    // YouTube-style captions: auto captions are lower case with little punctuation.
    static readonly string[] Sentences =
    [
        "so today we're going to look at how the api actually works under the hood",
        "if you haven't subscribed yet make sure you hit that subscribe button",
        "the battery lasts about two days with normal use",
        "now let's add the garlic and cook it for about 30 seconds",
        "what i love about this recipe is how simple it is",
        "John Smith used Codex and Claude to review 25 changes.",
        "The meeting starts at 09:30 and costs about $1,200 per team.",
        "she moved to Tokyo in 2019 to study Japanese",
        "Thanks so much for watching, and I'll see you in the next video.",
        "you can find the link to the full code in the description below",
        "we're going to break this down step by step so don't worry if it looks complicated",
        "the reason this matters is that most bugs come from unclear requirements",
        "Please listen carefully to each sentence.",
        "I think the main problem is that nobody really reads the documentation.",
        "a lot of people ask me how i stay motivated when i work from home",
        "okay so let's jump right into it",
    ];

    public static async Task RunAsync()
    {
        await using var backend = new YouTubeLocalBackend(LocalModels.Discover());
        Console.WriteLine("English captions go to " + backend.EnglishTranslator);
        var watch = Stopwatch.StartNew();
        await backend.WarmUpAsync(reading: false);
        Console.WriteLine($"Model loaded in {watch.Elapsed.TotalSeconds:0.0}s");
        var cues = Sentences.Select((text, i) => new SubtitleCue($"yt-smoke-{i}", i * 4, i * 4 + 3, text, "en")).ToArray();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        watch.Restart();
        var results = new List<string>();
        foreach (var chunk in cues.Chunk(YouTubeLocalBackend.BatchSize))
            results.AddRange(await backend.TranslateManyAsync(chunk, timeout.Token));
        double batched = watch.Elapsed.TotalSeconds;
        if (results.Count != cues.Length || results.Any(string.IsNullOrWhiteSpace)) throw new Exception("A sentence came back empty.");
        Console.WriteLine($"PASS batches of {YouTubeLocalBackend.BatchSize}: {cues.Length} sentences in {batched:0.00}s ({1000 * batched / cues.Length:0} ms each)");
        watch.Restart();
        var again = await backend.TranslateManyAsync(cues, timeout.Token);
        Console.WriteLine($"PASS from the cache: {cues.Length} sentences in {watch.Elapsed.TotalMilliseconds:0} ms");
        if (!again.SequenceEqual(results)) throw new Exception("The cache gave other translations.");
        var fresh = new SubtitleCue("yt-smoke-x", 99, 100, "the trick is to keep the pan hot and not move the steak too much", "en");
        watch.Restart();
        string single = await backend.TranslateAsync(fresh, timeout.Token);
        Console.WriteLine($"PASS one live sentence in {watch.Elapsed.TotalMilliseconds:0} ms");
        foreach (var (cue, vietnamese) in cues.Zip(results)) Console.WriteLine($"  {cue.English}\n    → {vietnamese}");
        Console.WriteLine($"  {fresh.English}\n    → {single}");
        string[] mustKeep = ["John Smith", "Codex", "Claude", "25", "Tokyo", "2019"];
        string all = string.Join("\n", results);
        if (mustKeep.FirstOrDefault(name => !all.Contains(name)) is { } lost) throw new Exception("Lost in translation: " + lost);
        if (results.Any(text => text.Contains("unit") || text.Contains("I'll"))) throw new Exception("A garbled sentence came back.");
        Console.WriteLine("PASS names and numbers kept, no garbled sentence");
    }
}

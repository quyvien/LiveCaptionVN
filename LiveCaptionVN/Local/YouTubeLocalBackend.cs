namespace LiveCaptionVN;

internal sealed class YouTubeLocalBackend : ITempoReadbackAudio, IBatchTranslation, IAsyncDisposable
{
    // One worker pass; a caption track is translated ahead in batches of this size.
    internal const int BatchSize = 8;
    private readonly LocalModels models;
    private readonly VieNeuReadbackAudio speech;
    private readonly CancellationTokenSource lifetime = new();
    // NLLB-200 (from the live pack) translates YouTube's English far better than OPUS-MT: measured on 32
    // YouTube-style sentences it got nearly all right where OPUS-MT garbled about half ("garlic" -> "nấm").
    // OPUS-MT stays for a computer with only the YouTube pack; other languages always need NLLB.
    private readonly bool nllbForEnglish;
    private readonly object start = new();
    private LocalWorker? opus, nllb;
    // One cloned voice per video for this backend's lifetime ("Giọng người nói").
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> speakerVoices = new();
    private Task? opusReady, nllbReady;

    public YouTubeLocalBackend(LocalModels models)
    {
        this.models = models;
        speech = new VieNeuReadbackAudio(models);
        nllbForEnglish = models.HasLivePack;
    }

    /// <summary>What translates English captions, for the status line.</summary>
    public string EnglishTranslator => nllbForEnglish ? "NLLB-200" : "OPUS-MT";
    public bool UsesNllbForEnglish => nllbForEnglish;

    public async Task WarmUpAsync(bool reading)
    {
        var ready = EnglishWorker(out _);
        await Task.WhenAll(ready, reading ? speech.WarmUpAsync() : Task.CompletedTask).ConfigureAwait(false);
    }

    public async Task<string> TranslateAsync(SubtitleCue cue, CancellationToken token)
    {
        string engine = Engine(cue);
        string key = TranslationCache.Key(engine, cue);
        if (TranslationCache.TryGet(key, out var known)) { Diagnostics.Mark("translation_cache_hit", cue.Id); return known; }
        var (worker, source) = await WorkerAsync(cue, token).ConfigureAwait(false);
        using var response = await worker.RequestAsync("translate", cue.English, token, source: source).ConfigureAwait(false);
        string text = response.RootElement.GetProperty("text").GetString() is { Length: > 0 } value
            ? value : throw new UserMessageException($"{Name(engine)} trả về bản dịch trống.");
        TranslationCache.Put(key, text);
        return text;
    }

    /// <summary>Known sentences come from the cache; the rest go to the model in passes of up to
    /// <see cref="BatchSize"/>, one pass per translator and source language.</summary>
    public async Task<IReadOnlyList<string>> TranslateManyAsync(IReadOnlyList<SubtitleCue> cues, CancellationToken token)
    {
        var results = new string[cues.Count];
        var missing = new List<(int Index, string Key, string Engine, string? Source)>();
        for (int i = 0; i < cues.Count; i++)
        {
            string engine = Engine(cues[i]), key = TranslationCache.Key(engine, cues[i]);
            if (TranslationCache.TryGet(key, out var known)) { results[i] = known; Diagnostics.Mark("translation_cache_hit", cues[i].Id); }
            else missing.Add((i, key, engine, Source(cues[i])));
        }
        foreach (var group in missing.GroupBy(item => (item.Engine, item.Source)))
            foreach (var chunk in group.Chunk(BatchSize))
            {
                var (worker, source) = await WorkerAsync(cues[chunk[0].Index], token).ConfigureAwait(false);
                var texts = await worker.TranslateBatchAsync(chunk.Select(item => cues[item.Index].English).ToArray(), token, source).ConfigureAwait(false);
                for (int i = 0; i < chunk.Length; i++)
                {
                    results[chunk[i].Index] = texts[i];
                    TranslationCache.Put(chunk[i].Key, texts[i]);
                }
            }
        return results;
    }

    // The cache keeps each translator's sentences apart: switching to NLLB does not replay OPUS-MT's.
    private string Engine(SubtitleCue cue) => SourceLanguages.Resolve(cue.Language, cue.English).IsEnglish && !nllbForEnglish ? "opus" : "nllb";
    private static string Name(string engine) => engine == "opus" ? "OPUS-MT" : "NLLB-200";
    // NLLB's code for the caption's language; null for OPUS-MT, which only reads English.
    private string? Source(SubtitleCue cue)
    {
        var language = SourceLanguages.Resolve(cue.Language, cue.English);
        return language.IsEnglish && !nllbForEnglish ? null : language.Nllb;
    }

    private async Task<(LocalWorker Worker, string? Source)> WorkerAsync(SubtitleCue cue, CancellationToken token)
    {
        var language = SourceLanguages.Resolve(cue.Language, cue.English);
        LocalWorker worker;
        Task ready;
        if (language.IsEnglish) ready = EnglishWorker(out worker);
        else
        {
            if (!models.HasLivePack)
                throw new UserMessageException($"Dịch phụ đề {language.Phrase} trên máy cần mô hình NLLB-200 của gói Nghe trực tiếp. Mở trang Nghe trực tiếp và bấm “Tải và cài đặt”.");
            ready = Nllb(out worker);
        }
        await ready.WaitAsync(token).ConfigureAwait(false);
        return (worker, Source(cue));
    }

    private Task EnglishWorker(out LocalWorker worker) => nllbForEnglish ? Nllb(out worker) : Opus(out worker);
    private Task Opus(out LocalWorker worker)
    {
        lock (start) // The look-ahead and the window may ask at once: one worker each.
        {
            worker = opus ??= new LocalWorker(models, "translate");
            return opusReady ??= worker.StartAsync(lifetime.Token);
        }
    }
    private Task Nllb(out LocalWorker worker)
    {
        lock (start)
        {
            worker = nllb ??= new LocalWorker(models, LocalWorkerMode.LiveTranslation);
            return nllbReady ??= worker.StartAsync(lifetime.Token);
        }
    }

    public bool HasSpeakerVoice => models.HasSpeakerVoice;
    private int speakerWarm;
    // Once "Giọng người nói" is chosen: load the cloning models while the extension collects the sample,
    // so the enrolment that follows takes seconds instead of holding up reading for 7–16 s.
    public void WarmSpeakerVoice()
    {
        if (!models.HasSpeakerVoice || Interlocked.Exchange(ref speakerWarm, 1) == 1) return;
        _ = speech.WarmSpeakerAsync(CancellationToken.None).ContinueWith(task =>
        {
            if (task.IsFaulted) { Diagnostics.Mark("speaker_voice_warm_failed", detail: new { task.Exception!.GetBaseException().Message }); Interlocked.Exchange(ref speakerWarm, 0); }
        }, TaskScheduler.Default);
    }
    public bool KnowsVoice(string voice) => speech.Knows(voice);

    /// <summary>The voice cloned for a video, if this backend made one and its worker still knows it.</summary>
    public string? SpeakerVoiceFor(string videoId)
    {
        if (!speakerVoices.TryGetValue(videoId, out var name)) return null;
        if (speech.Knows(name)) return name;
        speakerVoices.TryRemove(videoId, out _);
        return null;
    }

    public async Task<string> EnrollSpeakerAsync(string videoId, byte[] pcm16, int sampleRate, CancellationToken token)
    {
        if (SpeakerVoiceFor(videoId) is { } known) return known;
        if (!models.HasSpeakerVoice)
            throw new UserMessageException("Giọng người nói cần thêm khoảng 71 MB mô hình. Mở trang YouTube & web và bấm “Tải và cài đặt”.");
        string name = await speech.EnrollAsync(pcm16, sampleRate, token).ConfigureAwait(false);
        speakerVoices[videoId] = name;
        return name;
    }

    public Task<byte[]> SynthesizeAsync(string text, string voice, CancellationToken token)
        => speech.SynthesizeAsync(text, voice, token);

    public Task PlayAsync(byte[] audio, CancellationToken token) => speech.PlayAsync(audio, token);
    public Task PlayAsync(byte[] audio, double tempo, CancellationToken token) => speech.PlayAsync(audio, tempo, token);

    public void Abort() { lifetime.Cancel(); opus?.Abort(); nllb?.Abort(); speech.Abort(); }

    public async ValueTask DisposeAsync()
    {
        Abort();
        foreach (var ready in new[] { opusReady, nllbReady })
            if (ready is not null)
                try { await ready.ConfigureAwait(false); } catch { /* Startup errors are reported to the caller. */ }
        if (opus is not null) await opus.DisposeAsync();
        if (nllb is not null) await nllb.DisposeAsync();
        await speech.DisposeAsync();
        lifetime.Dispose();
    }
}

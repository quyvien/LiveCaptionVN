using System.Buffers.Binary;
using System.IO;
using System.Collections.Concurrent;
using LiveCaptionVN;
using NAudio.Wave;

// Checks never read or change the language the user saved in the app; they start from the default (English).
SourceLanguages.SettingPath = Path.Combine(Path.GetTempPath(), "LiveCaptionVN-checks-language-" + Environment.ProcessId + ".txt");
// Nor the glossary, translation cache or notebook: each check run starts empty.
var checkData = Path.Combine(Path.GetTempPath(), "LiveCaptionVN-checks-" + Environment.ProcessId);
Glossary.FilePath = Path.Combine(checkData, "glossary.txt");
TranslationCache.FilePath = Path.Combine(checkData, "translation-cache.jsonl");
Notebook.FilePath = Path.Combine(checkData, "notebook.tsv");

if (args.Length >= 2 && args[0] == "--speaker-voice-smoke")
{
    await SpeakerVoiceSmoke.RunAsync(args[1]);
    return;
}

if (args.Contains("--youtube-translate-smoke"))
{
    await YouTubeTranslateSmoke.RunAsync();
    return;
}

if (args.Contains("--browser-ui-smoke") || args.Contains("--browser-ui-local"))
{
    BrowserUiSmoke.Run(args.Contains("--browser-ui-local"));
    return;
}

if (args.Length >= 2 && args[0] == "--video-ui-smoke")
{
    VideoUiSmoke.Run(args[1]);
    return;
}

if (args.Length >= 3 && args[0] == "--library-ui")
{
    LibraryUiSmoke.Run(args[1], args[2]);
    return;
}

if (args.Length >= 2 && args[0] == "--library-smoke")
{
    Glossary.FilePath = Path.Combine(Path.GetTempPath(), "LiveCaptionVN-smoke-glossary-" + Environment.ProcessId + ".txt");
    await LibrarySmoke.RunAsync(args[1]);
    return;
}

if (args.Length >= 2 && args[0] == "--video-smoke")
{
    await VideoSmoke.RunAsync(args[1]);
    return;
}

if (args.Length >= 2 && args[0] == "--local-smoke")
{
    await LocalSmoke.RunAsync(args[1], args.Contains("--play"));
    return;
}

if (args.Contains("--probe-isolation"))
{
    if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 20348))
    {
        Console.WriteLine("UNAVAILABLE: Windows build 20348 or later is required.");
        Environment.ExitCode = 1; return;
    }
    // Activation only: never call StartRecording, emit sound, or contact Azure.
    try
    {
        var activation = new WasapiRecorderBuilder()
            .WithProcessLoopback((uint)Environment.ProcessId, NAudio.CoreAudioApi.ProcessLoopbackMode.ExcludeTargetProcessTree)
            .WithFormat(new WaveFormat(48000, 16, 2)).BuildAsync();
        await using var recorder = await activation.WaitAsync(TimeSpan.FromSeconds(10));
        Console.WriteLine("PASS: Windows activated process loopback excluding this process tree. Capture was NOT started. Actual video/TTS exclusion remains unverified.");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"UNAVAILABLE: process loopback activation failed (0x{ex.HResult:X8}). No capture or playback was started.");
        Environment.ExitCode = 1;
    }
    return;
}

int passed = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new Exception("FAIL: " + name);
    Console.WriteLine("PASS: " + name); passed++;
}

var state = new CaptionState();
state.Reset();
state.Apply(new("a", "Hello", "Xin", false));
state.Apply(new("a", "Hello there", "Xin chao", false));
Check(state.History.Count == 0 && state.English == "Hello there", "Partials replace current text without history");
state.Apply(new("a", "Hello there.", "Xin chao.", true));
state.Apply(new("a", "Hello there.", "Xin chao.", true));
state.Apply(new("a", "Late partial", "Late partial", false));
Check(state.History.Count == 1 && state.English == "Hello there.", "Duplicate final and late partial ignored");
state.Apply(new("b", "Hello there.", "Xin chao.", true));
Check(state.History.Count == 2, "Repeated text in a different utterance retained");
for (int i = 0; i < 30; i++) state.Apply(new("id-" + i, "Sentence " + i, "Dich", true));
Check(state.History.Count == 32 && state.History[0].English == "Sentence 29", "All finalized captions retained independently of playback backlog");
state.Reset();
state.Apply(new("a", "New session", "Phien moi", true));
Check(state.History.Count == 1 && state.English == "New session", "Session reset clears previous IDs");
state.Apply(new("empty", " ", "", true));
Check(state.History.Count == 1, "Empty final does not create a history row");
state.Apply(new("no-translation", "English only.", "", true));
Check(state.Vietnamese.Contains("Không nhận được") && state.IsFinal, "Final without translation does not promise a pending result");

var activity = new AudioActivity();
Check(!activity.Observe(0, TimeSpan.Zero), "Initial silence is a waiting state, not an error");
Check(activity.Observe(0.1, TimeSpan.FromSeconds(1)), "Sound activates listening indicator");
Check(activity.Observe(0, TimeSpan.FromSeconds(1.5)), "Brief pause keeps listening indicator steady");
Check(!activity.Observe(0, TimeSpan.FromSeconds(2.1)), "Sustained silence returns to waiting");
activity.Reset();
Check(!activity.Observe(0, TimeSpan.Zero), "New session clears old audio activity");

var events = new ConcurrentQueue<CaptionUpdate>();
var mock = new MockSession();
async Task Until(Func<bool> condition)
{
    var deadline = System.Diagnostics.Stopwatch.StartNew();
    while (!condition())
    {
        if (deadline.Elapsed > TimeSpan.FromSeconds(8)) throw new TimeoutException("Mock event timeout");
        await Task.Delay(20);
    }
}
mock.Caption += events.Enqueue;
await mock.StartAsync();
bool duplicateRejected = false;
try { await mock.StartAsync(); }
catch (UserMessageException) { duplicateRejected = true; }
Check(duplicateRejected, "Duplicate mock start rejected without opening another worker");
await Until(() => events.Any(x => x.IsFinal));
await mock.StopAsync();
Check(events.Count(x => !x.IsFinal) == 2 && events.Count(x => x.IsFinal) == 1, "Mock emits partials then one final");
int stoppedCount = events.Count;
await Task.Delay(800);
Check(events.Count == stoppedCount, "No mock callbacks after Stop completes");
await mock.StopAsync();
events.Clear();
await mock.StartAsync();
await Until(() => !events.IsEmpty);
await mock.StopAsync();
Check(events.Count == 1 && !events.Single().IsFinal, "Mock restart and stop during partial");

string? savedKey = Environment.GetEnvironmentVariable("SPEECH_KEY");
string? savedRegion = Environment.GetEnvironmentVariable("SPEECH_REGION");
try
{
    Environment.SetEnvironmentVariable("SPEECH_KEY", null);
    Environment.SetEnvironmentVariable("SPEECH_REGION", null);
    var missing = new SystemAudioSession(true);
    bool rejected = false;
    try { await missing.StartAsync(); }
    catch (InvalidOperationException ex) { rejected = ex.Message.Contains("SPEECH_KEY"); }
    await missing.StopAsync(); await missing.StopAsync();
    Check(rejected, "Missing Azure configuration rejected before device opens; Stop is idempotent");
    Environment.SetEnvironmentVariable("SPEECH_KEY", "test-only-placeholder");
    Environment.SetEnvironmentVariable("SPEECH_REGION", "https://invalid.example");
    rejected = false;
    try { SystemAudioSession.ReadConfiguration(); }
    catch (InvalidOperationException) { rejected = true; }
    Check(rejected, "Region URL rejected locally; no cloud request");
}
finally
{
    Environment.SetEnvironmentVariable("SPEECH_KEY", savedKey);
    Environment.SetEnvironmentVariable("SPEECH_REGION", savedRegion);
}

foreach (var sourceFormat in new[] { WaveFormat.CreateIeeeFloatWaveFormat(48000, 2), new WaveFormat(44100, 16, 2), new WaveFormat(16000, 16, 1) })
{
    int frames = sourceFormat.SampleRate;
    var data = new byte[frames * sourceFormat.BlockAlign];
    for (int frame = 0; frame < frames; frame++)
    {
        double sample = 0.5 * Math.Sin(2 * Math.PI * 440 * frame / sourceFormat.SampleRate);
        for (int channel = 0; channel < sourceFormat.Channels; channel++)
        {
            int offset = frame * sourceFormat.BlockAlign + channel * sourceFormat.BitsPerSample / 8;
            if (sourceFormat.Encoding == WaveFormatEncoding.IeeeFloat) BitConverter.GetBytes((float)sample).CopyTo(data, offset);
            else BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(offset, 2), (short)(sample * 32767));
        }
    }
    using var source = new RawSourceWaveStream(new MemoryStream(data), sourceFormat);
    using var resampler = new MediaFoundationResampler(new RealtimeWaveProvider(source), new WaveFormat(16000, 16, 1));
    using var output = new MemoryStream();
    var chunk = new byte[640];
    int read;
    while ((read = resampler.Read(chunk)) > 0) output.Write(chunk, 0, read);
    byte[] result = output.ToArray();
    Check(Math.Abs(result.Length - 32000) < 200 && result.Length % 2 == 0,
        $"{sourceFormat}: 1 second -> ~32000 bytes PCM16 mono 16kHz ({result.Length})");
    Check(LoopbackAudio.Peak(result) is > 0.45 and < 0.55, "Converted synthetic tone preserves expected peak");
    int crossings = 0;
    for (int i = 2; i < result.Length; i += 2)
        if (BinaryPrimitives.ReadInt16LittleEndian(result.AsSpan(i - 2, 2)) <= 0 && BinaryPrimitives.ReadInt16LittleEndian(result.AsSpan(i, 2)) > 0) crossings++;
    Check(crossings is > 430 and < 450, "Converted tone preserves 440 Hz pitch");
}

var live = new BufferedWaveProvider(WaveFormat.CreateIeeeFloatWaveFormat(48000, 2)) { ReadFully = true };
using (var converter = new MediaFoundationResampler(new RealtimeWaveProvider(live), new WaveFormat(16000, 16, 1)))
{
    var output = new byte[640];
    for (int i = 0; i < 10; i++) converter.Read(output);
    Check(LoopbackAudio.Peak(output) == 0, "No incoming packets -> continuous digital silence");
    var tone = new byte[48000 / 5 * 8];
    for (int i = 0; i < tone.Length; i += 4) BitConverter.GetBytes(0.25f).CopyTo(tone, i);
    live.AddSamples(tone);
    converter.Read(output);
    converter.Read(output);
    Check(LoopbackAudio.Peak(output) > 0.2, "Live signal appears within 40ms, no one-second read-ahead");
    for (int i = 0; i < 15; i++) converter.Read(output);
    Check(LoopbackAudio.Peak(output) == 0, "Synthetic signal stops -> meter returns to silence");
}
await ReadbackChecks.RunAsync(Check);
await ConfigurationChecks.RunAsync(Check);
SetupChecks.Run(Check);
LanguageChecks.Run(Check);
await LibraryChecks.RunAsync(Check);
await UpdateChecks.RunAsync(Check);
await LocalChecks.RunAsync(Check);
await VideoChecks.RunAsync(Check);
await GoogleVideoChecks.RunAsync(Check);
int uiChecks = UiSmoke.Run();
Console.WriteLine($"All {passed} core checks and {uiChecks} WPF checks passed. Synthetic audio only; no WASAPI capture or Azure request performed.");

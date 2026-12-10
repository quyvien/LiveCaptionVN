using System.Net;
using System.IO;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LiveCaptionVN;

public sealed record BrowserCue(double Start, double End, string Text);
public sealed record BrowserLiveCue(long Id, string Text, double Observed, double? Start = null, double? End = null,
    long? Continues = null, double? ObservedAgeMs = null, string? Language = null); // Language: as seen when observed.
public sealed record BrowserSnapshot(string VideoId, double Position, bool Paused, double Rate, bool Seeking,
    BrowserCue[]? Captions = null, string? CaptionStatus = null, Guid SessionId = default, bool Started = false,
    bool Stopped = false, long Generation = 0, BrowserLiveCue[]? LiveCaptions = null, BrowserPitch[]? Pitch = null,
    string? CaptionLanguage = null); // BCP-47 tag of the captions when the player or caption file names it (e.g. "ja").
// The original speaker's pitch at a video position, measured by the extension from the tab's audio
// (voiced quarter-second frames only). Audio reaches the app only as the "Giọng người nói" sample (/voice-sample).
public sealed record BrowserPitch(double Position, double Hz);
// Pcm: base64 int16 mono audio of the speaker, at SampleRate (16 kHz).
public sealed record BrowserVoiceSample(Guid SessionId, string VideoId, int SampleRate, string Pcm);

// Explicit pairing token, loopback only, bounded input; no page can issue playback/file commands.
public sealed class BrowserBridge : IAsyncDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 18765);
    private readonly CancellationTokenSource cancellation = new();
    private Task? loop;
    private string? endedSession;
    public string Token { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    public event Action<BrowserSnapshot>? Snapshot;
    // "Giọng người nói": a few seconds of the speaker, sent once by the extension when the app asks.
    public event Action<BrowserVoiceSample, byte[]>? VoiceSample;
    // Read by the extension in every /state reply: true asks it to collect a voice sample.
    public volatile bool WantVoiceSample;
    private Guid currentSession;
    // The open browser session (Guid.Empty when none): samples from any other are refused.
    public Guid CurrentSession { get { lock (listener) return currentSession; } set { lock (listener) currentSession = value; } }
    internal const int MaxVoiceSampleBytes = 1_000_000;
    internal const int VoiceSampleRate = 16000;
    internal void EndSession(Guid id) => Volatile.Write(ref endedSession, id.ToString("N"));
    public void Start()
    {
        listener.ExclusiveAddressUse = true;
        listener.Start(4);
        loop = RunAsync();
    }
    private async Task RunAsync()
    {
        while (!cancellation.IsCancellationRequested)
        {
            try
            {
                using var client = await listener.AcceptTcpClientAsync(cancellation.Token).ConfigureAwait(false);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(3));
                try { await HandleAsync(client, timeout.Token).ConfigureAwait(false); }
                catch (Exception ex) when (ex is IOException or OperationCanceledException or JsonException or FormatException or ArgumentException) { }
            }
            catch (OperationCanceledException) { break; }
            catch (SocketException) when (cancellation.IsCancellationRequested) { break; }
        }
    }
    private async Task HandleAsync(TcpClient client, CancellationToken token)
    {
        var stream = client.GetStream();
        var header = new List<byte>(); var one = new byte[1];
        while (header.Count < 8192)
        {
            if (await stream.ReadAsync(one, token).ConfigureAwait(false) == 0) return;
            header.Add(one[0]);
            if (header.Count >= 4 && header.TakeLast(4).SequenceEqual(new byte[] { 13, 10, 13, 10 })) break;
        }
        var lines = Encoding.ASCII.GetString(header.ToArray()).Split("\r\n");
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in lines.Skip(1).Where(x => x.Contains(':')))
        { int colon = line.IndexOf(':'); headers[line[..colon]] = line[(colon + 1)..].Trim(); }
        int status = 403;
        if (lines[0] == "POST /state HTTP/1.1" && TokenMatches(headers.GetValueOrDefault("X-LiveCaption-Token"))
            && int.TryParse(headers.GetValueOrDefault("Content-Length"), out int length) && length is > 0 and <= 2_000_000)
        {
            var body = new byte[length];
            await stream.ReadExactlyAsync(body, token).ConfigureAwait(false);
            var state = JsonSerializer.Deserialize<BrowserSnapshot>(body, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (state is not null && IsValid(state))
            {
                if (!state.Started && !state.Stopped && state.SessionId.ToString("N") == Volatile.Read(ref endedSession))
                    status = 410;
                else { Snapshot?.Invoke(state); status = 200; }
            }
            else status = 400;
        }
        else if (lines[0] == "POST /voice-sample HTTP/1.1" && TokenMatches(headers.GetValueOrDefault("X-LiveCaption-Token"))
            && int.TryParse(headers.GetValueOrDefault("Content-Length"), out int sampleLength) && sampleLength is > 0 and <= 2_000_000)
        {
            var body = new byte[sampleLength];
            // Read even an oversized body, so the extension gets the refusal instead of a reset connection.
            await stream.ReadExactlyAsync(body, token).ConfigureAwait(false);
            var sample = sampleLength <= MaxVoiceSampleBytes
                ? JsonSerializer.Deserialize<BrowserVoiceSample>(body, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) : null;
            if (sample is null) status = 403;
            else if (!IsValid(sample, out var pcm)) status = 400;
            else if (sample.SessionId.ToString("N") == Volatile.Read(ref endedSession) || sample.SessionId != CurrentSession) status = 410;
            else { VoiceSample?.Invoke(sample, pcm); status = 200; }
        }
        string reply = status == 200 && WantVoiceSample && lines[0] == "POST /state HTTP/1.1" ? "{\"voiceSample\":true}" : "{}";
        byte[] response = Encoding.ASCII.GetBytes($"HTTP/1.1 {status} Result\r\nContent-Length: {reply.Length}\r\nConnection: close\r\nCache-Control: no-store\r\n\r\n{reply}");
        await stream.WriteAsync(response, token).ConfigureAwait(false);
    }
    // Constant-time comparison: response timing reveals nothing about the pairing code.
    internal bool TokenMatches(string? candidate) => candidate is not null &&
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(candidate), Encoding.ASCII.GetBytes(Token));
    static bool IsLanguageTag(string tag) => tag.Length <= 35 && Regex.IsMatch(tag, @"^[A-Za-z]{2,3}(?:[-_][A-Za-z0-9]{1,8}){0,3}$");
    public static bool IsValid(BrowserSnapshot state)
    {
        if (state.Started || state.Stopped)
            return state.SessionId != Guid.Empty && state.Started != state.Stopped;
        return state.VideoId is not null && Regex.IsMatch(state.VideoId, @"^[A-Za-z0-9_-]{6,64}$")
        && double.IsFinite(state.Position) && state.Position is >= 0 and <= 604800
        && double.IsFinite(state.Rate) && state.Rate is >= .1 and <= 16
        && (state.CaptionStatus?.Length ?? 0) <= 200
        && (state.CaptionLanguage is null || IsLanguageTag(state.CaptionLanguage))
        && (state.Captions is null || state.Captions.Length <= 20000 && state.Captions.All(x =>
            x is not null && double.IsFinite(x.Start) && double.IsFinite(x.End) && x.Start >= 0 && x.End > x.Start && x.End <= 604800
            && !string.IsNullOrWhiteSpace(x.Text) && x.Text.Length <= 4000))
        && state.Generation >= 0 && (state.LiveCaptions is null ||
            state.SessionId != Guid.Empty && state.LiveCaptions.Length <= 64 && state.LiveCaptions.All(x =>
                x is not null && x.Id > 0 && (x.Continues is null || x.Continues > 0 && x.Continues < x.Id)
                && !string.IsNullOrWhiteSpace(x.Text) && x.Text.Length <= 4000
                && (x.ObservedAgeMs is null || x.ObservedAgeMs is >= 0 and <= 604800000)
                && (x.Language is null || IsLanguageTag(x.Language))
                && double.IsFinite(x.Observed) && x.Observed is >= 0 and <= 604800
                && (x.Start is null && x.End is null || x.Start is >= 0 && x.End is <= 604800 && x.End > x.Start)))
        && (state.Pitch is null || state.Pitch.Length <= 400 && state.Pitch.All(x =>
            x is not null && double.IsFinite(x.Position) && x.Position is >= 0 and <= 604800
            && double.IsFinite(x.Hz) && x.Hz is >= 50 and <= 500));
    }
    // 16 kHz mono int16, 3 to 12 seconds, for an open session and a well-formed video id.
    public static bool IsValid(BrowserVoiceSample sample, out byte[] pcm)
    {
        pcm = [];
        if (sample.SessionId == Guid.Empty || sample.VideoId is null || !Regex.IsMatch(sample.VideoId, @"^[A-Za-z0-9_-]{6,64}$")
            || sample.SampleRate != VoiceSampleRate || sample.Pcm is null) return false;
        try { pcm = Convert.FromBase64String(sample.Pcm); }
        catch (FormatException) { return false; }
        double seconds = pcm.Length / 2.0 / VoiceSampleRate;
        return pcm.Length % 2 == 0 && seconds is >= 3 and <= 12;
    }
    public async ValueTask DisposeAsync()
    {
        cancellation.Cancel(); listener.Stop();
        if (loop is not null) await loop.ConfigureAwait(false);
        cancellation.Dispose();
    }
}
// The extension prefixes video ids from sites other than YouTube (netflix-…, udemy-…, coursera-…).
public static class BrowserSites
{
    public static string Name(string? videoId) => videoId switch
    {
        string id when id.StartsWith("netflix-", StringComparison.Ordinal) => "Netflix",
        string id when id.StartsWith("udemy-", StringComparison.Ordinal) => "Udemy",
        string id when id.StartsWith("coursera-", StringComparison.Ordinal) => "Coursera",
        _ => "YouTube"
    };
}

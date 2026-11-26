using System.IO;
using LiveCaptionVN;

internal static class LocalChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        var missing = new LocalModels(Path.Combine(Path.GetTempPath(), "LiveCaptionVN-missing-" + Guid.NewGuid().ToString("N")));
        check(missing.MissingFiles().Any(x => x.EndsWith("ggml-base.en.bin")) && missing.MissingFiles().Any(x => x.EndsWith("pytorch_model.bin")), "Local validation identifies exact missing Whisper and NLLB files");
        bool explained = false;
        try { missing.Validate(); }
        catch (UserMessageException ex) { explained = ex.Message.Contains("Tải và cài đặt") && !ex.Message.Contains(".ps1") && !ex.Message.Contains("SPEECH_KEY"); }
        check(explained, "Missing local files give setup instructions without asking for API keys");
        var session = new LocalSession(missing);
        bool rejected = false;
        try { await session.StartAsync(); }
        catch (UserMessageException) { rejected = true; }
        await session.StopAsync(); await session.StopAsync();
        check(rejected && session.SpeechSettings is null, "Local startup fails safely before capture when models are missing; Stop is idempotent");

        static byte[] Frame(bool voiced)
        {
            var bytes = new byte[640];
            if (voiced) for (int i = 0; i < 320; i++) BitConverter.GetBytes((short)(5000 * Math.Sin(2 * Math.PI * 440 * i / 16000))).CopyTo(bytes, i * 2);
            return bytes;
        }
        var segmenter = new LocalSegmenter(); var segments = new List<float[]>(); segmenter.Segment += segments.Add;
        for (int i = 0; i < 100; i++) segmenter.Accept(Frame(false));
        check(segments.Count == 0, "Digital silence never reaches Whisper as a segment");
        for (int i = 0; i < 5; i++) segmenter.Accept(Frame(true));
        for (int i = 0; i < 35; i++) segmenter.Accept(Frame(false));
        check(segments.Count == 0, "Short transient rejected by minimum voiced duration");
        for (int i = 0; i < 15; i++) segmenter.Accept(Frame(true));
        for (int i = 0; i < 17; i++) segmenter.Accept(Frame(false));
        check(segments.Count == 0, "An in-phrase pause under 360ms does not end recognition");
        segmenter.Accept(Frame(false));
        check(segments.Count == 1 && segments[0].Length == 9920 && segments[0].Any(x => x != 0),
            "Endpoint emits after 360ms exactly and retains 120ms of trailing audio");
        for (int i = 0; i < 10; i++) segmenter.Accept(Frame(true));
        for (int i = 0; i < 18; i++) segmenter.Accept(Frame(false));
        check(segments.Count == 2 && segments[1].Length == 8320,
            "A following segment retains silent preroll without duplicating voiced samples");
        segments.Clear(); segmenter.Clear();
        for (int i = 0; i < 400; i++) segmenter.Accept(Frame(true));
        check(segments.Count == 2 && segments.All(samples => samples.Length == 64000),
            "Continuous audio is split into four-second recognition chunks without losing samples");
        segments.Clear(); segmenter.Clear();
        for (int i = 0; i < 40; i++) segmenter.Accept(Frame(false));
        check(segments.Count == 0, "Clearing a session discards unfinished local audio");
    }
}

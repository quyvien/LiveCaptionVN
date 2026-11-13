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
        catch (UserMessageException ex) { explained = ex.Message.Contains("Setup-LocalMode.ps1") && !ex.Message.Contains("SPEECH_KEY"); }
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
        for (int i = 0; i < 35; i++) segmenter.Accept(Frame(false));
        check(segments.Count == 1 && segments[0].Any(x => x != 0), "Speech endpoint emits one non-silent chunk after 700ms pause");
        segments.Clear(); segmenter.Clear();
        for (int i = 0; i < 300; i++) segmenter.Accept(Frame(true));
        check(segments.Count == 1 && segments[0].Length == 96000, "Continuous audio capped at six seconds per recognition chunk");
        segments.Clear(); segmenter.Clear();
        for (int i = 0; i < 40; i++) segmenter.Accept(Frame(false));
        check(segments.Count == 0, "Clearing a session discards unfinished local audio");
    }
}

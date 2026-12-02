using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using LiveCaptionVN;

internal static class GoogleVideoChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        using var handler = new FakeGoogle();
        using var http = new HttpClient(handler);
        var backend = new GoogleVideoBackend("fixture-project", http, _ => Task.FromResult("test-token"));
        // Tagged English, like a track the player names: the check must not depend on the saved language choice.
        var cue = new SubtitleCue("demo", 1, 2, "Grace Hopper used Codex & Claude Code for 25% of API calls.", "en");
        string vi = await backend.TranslateAsync(cue, default);
        check(vi == "Grace Hopper dùng Codex & Claude Code cho 25% số lệnh API.",
            "Cloud NMT decodes HTML while preserving the marked names, number and term");
        await backend.SynthesizeAsync(vi, GoogleVideoBackend.Aoede, default);
        await backend.SynthesizeAsync(vi, GoogleVideoBackend.Charon, default);
        check(handler.Voices.SequenceEqual([GoogleVideoBackend.Aoede, GoogleVideoBackend.Charon]),
            "Cloud TTS uses vi-VN LINEAR16 and both Chirp voice IDs");
        handler.Status = HttpStatusCode.Forbidden;
        try { await backend.TranslateAsync(cue, default); throw new Exception("Expected HTTP 403"); }
        catch (UserMessageException ex)
        { check(ex.Message.Contains("403") && ex.Message.Contains("IAM"), "Cloud error surfaces status and configuration guidance"); }
        handler.Status = HttpStatusCode.OK;
        handler.WaitForCancellation = true;
        using var cancellation = new CancellationTokenSource();
        var pending = backend.TranslateAsync(cue, cancellation.Token);
        await handler.RequestEntered.Task;
        cancellation.Cancel();
        try { await pending; throw new Exception("Expected cancellation"); }
        catch (OperationCanceledException) { check(true, "Canceling a caption cancels the in-flight Cloud HTTP request"); }
    }

    private sealed class FakeGoogle : HttpMessageHandler
    {
        public readonly List<string> Voices = [];
        public HttpStatusCode Status = HttpStatusCode.OK;
        public bool WaitForCancellation;
        public readonly TaskCompletionSource RequestEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.Headers.Authorization?.ToString() != "Bearer test-token" ||
                request.Headers.GetValues("x-goog-user-project").Single() != "fixture-project")
                throw new Exception("Missing ADC bearer or quota project.");
            if (WaitForCancellation)
            {
                RequestEntered.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
            }
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            var body = json.RootElement;
            string response;
            if (request.RequestUri!.Host == "translation.googleapis.com")
            {
                if (request.RequestUri.AbsolutePath != "/v3/projects/fixture-project/locations/global:translateText" ||
                    body.GetProperty("model").GetString() != "projects/fixture-project/locations/global/models/general/nmt" ||
                    body.GetProperty("sourceLanguageCode").GetString() != "en" ||
                    body.GetProperty("targetLanguageCode").GetString() != "vi" ||
                    body.GetProperty("mimeType").GetString() != "text/html")
                    throw new Exception("Incorrect NMT request.");
                var html = body.GetProperty("contents")[0].GetString()!;
                foreach (var value in new[] { "Grace Hopper", "Codex", "Claude Code", "25%", "API" })
                    if (!html.Contains($"<span translate=\"no\">{value}</span>")) throw new Exception("Missing protected term.");
                response = JsonSerializer.Serialize(new { translations = new[] { new { translatedText =
                    "<span translate=\"no\">Grace Hopper</span> dùng Codex &amp; Claude Code cho 25% số lệnh API." } } });
            }
            else
            {
                if (request.RequestUri.AbsoluteUri != "https://texttospeech.googleapis.com/v1/text:synthesize" ||
                    body.GetProperty("voice").GetProperty("languageCode").GetString() != "vi-VN" ||
                    body.GetProperty("audioConfig").GetProperty("audioEncoding").GetString() != "LINEAR16")
                    throw new Exception("Incorrect TTS request.");
                Voices.Add(body.GetProperty("voice").GetProperty("name").GetString()!);
                response = """{"audioContent":"AQID"}""";
            }
            return new HttpResponseMessage(Status) { Content = new StringContent(response, Encoding.UTF8, "application/json") };
        }
    }
}

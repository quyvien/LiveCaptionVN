using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Google.Apis.Auth.OAuth2;

namespace LiveCaptionVN;

internal sealed class GoogleVideoBackend(string project, HttpClient http,
    Func<CancellationToken, Task<string>> accessToken) : IReadbackAudio
{
    internal const string Aoede = "vi-VN-Chirp3-HD-Aoede";
    internal const string Charon = "vi-VN-Chirp3-HD-Charon";
    private static readonly HttpClient Client = new(new SocketsHttpHandler { AllowAutoRedirect = false });
    private const string Scope = "https://www.googleapis.com/auth/cloud-platform";
    private static readonly Regex ProtectedText = new(
        @"(?<!\w)(?:(?i:Claude Code|GitHub Copilot|Visual Studio Code|VS Code|OpenAI|ChatGPT|Codex|Claude|Anthropic|GitHub|YouTube|API|HTTP|JSON|NMT)|(?:\p{Lu}[\p{Ll}\p{M}]+(?:[-’']\p{Lu}?[\p{Ll}\p{M}]+)?)(?: (?!The\b|And\b|Or\b|With\b|Is\b|Codex\b|Claude\b)\p{Lu}[\p{Ll}\p{M}]+)+|\p{Lu}[\p{Ll}\p{M}]+(?=\s+(?:said|says|told|asked|replied|wrote)\b)|\d+(?:[.,:/-]\d+)*%?)(?!\w)");

    public static GoogleVideoBackend Create()
    {
        string? project = Environment.GetEnvironmentVariable("GOOGLE_CLOUD_PROJECT")?.Trim();
        if (string.IsNullOrEmpty(project) || !Regex.IsMatch(project, @"^[a-z][a-z0-9-]{4,28}[a-z0-9]$"))
            throw new UserMessageException("Thiếu hoặc sai Project ID. Đặt GOOGLE_CLOUD_PROJECT rồi mở lại LiveCaptionVN.");
        // ADC owns credential discovery and token refresh. Nothing is sent to the extension.
        var adc = new Lazy<Task<GoogleCredential>>(async () =>
            (await GoogleCredential.GetApplicationDefaultAsync().ConfigureAwait(false)).CreateScoped(Scope));
        return new(project, Client, async token =>
        {
            var credential = await adc.Value.WaitAsync(token).ConfigureAwait(false);
            return await credential.UnderlyingCredential.GetAccessTokenForRequestAsync(cancellationToken: token).ConfigureAwait(false);
        });
    }

    internal async Task<string> TranslateAsync(SubtitleCue cue, CancellationToken token)
    {
        string parent = $"projects/{project}/locations/global";
        int cursor = 0;
        var html = new System.Text.StringBuilder();
        foreach (Match match in ProtectedText.Matches(cue.English))
        {
            html.Append(WebUtility.HtmlEncode(cue.English[cursor..match.Index]));
            html.Append("<span translate=\"no\">").Append(WebUtility.HtmlEncode(match.Value)).Append("</span>");
            cursor = match.Index + match.Length;
        }
        html.Append(WebUtility.HtmlEncode(cue.English[cursor..]));
        using var response = await PostAsync($"https://translation.googleapis.com/v3/{parent}:translateText",
            new { sourceLanguageCode = SourceLanguages.Find(cue.Language)?.Google ?? (SourceLanguages.Selected == SourceLanguages.Auto ? null : SourceLanguages.Resolve(null, cue.English).Google), targetLanguageCode = "vi", mimeType = "text/html",
                contents = new[] { html.ToString() }, model = $"{parent}/models/general/nmt" }, "Cloud Translation", token).ConfigureAwait(false);
        var text = WebUtility.HtmlDecode(Regex.Replace(
            response.RootElement.GetProperty("translations")[0].GetProperty("translatedText").GetString() ?? "", "<[^>]+>", "")).Trim();
        if (text.Length == 0) throw new UserMessageException("Cloud Translation trả về bản dịch trống.");
        return text;
    }

    public async Task<byte[]> SynthesizeAsync(string text, string voice, CancellationToken token)
    {
        using var response = await PostAsync("https://texttospeech.googleapis.com/v1/text:synthesize",
            new { input = new { text }, voice = new { languageCode = "vi-VN", name = voice == Charon ? Charon : Aoede },
                audioConfig = new { audioEncoding = "LINEAR16" } }, "Cloud Text-to-Speech", token).ConfigureAwait(false);
        if (!response.RootElement.TryGetProperty("audioContent", out var content) ||
            !content.TryGetBytesFromBase64(out byte[]? audio) || audio is not { Length: > 0 })
            throw new UserMessageException("Cloud Text-to-Speech trả về âm thanh không hợp lệ.");
        return audio;
    }

    public Task PlayAsync(byte[] audio, CancellationToken token) => MemoryAudioPlayer.PlayWaveAsync(audio, token);

    private async Task<JsonDocument> PostAsync(string url, object data, string service, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(12));
        string bearer;
        try { bearer = await accessToken(deadline.Token).ConfigureAwait(false); }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            throw new UserMessageException("Không lấy được ADC. Chạy gcloud auth application-default login và kiểm tra kết nối.");
        }
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(data) };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            request.Headers.Add("x-goog-user-project", project);
            using var response = await http.SendAsync(request, deadline.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                string instruction = (int)response.StatusCode switch
                {
                    401 => "Đăng nhập lại ADC.",
                    403 => "Kiểm tra API đã bật, billing, Project ID và quyền IAM của tài khoản ADC.",
                    429 => "Kiểm tra hạn mức của dự án.",
                    _ => "Kiểm tra trạng thái dịch vụ và cấu hình dự án."
                };
                throw new UserMessageException($"{service} báo HTTP {(int)response.StatusCode}. {instruction}");
            }
            using var body = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
            return await JsonDocument.ParseAsync(body, cancellationToken: deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        { throw new UserMessageException($"{service} phản hồi quá chậm."); }
        catch (HttpRequestException)
        { throw new UserMessageException($"Không kết nối được {service}. Kiểm tra mạng."); }
    }
}

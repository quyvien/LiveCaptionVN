using Microsoft.CognitiveServices.Speech;
using Microsoft.CognitiveServices.Speech.Audio;
using Microsoft.CognitiveServices.Speech.Translation;

namespace LiveCaptionVN;

public sealed class AzureTranslation
{
    private SpeechTranslationConfig? config;
    private AudioStreamFormat? format;
    private PushAudioInputStream? push;
    private AudioConfig? input;
    private TranslationRecognizer? recognizer;
    private volatile bool stopping;
    private volatile bool connected;
    public bool IsConnected => connected && !stopping;
    public event Action<CaptionUpdate>? Caption;
    public event Action<string>? Failed;

    public static (string Key, string Region) ReadConfiguration()
    {
        string key = Environment.GetEnvironmentVariable("SPEECH_KEY")?.Trim() ?? "";
        string region = Environment.GetEnvironmentVariable("SPEECH_REGION")?.Trim() ?? "";
        if (key.Length == 0 || region.Length == 0)
            throw new UserMessageException("Thiếu SPEECH_KEY hoặc SPEECH_REGION. Đặt biến môi trường rồi mở lại app; hoặc chọn Mô phỏng.");
        if (!System.Text.RegularExpressions.Regex.IsMatch(region, "^[a-z0-9-]+$"))
            throw new UserMessageException("SPEECH_REGION phải là tên vùng (ví dụ southeastasia), không phải URL.");
        return (key, region);
    }

    public async Task StartAsync()
    {
        var settings = ReadConfiguration();
        config = SpeechTranslationConfig.FromSubscription(settings.Key, settings.Region);
        config.SpeechRecognitionLanguage = "en-US";
        config.AddTargetLanguage("vi");
        format = AudioStreamFormat.GetWaveFormatPCM(16000, 16, 1);
        push = AudioInputStream.CreatePushStream(format);
        input = AudioConfig.FromStreamInput(push);
        recognizer = new TranslationRecognizer(config, input);
        recognizer.Recognizing += OnRecognizing;
        recognizer.Recognized += OnRecognized;
        recognizer.Canceled += OnCanceled;
        recognizer.SessionStarted += OnSessionStarted;
        recognizer.SessionStopped += OnSessionStopped;
        await recognizer.StartContinuousRecognitionAsync().ConfigureAwait(false);
    }

    public void Write(byte[] pcm)
    {
        // The session must join its producer before calling StopAsync.
        if (!stopping) push?.Write(pcm);
    }

    private void OnRecognizing(object? sender, TranslationRecognitionEventArgs e) => Publish(e.Result, false);
    private void OnRecognized(object? sender, TranslationRecognitionEventArgs e)
    {
        if (e.Result.Reason == ResultReason.TranslatedSpeech) Publish(e.Result, true);
    }

    private void Publish(TranslationRecognitionResult result, bool final)
    {
        if (stopping || string.IsNullOrWhiteSpace(result.Text)) return;
        result.Translations.TryGetValue("vi", out string? translated);
        Caption?.Invoke(new(result.ResultId, result.Text, translated ?? "", final));
    }

    private void OnCanceled(object? sender, TranslationRecognitionCanceledEventArgs e)
    {
        if (stopping) return;
        // Never forward raw SDK details: they can contain endpoints or credentials.
        string message = e.ErrorCode switch
        {
            CancellationErrorCode.AuthenticationFailure => "Azure từ chối xác thực. Kiểm tra khóa, vùng và quyền của tài nguyên Speech.",
            CancellationErrorCode.ConnectionFailure => "Mất kết nối Azure. Kiểm tra mạng và vùng rồi bấm Bắt đầu lại.",
            CancellationErrorCode.TooManyRequests => "Azure đang nhận quá nhiều yêu cầu. Chờ một lúc rồi bấm Bắt đầu lại.",
            _ => "Azure đã hủy phiên. Kiểm tra mạng, cấu hình và hạn mức rồi bấm Bắt đầu lại."
        };
        Failed?.Invoke(message);
    }

    private void OnSessionStopped(object? sender, SessionEventArgs e)
    {
        if (!stopping) Failed?.Invoke("Phiên Azure đã kết thúc ngoài dự kiến. Bấm Bắt đầu để mở phiên mới.");
    }

    private void OnSessionStarted(object? sender, SessionEventArgs e) => connected = true;

    public async Task StopAsync()
    {
        stopping = true;
        connected = false;
        if (recognizer is not null)
        {
            recognizer.Recognizing -= OnRecognizing;
            recognizer.Recognized -= OnRecognized;
            recognizer.Canceled -= OnCanceled;
            recognizer.SessionStarted -= OnSessionStarted;
            recognizer.SessionStopped -= OnSessionStopped;
        }
        try
        {
            try { push?.Close(); }
            finally
            {
                if (recognizer is not null) await recognizer.StopContinuousRecognitionAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            try { recognizer?.Dispose(); }
            finally
            {
                recognizer = null;
                try { input?.Dispose(); }
                finally
                {
                    input = null;
                    try { push?.Dispose(); }
                    finally
                    {
                        push = null;
                        format?.Dispose(); format = null;
                        config = null; // SpeechTranslationConfig is not IDisposable.
                        Caption = null; Failed = null;
                    }
                }
            }
        }
    }
}

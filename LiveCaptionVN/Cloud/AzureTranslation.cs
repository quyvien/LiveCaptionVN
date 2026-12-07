using Microsoft.CognitiveServices.Speech;
using Microsoft.CognitiveServices.Speech.Audio;
using Microsoft.CognitiveServices.Speech.Translation;

namespace LiveCaptionVN;

public sealed class AzureTranslation(AzureSpeechSettings? settings = null, string? language = null)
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
        var shared = AzureSpeechSettings.Load();
        return (shared.Key, shared.Region);
    }

    public async Task StartAsync()
    {
        var shared = settings ?? AzureSpeechSettings.Load();
        string chosen = language ?? SourceLanguages.Selected;
        AutoDetectSourceLanguageConfig? detect = null;
        if (chosen == SourceLanguages.Auto)
        {
            // Translation with continuous language identification needs the universal v2 endpoint.
            config = SpeechTranslationConfig.FromEndpoint(new Uri($"wss://{shared.Region}.stt.speech.microsoft.com/speech/universal/v2"), shared.Key);
            config.SetProperty(PropertyId.SpeechServiceConnection_LanguageIdMode, "Continuous");
            detect = AutoDetectSourceLanguageConfig.FromLanguages(SourceLanguages.All.Select(x => x.Azure).ToArray());
        }
        else
        {
            config = SpeechTranslationConfig.FromSubscription(shared.Key, shared.Region);
            config.SpeechRecognitionLanguage = (SourceLanguages.Find(chosen) ?? SourceLanguages.English).Azure;
        }
        config.AddTargetLanguage("vi");
        format = AudioStreamFormat.GetWaveFormatPCM(16000, 16, 1);
        push = AudioInputStream.CreatePushStream(format);
        input = AudioConfig.FromStreamInput(push);
        recognizer = detect is null ? new TranslationRecognizer(config, input) : new TranslationRecognizer(config, detect, input);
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
        string message = AzureSpeechErrors.Describe(e.ErrorCode, "Azure Speech Translation");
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

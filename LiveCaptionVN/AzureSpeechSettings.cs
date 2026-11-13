using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.CognitiveServices.Speech;

namespace LiveCaptionVN;

[DebuggerDisplay("Azure Speech configuration (key hidden)")]
public sealed class AzureSpeechSettings
{
    public const string KeyVariable = "SPEECH_KEY";
    public const string RegionVariable = "SPEECH_REGION";
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    public string Key { get; }
    public string Region { get; }

    private AzureSpeechSettings(string key, string region) { Key = key; Region = region; }

    // Process-only on purpose: do not silently combine keys/regions from different
    // environment scopes or load secrets from files. Parent process controls inheritance.
    public static AzureSpeechSettings Load(Func<string, string?>? read = null)
    {
        read ??= Environment.GetEnvironmentVariable;
        string key = read(KeyVariable)?.Trim() ?? "";
        string region = read(RegionVariable)?.Trim() ?? "";
        var missing = new List<string>();
        if (key.Length == 0) missing.Add(KeyVariable);
        if (region.Length == 0) missing.Add(RegionVariable);
        if (missing.Count > 0)
            throw new UserMessageException($"Thiếu cấu hình Azure Speech: {string.Join(", ", missing)} trong tiến trình app. " +
                "Đặt biến rồi chạy app từ cùng PowerShell đó. Run/Debug nhận môi trường của VS Code, không phải biến vừa đặt ở terminal con. " +
                "Có thể dùng scripts/Start-LiveCaptionVN.ps1; hoặc chọn Mô phỏng và tắt giọng đọc.");
        region = region.ToLowerInvariant();
        if (!Regex.IsMatch(region, "^[a-z][a-z0-9-]+$"))
            throw new UserMessageException("Cấu hình SPEECH_REGION không hợp lệ: dùng mã vùng như southeastasia, không dùng URL. Không thay bằng endpoint.");
        return new AzureSpeechSettings(key, region);
    }

    public override string ToString() => "AzureSpeechSettings (SPEECH_KEY hidden; SPEECH_REGION configured)";
}

public static class AzureSpeechErrors
{
    public static string Describe(CancellationErrorCode code, string service) => code switch
    {
        CancellationErrorCode.AuthenticationFailure => $"{service} từ chối xác thực. Kiểm tra SPEECH_KEY, SPEECH_REGION cùng tài nguyên và quyền truy cập.",
        CancellationErrorCode.ConnectionFailure => $"Mất kết nối {service}. Kiểm tra Internet, tường lửa và vùng Azure; cấu hình đã được đọc từ tiến trình app.",
        CancellationErrorCode.TooManyRequests => $"{service} đang nhận quá nhiều yêu cầu. Kiểm tra hạn mức và thử lại sau.",
        _ => $"{service} đã hủy yêu cầu. Kiểm tra trạng thái dịch vụ, cấu hình và hạn mức rồi thử lại."
    };
}

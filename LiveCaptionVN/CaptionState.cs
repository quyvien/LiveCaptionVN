using System.Collections.ObjectModel;
using System.ComponentModel;

namespace LiveCaptionVN;

public sealed record CaptionUpdate(string Id, string English, string Vietnamese, bool IsFinal);
public sealed record CaptionLine(string English, string Vietnamese, string Time) : INotifyPropertyChanged
{
    public string Id { get; init; } = "";
    private string reading = "Chưa đọc";
    public string Reading { get => reading; set { reading = value; PropertyChanged?.Invoke(this, new(nameof(Reading))); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}

// Accessed on the UI dispatcher only. IDs, rather than text, identify an utterance.
public sealed class CaptionState
{
    private readonly HashSet<string> finalized = [];
    public ObservableCollection<CaptionLine> History { get; } = [];
    public string English { get; private set; } = "Phụ đề tiếng Anh sẽ xuất hiện ở đây.";
    public string Vietnamese { get; private set; } = "Bản dịch tiếng Việt sẽ xuất hiện ở đây.";
    public bool IsFinal { get; private set; }

    public void Reset()
    {
        finalized.Clear(); History.Clear();
        English = "Đang chờ lời nói tiếng Anh…";
        Vietnamese = "Đang chờ bản dịch…";
        IsFinal = false;
    }

    // time: the video position (mm:ss) when the source has one; otherwise the wall clock.
    public bool Apply(CaptionUpdate update, string? time = null)
    {
        if (string.IsNullOrWhiteSpace(update.English) || finalized.Contains(update.Id)) return false;
        English = update.English;
        Vietnamese = string.IsNullOrWhiteSpace(update.Vietnamese)
            ? (update.IsFinal ? "Không nhận được bản dịch cho câu này." : "Đang chờ bản dịch…")
            : update.Vietnamese;
        IsFinal = update.IsFinal;
        if (!update.IsFinal) return false;
        finalized.Add(update.Id);
        History.Insert(0, new CaptionLine(English, Vietnamese, time ?? DateTime.Now.ToString("HH:mm:ss.fff")) { Id = update.Id });
        return true;
    }

    public void MarkReading(string id, string status)
    {
        var line = History.FirstOrDefault(x => x.Id == id);
        if (line is not null) line.Reading = status;
    }
}

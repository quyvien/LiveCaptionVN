using System.Collections.ObjectModel;

namespace LiveCaptionVN;

public sealed record CaptionUpdate(string Id, string English, string Vietnamese, bool IsFinal);
public sealed record CaptionLine(string English, string Vietnamese, string Time);

// Accessed on the UI dispatcher only. IDs, rather than text, identify an utterance.
public sealed class CaptionState
{
    private readonly HashSet<string> finalized = [];
    private readonly Queue<string> recentIds = [];
    public ObservableCollection<CaptionLine> History { get; } = [];
    public string English { get; private set; } = "Phụ đề tiếng Anh sẽ xuất hiện ở đây.";
    public string Vietnamese { get; private set; } = "Bản dịch tiếng Việt sẽ xuất hiện ở đây.";
    public bool IsFinal { get; private set; }

    public void Reset()
    {
        finalized.Clear(); recentIds.Clear(); History.Clear();
        English = "Đang chờ lời nói tiếng Anh…";
        Vietnamese = "Đang chờ bản dịch…";
        IsFinal = false;
    }

    public void Apply(CaptionUpdate update)
    {
        if (string.IsNullOrWhiteSpace(update.English) || finalized.Contains(update.Id)) return;
        English = update.English;
        Vietnamese = string.IsNullOrWhiteSpace(update.Vietnamese)
            ? (update.IsFinal ? "Không nhận được bản dịch cho câu này." : "Đang chờ bản dịch…")
            : update.Vietnamese;
        IsFinal = update.IsFinal;
        if (!update.IsFinal) return;
        finalized.Add(update.Id); recentIds.Enqueue(update.Id);
        if (recentIds.Count > 512) finalized.Remove(recentIds.Dequeue());
        History.Insert(0, new CaptionLine(English, Vietnamese, DateTime.Now.ToString("HH:mm:ss.fff")));
        if (History.Count > 12) History.RemoveAt(History.Count - 1);
    }
}

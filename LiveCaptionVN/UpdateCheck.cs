using Velopack;
using Velopack.Sources;

namespace LiveCaptionVN;

// Seam over Velopack so the flow is checkable without network.
public interface IUpdateBackend
{
    bool IsInstalled { get; }
    // Checks and downloads; false when already current.
    Task<bool> CheckAndDownloadAsync();
    void ApplyOnExit();
    void ApplyAndRestart();
}

sealed class VelopackBackend : IUpdateBackend
{
    private readonly UpdateManager manager = new(new GithubSource(UpdateCheck.ReleasesUrl, null, false));
    private UpdateInfo? update;
    public bool IsInstalled => manager.IsInstalled;
    public async Task<bool> CheckAndDownloadAsync()
    {
        update = await manager.CheckForUpdatesAsync().ConfigureAwait(false);
        if (update is null) return false;
        await manager.DownloadUpdatesAsync(update).ConfigureAwait(false);
        return true;
    }
    public void ApplyOnExit() { if (update is not null) manager.WaitExitThenApplyUpdates(update); }
    public void ApplyAndRestart() { if (update is not null) manager.ApplyUpdatesAndRestart(update); }
}

// Background update check against the public releases repo; silent unless an update is ready.
public static class UpdateCheck
{
    public const string ReleasesUrl = "https://github.com/quyvien/LiveCaptionVN-releases";
    public const string Notice = "Có bản cập nhật • khởi động lại để cập nhật";

    // Not installed by Velopack (dotnet run, tests): returns without touching the network.
    // notify receives the notice text and an action that applies the update and restarts now.
    public static async Task RunAsync(Action<string, Action> notify, IUpdateBackend? backend = null)
    {
        try
        {
            backend ??= new VelopackBackend();
            if (!backend.IsInstalled) return;
            if (!await backend.CheckAndDownloadAsync().ConfigureAwait(false)) return;
            backend.ApplyOnExit();
            notify(Notice, () => { try { backend.ApplyAndRestart(); } catch { } });
        }
        catch
        {
            // Offline or rate-limited: try again next launch.
        }
    }
}

using Velopack;
using Velopack.Sources;

namespace LiveCaptionVN;

// Background update check against the public releases repo; silent unless an update is ready.
public static class UpdateCheck
{
    public const string ReleasesUrl = "https://github.com/quyvien/LiveCaptionVN-releases";
    public const string Notice = "Có bản cập nhật • khởi động lại để cập nhật";

    // Not installed by Velopack (dotnet run, tests): returns without touching the network.
    public static async Task RunAsync(Action<string> notify, Func<bool>? isInstalled = null)
    {
        try
        {
            var manager = new UpdateManager(new GithubSource(ReleasesUrl, null, false));
            if (!(isInstalled?.Invoke() ?? manager.IsInstalled)) return;
            var update = await manager.CheckForUpdatesAsync().ConfigureAwait(false);
            if (update is null) return;
            await manager.DownloadUpdatesAsync(update).ConfigureAwait(false);
            notify(Notice);
        }
        catch
        {
            // Offline or rate-limited: try again next launch.
        }
    }
}

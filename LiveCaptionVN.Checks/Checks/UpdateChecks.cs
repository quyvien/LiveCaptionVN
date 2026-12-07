using LiveCaptionVN;

internal static class UpdateChecks
{
    sealed class Fake(bool installed, bool found) : IUpdateBackend
    {
        public int Checks, OnExit, Restarts;
        public bool IsInstalled => installed;
        public Task<bool> CheckAndDownloadAsync() { Checks++; return Task.FromResult(found); }
        public void ApplyOnExit() => OnExit++;
        public void ApplyAndRestart() => Restarts++;
    }

    internal static async Task RunAsync(Action<bool, string> check)
    {
        int notified = 0;
        var notInstalled = new Fake(false, true);
        await UpdateCheck.RunAsync((_, _) => notified++, notInstalled);
        check(notified == 0 && notInstalled.Checks == 0, "UpdateCheck is a silent no-op when not installed by Velopack");
        await UpdateCheck.RunAsync((_, _) => notified++);
        check(notified == 0, "UpdateCheck default path is also a no-op under dotnet run / tests");
        var current = new Fake(true, false);
        await UpdateCheck.RunAsync((_, _) => notified++, current);
        check(notified == 0 && current.OnExit == 0, "No update found: no notice, nothing scheduled");
        var found = new Fake(true, true);
        string? text = null; Action? restart = null;
        await UpdateCheck.RunAsync((t, r) => { text = t; restart = r; }, found);
        check(text == UpdateCheck.Notice && found.OnExit == 1 && found.Restarts == 0, "Update found: notice shown and apply-on-exit scheduled");
        restart!();
        check(found.Restarts == 1, "Notice action applies the update and restarts");
    }
}

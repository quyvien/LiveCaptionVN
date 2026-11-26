using LiveCaptionVN;

internal static class UpdateChecks
{
    internal static async Task RunAsync(Action<bool, string> check)
    {
        int notified = 0;
        await UpdateCheck.RunAsync(_ => notified++, () => false);
        check(notified == 0, "UpdateCheck is a silent no-op when not installed by Velopack");
        await UpdateCheck.RunAsync(_ => notified++);
        check(notified == 0, "UpdateCheck default path is also a no-op under dotnet run / tests");
    }
}

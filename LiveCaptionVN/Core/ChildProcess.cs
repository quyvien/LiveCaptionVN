namespace LiveCaptionVN;

// Child processes (uv, pip, Python workers, model downloads) never need the user's cloud
// credentials. Strip them so a compromised or verbose package cannot read or log them.
internal static class ChildProcess
{
    internal static readonly string[] SecretVariables =
    [
        "SPEECH_KEY", "SPEECH_REGION",
        "GOOGLE_APPLICATION_CREDENTIALS", "GOOGLE_CLOUD_PROJECT",
        "HF_TOKEN", "HUGGING_FACE_HUB_TOKEN",
        "GITHUB_TOKEN", "GH_TOKEN",
    ];

    internal static void RemoveSecrets(IDictionary<string, string?> environment)
    {
        foreach (string name in SecretVariables)
            foreach (string key in environment.Keys.Where(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase)).ToArray())
                environment.Remove(key);
    }
}

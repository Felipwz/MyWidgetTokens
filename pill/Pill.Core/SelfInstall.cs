namespace Pill.Core;

public static class SelfInstall
{
    /// <summary>
    /// True when the running exe is not inside <paramref name="appDir"/>. Case-insensitive, because Windows paths
    /// can come back with different letter case (c:\users\... vs C:\Users\...) and must not cause a reinstall loop.
    /// </summary>
    public static bool NeedsInstall(string exePath, string appDir)
    {
        var exeDir = Path.TrimEndingDirectorySeparator(Path.GetDirectoryName(Path.GetFullPath(exePath)) ?? "");
        var target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(appDir));
        return !string.Equals(exeDir, target, StringComparison.OrdinalIgnoreCase);
    }
}

namespace Pill.Core;

public static class CollectorCommand
{
    public const string FileName = "wsl.exe";
    const string StatusVar = "MWT_STATUS_PATH";

    /// <summary>
    /// Runs the extracted collector on the default WSL distro. <c>--cd</c> takes a Windows path and WSL converts it,
    /// so a path with spaces stays a single argument. <c>-B</c> avoids writing __pycache__ under /mnt/c.
    /// </summary>
    public static IReadOnlyList<string> Arguments(string collectorDir) =>
        ["--cd", collectorDir, "--exec", "python3", "-B", "main.py", "--exit-on-stdin-eof"];

    /// <summary>
    /// Environment for wsl.exe: the status file path, forwarded into WSL (and converted to a Linux path) via
    /// WSLENV with the /p flag. An existing WSLENV is kept and extended, never replaced.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Environment(string statusFile, string? existingWslEnv) =>
        new Dictionary<string, string>
        {
            [StatusVar] = statusFile,
            ["WSLENV"] = string.IsNullOrEmpty(existingWslEnv) ? $"{StatusVar}/p" : $"{existingWslEnv}:{StatusVar}/p",
        };
}

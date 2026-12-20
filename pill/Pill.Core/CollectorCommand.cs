namespace Pill.Core;

public static class CollectorCommand
{
    public const string FileName = "wsl.exe";

    public static IReadOnlyList<string> Arguments(PillSettings s) =>
        ["-d", s.Distro, "--exec", "python3", s.CollectorPath, "--exit-on-stdin-eof"];
}

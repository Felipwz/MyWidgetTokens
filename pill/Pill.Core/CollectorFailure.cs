namespace Pill.Core;

/// <summary>Why the collector could not run, as a code understood by <see cref="ErrorText"/>.</summary>
public static class CollectorFailure
{
    public const string WslMissing = "wsl_missing";
    public const string CollectorFailed = "collector_failed";

    /// <summary>An exit faster than this, with no status file ever written, means the collector never got going.</summary>
    public static readonly TimeSpan QuickExit = TimeSpan.FromSeconds(10);

    public static string? AfterExit(TimeSpan ranFor, bool statusFileExists) =>
        ranFor < QuickExit && !statusFileExists ? CollectorFailed : null;
}

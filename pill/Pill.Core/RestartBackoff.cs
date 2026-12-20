namespace Pill.Core;

/// <summary>Delay before restarting the collector: 10 s, 1 min, 5 min (cap). A run of 5+ min resets it.</summary>
public sealed class RestartBackoff
{
    static readonly TimeSpan[] Steps = [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5)];

    public static readonly TimeSpan StableAfter = TimeSpan.FromMinutes(5);

    int _failures;

    public TimeSpan NextDelay(TimeSpan ranFor)
    {
        if (ranFor >= StableAfter) _failures = 0;
        var delay = Steps[Math.Min(_failures, Steps.Length - 1)];
        _failures++;
        return delay;
    }
}

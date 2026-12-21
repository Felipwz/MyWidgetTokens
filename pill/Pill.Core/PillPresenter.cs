namespace Pill.Core;

public static class PillPresenter
{
    public static readonly IReadOnlyList<string> ProviderOrder = ["claude", "antigravity"];

    /// <summary>
    /// Claude is always shown; other providers only when status.json has an entry for them.
    /// <paramref name="collectorFailure"/> replaces the generic "no data" text of a provider with no entry.
    /// </summary>
    public static IReadOnlyList<ProviderView> Build(StatusSnapshot? snap, bool fileFresh,
        DateTimeOffset now, Thresholds t, string? collectorFailure = null)
    {
        ProviderStatus? Entry(string key) =>
            snap is not null && snap.Providers.TryGetValue(key, out var p) ? p : null;

        return ProviderOrder
            .Where(key => key == "claude" || Entry(key) is not null)
            .Select(key =>
            {
                var entry = Entry(key);
                var view = ProviderEvaluator.Evaluate(key, entry, fileFresh, now, t);
                return entry is null && collectorFailure is not null ? view with { Error = collectorFailure } : view;
            })
            .ToList();
    }
}

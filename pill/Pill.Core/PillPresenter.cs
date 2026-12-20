namespace Pill.Core;

public static class PillPresenter
{
    public static readonly IReadOnlyList<string> ProviderOrder = ["claude", "antigravity"];

    public static IReadOnlyList<ProviderView> Build(StatusSnapshot? snap, bool fileFresh,
        DateTimeOffset now, Thresholds t) =>
        ProviderOrder
            .Select(key => ProviderEvaluator.Evaluate(key,
                snap is not null && snap.Providers.TryGetValue(key, out var p) ? p : null,
                fileFresh, now, t))
            .ToList();
}

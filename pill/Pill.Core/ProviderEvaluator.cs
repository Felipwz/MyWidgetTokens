namespace Pill.Core;

public enum ProviderState { Expired, ErrorNoData, Stale, Normal }

/// <summary>A number as shown on the pill. Band null = gray.</summary>
public sealed record NumberView(string Text, Band? Band);

/// <summary>What the pill shows for one provider. Symbol non-null = show only the symbol, in gray.</summary>
public sealed record ProviderView(
    string Key,
    ProviderState State,
    string? Symbol,
    NumberView FiveHour,
    NumberView Weekly,
    bool ShowClock,
    string? Error);

/// <summary>Spec 5.3: rules are checked in order and the first match wins.</summary>
public static class ProviderEvaluator
{
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(10);
    public const string NoData = "no_data";

    static readonly NumberView Blank = new("--", null);

    public static ProviderView Evaluate(string key, ProviderStatus? status, bool fileFresh,
        DateTimeOffset now, Thresholds t)
    {
        if (status is null)
            return new(key, ProviderState.ErrorNoData, "!", Blank, Blank, false, NoData);

        if (status.Error is "token_expired" or "missing_credentials")
            return new(key, ProviderState.Expired, "--", Blank, Blank, false, status.Error);

        if (status.Error is not null && status.FiveHour is null && status.Weekly is null)
            return new(key, ProviderState.ErrorNoData, "!", Blank, Blank, false, status.Error);

        bool stale = !fileFresh || status.Error is not null || status.FetchedAt is null
                     || now - status.FetchedAt.Value >= StaleAfter;
        if (stale)
            return new(key, ProviderState.Stale, null, Gray(status.FiveHour), Gray(status.Weekly), true, status.Error);

        return new(key, ProviderState.Normal, null,
            Colored(status.FiveHour, t), Colored(status.Weekly, t), false, null);
    }

    static NumberView Gray(int? value) => value is { } n ? new($"{n}%", null) : Blank;

    static NumberView Colored(int? value, Thresholds t) =>
        value is { } n ? new($"{n}%", ColorBands.For(n, t)) : Blank;
}

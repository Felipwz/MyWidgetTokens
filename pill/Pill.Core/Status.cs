namespace Pill.Core;

public sealed record ExtraLine(
    string Label,
    int? FiveHour,
    int? Weekly,
    DateTimeOffset? FiveHourResetsAt,
    DateTimeOffset? WeeklyResetsAt);

public sealed record ProviderStatus(
    int? FiveHour,
    int? Weekly,
    DateTimeOffset? FiveHourResetsAt,
    DateTimeOffset? WeeklyResetsAt,
    IReadOnlyList<ExtraLine> Extra,
    DateTimeOffset? FetchedAt,
    string? Error);

public sealed record StatusSnapshot(
    DateTimeOffset? UpdatedAt,
    IReadOnlyDictionary<string, ProviderStatus> Providers);

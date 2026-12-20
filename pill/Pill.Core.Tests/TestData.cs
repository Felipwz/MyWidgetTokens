namespace Pill.Core.Tests;

static class TestData
{
    // status.json real de 2026-12-20, gravado pelo coletor.
    public const string StatusJson = """
        {
          "schema_version": 1,
          "updated_at": "2026-12-20T15:10:50Z",
          "providers": {
            "claude": {
              "five_hour": 26,
              "weekly": 42,
              "five_hour_resets_at": "2026-12-20T18:30:00Z",
              "weekly_resets_at": "2026-12-22T10:00:00Z",
              "extra": [],
              "fetched_at": "2026-12-20T15:10:50Z",
              "error": null
            },
            "antigravity": {
              "five_hour": 0,
              "weekly": 3,
              "five_hour_resets_at": "2026-12-20T20:10:54Z",
              "weekly_resets_at": "2026-12-22T22:48:26Z",
              "extra": [
                {
                  "label": "Claude/GPT",
                  "five_hour": 0,
                  "weekly": 0,
                  "five_hour_resets_at": null,
                  "weekly_resets_at": null
                }
              ],
              "fetched_at": "2026-12-20T15:10:50Z",
              "error": null
            }
          }
        }
        """;

    public static readonly DateTimeOffset FetchedAt = new(2026, 12, 20, 15, 10, 50, TimeSpan.Zero);

    // Fuso fixo UTC-3 sem horário de verão: não depende do banco de fusos da máquina.
    public static readonly TimeZoneInfo Brasilia =
        TimeZoneInfo.CreateCustomTimeZone("BRT", TimeSpan.FromHours(-3), "BRT", "BRT");

    public static ProviderStatus Provider(int? five = 22, int? weekly = 27, string? error = null,
        DateTimeOffset? fetchedAt = null) =>
        new(five, weekly, null, null, [], fetchedAt ?? FetchedAt, error);
}

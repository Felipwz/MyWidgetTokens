using System.Text;

namespace Pill.Core;

public static class TooltipText
{
    public static string Build(StatusSnapshot? snap, IReadOnlyList<ProviderView> views, bool fileFresh,
        DateTimeOffset now, TimeZoneInfo tz)
    {
        var lines = new List<string>();
        foreach (var view in views)
        {
            if (lines.Count > 0) lines.Add("");
            lines.Add(Title(view.Key));
            ProviderStatus? s = null;
            snap?.Providers.TryGetValue(view.Key, out s);
            if (s is not null && (s.FiveHour is not null || s.Weekly is not null))
            {
                var (five, week) = view.Key == "antigravity" ? ("Gemini 5h", "Gemini sem.") : ("5 horas", "Semana");
                lines.Add(Row(five, s.FiveHour, s.FiveHourResetsAt, now, tz));
                lines.Add(Row(week, s.Weekly, s.WeeklyResetsAt, now, tz));
                foreach (var x in s.Extra)
                {
                    lines.Add(Row($"{x.Label} 5h", x.FiveHour, x.FiveHourResetsAt, now, tz));
                    lines.Add(Row($"{x.Label} sem.", x.Weekly, x.WeeklyResetsAt, now, tz));
                }
                lines.Add($"  {TimeText.Ago(s.FetchedAt, now)}");
            }
            if (view.Error is not null) lines.Add($"  ⚠ {ErrorText.Describe(view.Key, view.Error)}");
        }
        if (!fileFresh)
        {
            lines.Add("");
            lines.Add("⚠ não foi possível ler o status.json");
        }
        return string.Join('\n', lines);
    }

    static string Title(string key) => key switch
    {
        "claude" => "Claude",
        "antigravity" => "Antigravity",
        _ => key,
    };

    static string Row(string label, int? percent, DateTimeOffset? reset, DateTimeOffset now, TimeZoneInfo tz) =>
        $"  {label}: {(percent is { } p ? $"{p}%" : "--")} ({TimeText.Reset(reset, now, tz)})";
}

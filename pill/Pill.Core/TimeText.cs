using System.Globalization;

namespace Pill.Core;

public static class TimeText
{
    static readonly string[] Days = ["dom", "seg", "ter", "qua", "qui", "sex", "sáb"];

    public static string Reset(DateTimeOffset? resetsAt, DateTimeOffset now, TimeZoneInfo tz)
    {
        if (resetsAt is not { } reset) return "—";
        if (reset <= now) return "já reiniciou";
        var local = TimeZoneInfo.ConvertTime(reset, tz);
        var today = TimeZoneInfo.ConvertTime(now, tz).Date;
        var hhmm = local.ToString("HH:mm", CultureInfo.InvariantCulture);
        return local.Date == today ? $"reinicia hoje {hhmm}" : $"reinicia {Days[(int)local.DayOfWeek]} {hhmm}";
    }

    public static string Ago(DateTimeOffset? fetchedAt, DateTimeOffset now)
    {
        if (fetchedAt is not { } fetched) return "sem dados";
        var minutes = (int)Math.Floor((now - fetched).TotalMinutes);
        if (minutes < 1) return "atualizado agora";
        if (minutes < 60) return $"atualizado há {minutes} min";
        return $"atualizado há {minutes / 60} h";
    }
}

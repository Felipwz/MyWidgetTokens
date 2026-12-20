using System.Globalization;
using System.Text.Json;

namespace Pill.Core;

/// <summary>Reads status.json (schema v1). Never throws: any problem returns null.</summary>
public static class StatusReader
{
    public const int SchemaVersion = 1;

    public static StatusSnapshot? ReadFile(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return Parse(reader.ReadToEnd());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static StatusSnapshot? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (!root.TryGetProperty("schema_version", out var version)
                || version.ValueKind != JsonValueKind.Number
                || !version.TryGetInt32(out var v) || v != SchemaVersion) return null;
            if (!root.TryGetProperty("providers", out var providers)
                || providers.ValueKind != JsonValueKind.Object) return null;

            var map = new Dictionary<string, ProviderStatus>();
            foreach (var p in providers.EnumerateObject())
            {
                if (p.Value.ValueKind == JsonValueKind.Object) map[p.Name] = ReadProvider(p.Value);
            }
            return new StatusSnapshot(Time(root, "updated_at"), map);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException)
        {
            // JsonException: JSON malformado. InvalidOperationException: escape \uXXXX de surrogate
            // isolado, que o JsonDocument aceita mas falha ao ler como string. ArgumentException:
            // string C# com surrogate isolado, que o JsonDocument.Parse recusa ao transcodificar.
            return null;
        }
    }

    static ProviderStatus ReadProvider(JsonElement e) => new(
        Percent(e, "five_hour"),
        Percent(e, "weekly"),
        Time(e, "five_hour_resets_at"),
        Time(e, "weekly_resets_at"),
        Extras(e),
        Time(e, "fetched_at"),
        Text(e, "error"));

    static IReadOnlyList<ExtraLine> Extras(JsonElement e)
    {
        if (!e.TryGetProperty("extra", out var items) || items.ValueKind != JsonValueKind.Array) return [];
        var list = new List<ExtraLine>();
        foreach (var item in items.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || Text(item, "label") is not { } label) continue;
            list.Add(new ExtraLine(label, Percent(item, "five_hour"), Percent(item, "weekly"),
                Time(item, "five_hour_resets_at"), Time(item, "weekly_resets_at")));
        }
        return list;
    }

    static int? Percent(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
        && v.TryGetInt32(out var n) && n is >= 0 and <= 100 ? n : null;

    static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
        && v.GetString() is { Length: > 0 } s ? s : null;

    static DateTimeOffset? Time(JsonElement e, string name) =>
        Text(e, name) is { } s && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t) ? t : null;
}

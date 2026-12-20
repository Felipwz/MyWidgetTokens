using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pill.Core;

public sealed class PillSettings
{
    public double? Right { get; set; }
    public double? Top { get; set; }
    public double Opacity { get; set; } = 0.85;
    public string Layout { get; set; } = "A";
    public bool Locked { get; set; }
    public int YellowFrom { get; set; } = 50;
    public int RedAbove { get; set; } = 80;
    public string Distro { get; set; } = "Ubuntu-24.04";
    public string CollectorPath { get; set; } = "/home/felipwz/ProjetosPessoais/MyWidgetTokens/collector/main.py";

    [JsonIgnore]
    public Thresholds Thresholds => new(YellowFrom, RedAbove);
}

public static class SettingsStore
{
    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public static PillSettings Load(string path)
    {
        if (!File.Exists(path))
        {
            var fresh = new PillSettings();
            TrySave(path, fresh);
            return fresh;
        }
        try
        {
            return Sanitize(JsonSerializer.Deserialize<PillSettings>(File.ReadAllText(path), Options) ?? new());
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return new PillSettings(); // corrupt file is left alone so the user can fix it by hand
        }
    }

    public static void Save(string path, PillSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings, Options));
        File.Move(tmp, path, overwrite: true);
    }

    public static bool TrySave(string path, PillSettings settings)
    {
        try
        {
            Save(path, settings);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    static PillSettings Sanitize(PillSettings s)
    {
        var d = new PillSettings();
        if (!double.IsFinite(s.Opacity) || s.Opacity < 0.2 || s.Opacity > 1) s.Opacity = d.Opacity;
        if (s.Right is { } r && !double.IsFinite(r)) s.Right = null;
        if (s.Top is { } t && !double.IsFinite(t)) s.Top = null;
        if (s.YellowFrom < 0 || s.RedAbove > 100 || s.YellowFrom > s.RedAbove)
        {
            s.YellowFrom = d.YellowFrom;
            s.RedAbove = d.RedAbove;
        }
        if (s.Layout is not ("A" or "B" or "C")) s.Layout = d.Layout;
        if (string.IsNullOrWhiteSpace(s.Distro)) s.Distro = d.Distro;
        if (string.IsNullOrWhiteSpace(s.CollectorPath)) s.CollectorPath = d.CollectorPath;
        return s;
    }
}

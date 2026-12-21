namespace Pill.Core;

public sealed record AppPaths(string Root)
{
    public static AppPaths Default() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyWidgetTokens"));

    public string StatusFile => Path.Combine(Root, "status.json");
    public string RefreshFile => Path.Combine(Root, "refresh.request");
    public string SettingsFile => Path.Combine(Root, "pill.json");
    public string AppDir => Path.Combine(Root, "app");
    public string CollectorDir => Path.Combine(Root, "collector");

    /// <summary>Asks the collector for an immediate cycle (it polls for this file every 5 s).</summary>
    public bool RequestRefresh()
    {
        try
        {
            Directory.CreateDirectory(Root);
            File.WriteAllText(RefreshFile, "");
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

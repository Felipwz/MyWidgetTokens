using Xunit;

namespace Pill.Core.Tests;

public sealed class CollectorFilesTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    [Fact]
    public void Extracts_embedded_collector_tree_and_overwrites()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "main.py"), "stale");

        var n = CollectorFiles.Extract(typeof(CollectorFilesTests).Assembly, _dir);

        Assert.Equal(2, n);
        Assert.NotEqual("stale", File.ReadAllText(Path.Combine(_dir, "main.py")));
        Assert.True(File.Exists(Path.Combine(_dir, "providers", "x.py")));
    }
}

public class SelfInstallTests
{
    [Theory]
    [InlineData("/home/u/Downloads/MyWidgetTokens.exe", "/home/u/app", true)]
    [InlineData("/home/u/app/MyWidgetTokens.exe", "/home/u/app", false)]
    [InlineData("/home/u/app/MyWidgetTokens.exe", "/home/u/app/", false)]
    [InlineData("/home/u/APP/MyWidgetTokens.exe", "/home/u/app", false)] // Review Focus 4
    public void Installs_only_when_running_outside_app_dir(string exe, string appDir, bool expected)
    {
        Assert.Equal(expected, SelfInstall.NeedsInstall(exe, appDir));
    }
}

using Xunit;

namespace Pill.Core.Tests;

public class RestartBackoffTests
{
    static readonly TimeSpan Quick = TimeSpan.FromSeconds(3);

    [Fact]
    public void Grows_10s_1min_5min_then_stays()
    {
        var b = new RestartBackoff();

        Assert.Equal(TimeSpan.FromSeconds(10), b.NextDelay(Quick));
        Assert.Equal(TimeSpan.FromMinutes(1), b.NextDelay(Quick));
        Assert.Equal(TimeSpan.FromMinutes(5), b.NextDelay(Quick));
        Assert.Equal(TimeSpan.FromMinutes(5), b.NextDelay(Quick));
    }

    [Fact]
    public void Stable_run_resets_to_10s()
    {
        var b = new RestartBackoff();
        b.NextDelay(Quick);
        b.NextDelay(Quick);

        Assert.Equal(TimeSpan.FromSeconds(10), b.NextDelay(RestartBackoff.StableAfter));
        Assert.Equal(TimeSpan.FromMinutes(1), b.NextDelay(Quick));
    }
}

public class CollectorCommandTests
{
    [Fact]
    public void Builds_wsl_command_with_stdin_eof_flag()
    {
        var s = new PillSettings();

        Assert.Equal("wsl.exe", CollectorCommand.FileName);
        Assert.Equal(
            new[] { "-d", "Ubuntu-24.04", "--exec", "python3",
                    "/home/felipwz/ProjetosPessoais/MyWidgetTokens/collector/main.py", "--exit-on-stdin-eof" },
            CollectorCommand.Arguments(s));
    }

    [Fact]
    public void Uses_configured_distro_and_path()
    {
        var s = new PillSettings { Distro = "Other", CollectorPath = "/x/main.py" };

        var args = CollectorCommand.Arguments(s);

        Assert.Equal("Other", args[1]);
        Assert.Equal("/x/main.py", args[4]);
    }
}

public sealed class AppPathsTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [Fact]
    public void Files_live_in_root()
    {
        var p = new AppPaths(_root);

        Assert.Equal(Path.Combine(_root, "status.json"), p.StatusFile);
        Assert.Equal(Path.Combine(_root, "refresh.request"), p.RefreshFile);
        Assert.Equal(Path.Combine(_root, "pill.json"), p.SettingsFile);
    }

    [Fact]
    public void Default_root_is_local_app_data()
    {
        var expected = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyWidgetTokens");

        Assert.Equal(expected, AppPaths.Default().Root);
    }

    [Fact]
    public void RequestRefresh_creates_empty_file_and_folder()
    {
        var p = new AppPaths(_root);

        Assert.True(p.RequestRefresh());
        Assert.Equal("", File.ReadAllText(p.RefreshFile));
    }
}

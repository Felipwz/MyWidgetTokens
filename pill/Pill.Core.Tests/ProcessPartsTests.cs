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

public class CollectorFailureTests
{
    [Theory]
    [InlineData(3, false, "collector_failed")]
    [InlineData(3, true, null)]
    [InlineData(30, false, null)]
    [InlineData(30, true, null)]
    public void Quick_exit_without_status_file_is_a_failure(int seconds, bool statusExists, string? expected)
    {
        Assert.Equal(expected, CollectorFailure.AfterExit(TimeSpan.FromSeconds(seconds), statusExists));
    }
}

public class CollectorCommandTests
{
    [Fact]
    public void Runs_main_py_from_collector_dir_on_default_distro()
    {
        Assert.Equal(
            new[] { "--cd", @"C:\Users\Luiz Felipe\AppData\Local\MyWidgetTokens\collector",
                    "--exec", "python3", "-B", "main.py", "--exit-on-stdin-eof" },
            CollectorCommand.Arguments(@"C:\Users\Luiz Felipe\AppData\Local\MyWidgetTokens\collector"));
    }

    [Theory]
    [InlineData(null, "MWT_STATUS_PATH/p")]
    [InlineData("", "MWT_STATUS_PATH/p")]
    [InlineData("USERPROFILE/p", "USERPROFILE/p:MWT_STATUS_PATH/p")]
    public void Environment_passes_status_path_and_keeps_existing_wslenv(string? existing, string expectedWslEnv)
    {
        var env = CollectorCommand.Environment(@"C:\x\status.json", existing);

        Assert.Equal(@"C:\x\status.json", env["MWT_STATUS_PATH"]);
        Assert.Equal(expectedWslEnv, env["WSLENV"]);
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
        Assert.Equal(Path.Combine(_root, "app"), p.AppDir);
        Assert.Equal(Path.Combine(_root, "collector"), p.CollectorDir);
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

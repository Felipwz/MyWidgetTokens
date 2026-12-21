using Xunit;

namespace Pill.Core.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
    string FilePath => Path.Combine(_dir, "pill.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public void Missing_file_returns_defaults_and_creates_it()
    {
        var s = SettingsStore.Load(FilePath);

        Assert.Null(s.Right);
        Assert.Null(s.Top);
        Assert.Equal(0.85, s.Opacity);
        Assert.Equal("A", s.Layout);
        Assert.False(s.Locked);
        Assert.Equal(new Thresholds(50, 80), s.Thresholds);
        Assert.True(File.Exists(FilePath));
    }

    [Fact]
    public void Round_trips_with_camel_case_keys()
    {
        var s = new PillSettings { Right = 1500.5, Top = 20, Opacity = 0.6, Locked = true };

        SettingsStore.Save(FilePath, s);
        var loaded = SettingsStore.Load(FilePath);

        Assert.Equal(1500.5, loaded.Right);
        Assert.Equal(20d, loaded.Top);
        Assert.Equal(0.6, loaded.Opacity);
        Assert.True(loaded.Locked);
        var raw = File.ReadAllText(FilePath);
        Assert.Contains("\"yellowFrom\"", raw);
        Assert.DoesNotContain("thresholds", raw, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(FilePath + ".tmp"));
    }

    [Fact]
    public void Corrupt_file_gives_defaults_and_is_left_untouched()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ not json");

        var s = SettingsStore.Load(FilePath);

        Assert.Equal(0.85, s.Opacity);
        Assert.Equal("{ not json", File.ReadAllText(FilePath));
    }

    [Fact]
    public void Corrupt_file_is_backed_up_to_bad_before_load_returns_defaults()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ not json");

        SettingsStore.Load(FilePath);

        Assert.Equal("{ not json", File.ReadAllText(FilePath + ".bad"));
        Assert.Equal("{ not json", File.ReadAllText(FilePath));
    }

    [Fact]
    public void Save_after_corrupt_load_keeps_original_bytes_in_bad_file()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ not json");

        var s = SettingsStore.Load(FilePath);
        s.Opacity = 0.6;
        SettingsStore.Save(FilePath, s);

        Assert.Equal("{ not json", File.ReadAllText(FilePath + ".bad"));
        Assert.Equal(0.6, SettingsStore.Load(FilePath).Opacity);
    }

    [Fact]
    public void Valid_file_does_not_create_bad_file()
    {
        SettingsStore.Save(FilePath, new PillSettings { Opacity = 0.6 });

        SettingsStore.Load(FilePath);

        Assert.False(File.Exists(FilePath + ".bad"));
    }

    [Fact]
    public void Invalid_values_fall_back_to_defaults()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, """
            {"opacity": 5, "yellowFrom": 90, "redAbove": 10, "layout": "Z", "distro": " ", "collectorPath": null, "unknown": 1}
            """);

        var s = SettingsStore.Load(FilePath);

        Assert.Equal(0.85, s.Opacity);
        Assert.Equal(new Thresholds(50, 80), s.Thresholds);
        Assert.Equal("A", s.Layout);
    }

    [Fact]
    public void Legacy_distro_and_collector_path_keys_are_ignored_and_dropped_on_save()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, """{"opacity": 0.6, "distro": "Ubuntu-24.04", "collectorPath": "/old/main.py"}""");

        var s = SettingsStore.Load(FilePath);
        SettingsStore.Save(FilePath, s);

        Assert.Equal(0.6, s.Opacity);
        var text = File.ReadAllText(FilePath);
        Assert.DoesNotContain("distro", text);
        Assert.DoesNotContain("collectorPath", text);
    }
}

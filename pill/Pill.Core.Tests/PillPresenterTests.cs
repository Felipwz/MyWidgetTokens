using Xunit;

namespace Pill.Core.Tests;

public class PillPresenterTests
{
    static readonly DateTimeOffset Now = TestData.FetchedAt.AddMinutes(1);

    [Fact]
    public void Builds_present_providers_in_fixed_order()
    {
        var views = PillPresenter.Build(StatusReader.Parse(TestData.StatusJson), true, Now, Thresholds.Default);

        Assert.Equal(new[] { "claude", "antigravity" }, views.Select(v => v.Key));
        Assert.Equal(new NumberView("26%", Band.Green), views[0].FiveHour);
        Assert.Equal(new NumberView("42%", Band.Green), views[0].Weekly);
        Assert.Equal(new NumberView("0%", Band.Green), views[1].FiveHour);
        Assert.Equal(new NumberView("3%", Band.Green), views[1].Weekly);
    }

    [Fact]
    public void No_snapshot_means_no_data_for_everyone()
    {
        var views = PillPresenter.Build(null, false, Now, Thresholds.Default);

        Assert.Equal(new[] { "claude" }, views.Select(v => v.Key));
        Assert.Equal(ProviderEvaluator.NoData, views[0].Error);
    }

    [Fact]
    public void Absent_optional_provider_is_hidden()
    {
        const string json = """{"schema_version": 1, "providers": {"claude": {"five_hour": 1, "weekly": 2, "fetched_at": "2026-12-20T15:10:50Z"}}}""";

        var views = PillPresenter.Build(StatusReader.Parse(json), true, Now, Thresholds.Default);

        Assert.Equal(new[] { "claude" }, views.Select(v => v.Key));
        Assert.Equal(ProviderState.Normal, views[0].State);
    }

    [Fact]
    public void Old_antigravity_entry_stays_visible_as_stale()
    {
        var views = PillPresenter.Build(StatusReader.Parse(TestData.StatusJson), true,
            TestData.FetchedAt.AddHours(2), Thresholds.Default);

        Assert.Equal(ProviderState.Stale, views.Single(v => v.Key == "antigravity").State);
    }

    [Fact]
    public void Collector_failure_replaces_no_data_text()
    {
        var views = PillPresenter.Build(null, false, Now, Thresholds.Default, CollectorFailure.WslMissing);

        Assert.Equal("wsl_missing", views[0].Error);
    }
}

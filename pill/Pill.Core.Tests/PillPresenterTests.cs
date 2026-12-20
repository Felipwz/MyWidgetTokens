using Xunit;

namespace Pill.Core.Tests;

public class PillPresenterTests
{
    static readonly DateTimeOffset Now = TestData.FetchedAt.AddMinutes(1);

    [Fact]
    public void Builds_both_providers_in_fixed_order()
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

        Assert.All(views, v => Assert.Equal(ProviderState.ErrorNoData, v.State));
    }

    [Fact]
    public void Missing_provider_entry_is_no_data()
    {
        const string json = """{"schema_version": 1, "providers": {"claude": {"five_hour": 1, "weekly": 2, "fetched_at": "2026-12-20T15:10:50Z"}}}""";

        var views = PillPresenter.Build(StatusReader.Parse(json), true, Now, Thresholds.Default);

        Assert.Equal(ProviderState.Normal, views[0].State);
        Assert.Equal(ProviderState.ErrorNoData, views[1].State);
    }
}

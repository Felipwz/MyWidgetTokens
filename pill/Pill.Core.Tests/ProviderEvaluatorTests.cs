using Xunit;

namespace Pill.Core.Tests;

public class ProviderEvaluatorTests
{
    static readonly DateTimeOffset Now = TestData.FetchedAt.AddMinutes(1);

    static ProviderView Eval(ProviderStatus? s, bool fresh = true, DateTimeOffset? now = null) =>
        ProviderEvaluator.Evaluate("claude", s, fresh, now ?? Now, Thresholds.Default);

    [Fact]
    public void Normal_colors_each_number_on_its_own()
    {
        var v = Eval(TestData.Provider(22, 64));

        Assert.Equal(ProviderState.Normal, v.State);
        Assert.Null(v.Symbol);
        Assert.Equal(new NumberView("22%", Band.Green), v.FiveHour);
        Assert.Equal(new NumberView("64%", Band.Yellow), v.Weekly);
        Assert.False(v.ShowClock);
        Assert.Null(v.Error);
    }

    [Theory]
    [InlineData("token_expired")]
    [InlineData("missing_credentials")]
    public void Expired_wins_even_with_old_values(string code)
    {
        var v = Eval(TestData.Provider(22, 27, code));

        Assert.Equal(ProviderState.Expired, v.State);
        Assert.Equal("--", v.Symbol);
        Assert.Equal(code, v.Error);
    }

    [Fact]
    public void Error_without_any_value_shows_bang()
    {
        var v = Eval(TestData.Provider(null, null, "schema"));

        Assert.Equal(ProviderState.ErrorNoData, v.State);
        Assert.Equal("!", v.Symbol);
        Assert.Equal("schema", v.Error);
    }

    [Fact]
    public void Error_with_previous_values_is_stale_and_gray()
    {
        var v = Eval(TestData.Provider(64, 41, "rate_limited"));

        Assert.Equal(ProviderState.Stale, v.State);
        Assert.Null(v.Symbol);
        Assert.Equal(new NumberView("64%", null), v.FiveHour);
        Assert.Equal(new NumberView("41%", null), v.Weekly);
        Assert.True(v.ShowClock);
        Assert.Equal("rate_limited", v.Error);
    }

    [Fact]
    public void Stale_threshold_is_ten_minutes()
    {
        var s = TestData.Provider();

        Assert.Equal(ProviderState.Normal,
            Eval(s, now: TestData.FetchedAt + TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(1)).State);
        Assert.Equal(ProviderState.Stale, Eval(s, now: TestData.FetchedAt + TimeSpan.FromMinutes(10)).State);
    }

    [Fact]
    public void Unreadable_file_marks_stale_without_error()
    {
        var v = Eval(TestData.Provider(), fresh: false);

        Assert.Equal(ProviderState.Stale, v.State);
        Assert.Null(v.Error);
    }

    [Fact]
    public void Missing_fetched_at_is_stale()
    {
        var v = Eval(new ProviderStatus(22, 27, null, null, [], null, null));

        Assert.Equal(ProviderState.Stale, v.State);
    }

    [Fact]
    public void One_missing_number_shows_dashes()
    {
        var v = Eval(TestData.Provider(22, null));

        Assert.Equal(new NumberView("--", null), v.Weekly);
    }

    [Fact]
    public void Missing_provider_is_error_without_data()
    {
        var v = Eval(null);

        Assert.Equal(ProviderState.ErrorNoData, v.State);
        Assert.Equal("!", v.Symbol);
        Assert.Equal(ProviderEvaluator.NoData, v.Error);
    }
}

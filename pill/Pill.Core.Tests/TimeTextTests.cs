using Xunit;

namespace Pill.Core.Tests;

public class TimeTextTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 20, 15, 11, 50, TimeSpan.Zero); // dom 12:11 em Brasília

    static DateTimeOffset Utc(int day, int hour, int minute) => new(2026, 12, day, hour, minute, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(20, 18, 30, "reinicia hoje 15:30")]
    [InlineData(22, 10, 0, "reinicia ter 07:00")]
    [InlineData(21, 2, 30, "reinicia hoje 23:30")]   // amanhã em UTC, hoje no horário local
    [InlineData(21, 3, 30, "reinicia seg 00:30")]
    public void Reset_uses_local_time(int day, int hour, int minute, string expected)
    {
        Assert.Equal(expected, TimeText.Reset(Utc(day, hour, minute), Now, TestData.Brasilia));
    }

    [Fact]
    public void Reset_without_time_is_dash()
    {
        Assert.Equal("—", TimeText.Reset(null, Now, TestData.Brasilia));
    }

    [Fact]
    public void Reset_in_the_past_says_so()
    {
        Assert.Equal("já reiniciou", TimeText.Reset(Now.AddMinutes(-1), Now, TestData.Brasilia));
    }

    [Theory]
    [InlineData(30, "atualizado agora")]
    [InlineData(60, "atualizado há 1 min")]
    [InlineData(59 * 60 + 59, "atualizado há 59 min")]
    [InlineData(60 * 60, "atualizado há 1 h")]
    [InlineData(125 * 60, "atualizado há 2 h")]
    [InlineData(-90, "atualizado agora")]            // relógio adiantado no coletor
    public void Ago(int secondsAgo, string expected)
    {
        Assert.Equal(expected, TimeText.Ago(Now.AddSeconds(-secondsAgo), Now));
    }

    [Fact]
    public void Ago_without_time()
    {
        Assert.Equal("sem dados", TimeText.Ago(null, Now));
    }
}

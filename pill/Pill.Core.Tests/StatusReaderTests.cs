using Xunit;

namespace Pill.Core.Tests;

public class StatusReaderTests
{
    [Fact]
    public void Parses_real_status_file()
    {
        var snap = StatusReader.Parse(TestData.StatusJson);

        Assert.NotNull(snap);
        Assert.Equal(TestData.FetchedAt, snap.UpdatedAt);
        var claude = snap.Providers["claude"];
        Assert.Equal(26, claude.FiveHour);
        Assert.Equal(42, claude.Weekly);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 18, 30, 0, TimeSpan.Zero), claude.FiveHourResetsAt);
        Assert.Equal(TimeSpan.Zero, claude.FiveHourResetsAt!.Value.Offset);
        Assert.Empty(claude.Extra);
        Assert.Null(claude.Error);
        var extra = Assert.Single(snap.Providers["antigravity"].Extra);
        Assert.Equal(new ExtraLine("Claude/GPT", 0, 0, null, null), extra);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{\"schema_version\": 1, \"providers\": {")]            // truncado
    [InlineData("[]")]                                                   // raiz não é objeto
    [InlineData("{\"schema_version\": 2, \"providers\": {}}")]           // versão desconhecida
    [InlineData("{\"schema_version\": \"1\", \"providers\": {}}")]       // versão como texto
    [InlineData("{\"schema_version\": 1}")]                              // sem providers
    [InlineData("{\"schema_version\": 1, \"providers\": []}")]           // providers não é objeto
    public void Invalid_documents_return_null(string? json)
    {
        Assert.Null(StatusReader.Parse(json));
    }

    [Theory]
    [InlineData("\"22\"")]
    [InlineData("22.5")]
    [InlineData("-1")]
    [InlineData("101")]
    [InlineData("null")]
    [InlineData("true")]
    public void Bad_percent_becomes_null(string value)
    {
        var json = $$$$"""{"schema_version": 1, "providers": {"claude": {"five_hour": {{{{value}}}}, "weekly": 5}}}""";

        var claude = StatusReader.Parse(json)!.Providers["claude"];

        Assert.Null(claude.FiveHour);
        Assert.Equal(5, claude.Weekly);
    }

    [Fact]
    public void Tolerates_bad_fields_inside_a_provider()
    {
        const string json = """
            {"schema_version": 1, "providers": {
              "claude": {"weekly": 7, "extra": "nope", "fetched_at": "ontem", "error": ""},
              "antigravity": {"extra": [1, {"five_hour": 3}, {"label": "X", "weekly": 9}]},
              "junk": 5
            }}
            """;

        var snap = StatusReader.Parse(json)!;

        var claude = snap.Providers["claude"];
        Assert.Equal(7, claude.Weekly);
        Assert.Empty(claude.Extra);
        Assert.Null(claude.FetchedAt);
        Assert.Null(claude.Error);
        var extra = Assert.Single(snap.Providers["antigravity"].Extra);
        Assert.Equal(new ExtraLine("X", null, 9, null, null), extra);
        Assert.False(snap.Providers.ContainsKey("junk"));
    }

    [Fact]
    public void Keeps_error_code()
    {
        const string json = """{"schema_version": 1, "providers": {"claude": {"five_hour": 1, "error": "rate_limited"}}}""";

        Assert.Equal("rate_limited", StatusReader.Parse(json)!.Providers["claude"].Error);
    }

    [Theory]
    [InlineData("{\"schema_version\": 1, \"providers\": {\"claude\": {\"error\": \"\\ud800\"}}}")]
    [InlineData("{\"schema_version\": 1, \"updated_at\": \"\\ud800\", \"providers\": {}}")]
    [InlineData("{\"schema_version\": 1, \"providers\": {\"\\ud800\": {\"weekly\": 1}}}")]
    public void Unpaired_surrogate_escape_returns_null(string json)
    {
        Assert.Null(StatusReader.Parse(json));
    }

    [Fact]
    public void Lone_surrogate_in_input_string_returns_null()
    {
        // O próprio texto C# contém um surrogate isolado dentro de uma string JSON válida.
        const string json = "{\"schema_version\": 1, \"providers\": {\"c\ud800\": {}}}";

        Assert.Null(StatusReader.Parse(json));
    }

    [Fact]
    public void ReadFile_with_unpaired_surrogate_escape_returns_null()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, "{\"schema_version\": 1, \"providers\": {\"claude\": {\"error\": \"\\ud800\"}}}");
        try
        {
            Assert.Null(StatusReader.ReadFile(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ReadFile_missing_returns_null()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "status.json");

        Assert.Null(StatusReader.ReadFile(path));
    }

    [Fact]
    public void ReadFile_reads_valid_file()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, TestData.StatusJson);
        try
        {
            Assert.Equal(42, StatusReader.ReadFile(path)!.Providers["claude"].Weekly);
        }
        finally
        {
            File.Delete(path);
        }
    }
}

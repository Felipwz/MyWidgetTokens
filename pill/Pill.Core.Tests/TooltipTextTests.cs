using Xunit;

namespace Pill.Core.Tests;

public class TooltipTextTests
{
    static string Build(StatusSnapshot? snap, bool fresh, DateTimeOffset now) =>
        TooltipText.Build(snap, PillPresenter.Build(snap, fresh, now, Thresholds.Default), fresh, now, TestData.Brasilia);

    [Fact]
    public void Normal_tooltip_lists_windows_resets_and_extras()
    {
        var snap = StatusReader.Parse(TestData.StatusJson);

        var text = Build(snap, true, TestData.FetchedAt.AddMinutes(1));

        Assert.Equal(
            "Claude\n" +
            "  5 horas: 26% (reinicia hoje 15:30)\n" +
            "  Semana: 42% (reinicia ter 07:00)\n" +
            "  atualizado há 1 min\n" +
            "\n" +
            "Antigravity\n" +
            "  Gemini 5h: 0% (reinicia hoje 17:10)\n" +
            "  Gemini sem.: 3% (reinicia ter 19:48)\n" +
            "  Claude/GPT 5h: 0% (—)\n" +
            "  Claude/GPT sem.: 0% (—)\n" +
            "  atualizado há 1 min",
            text);
    }

    [Fact]
    public void Problems_are_explained()
    {
        var snap = new StatusSnapshot(TestData.FetchedAt, new Dictionary<string, ProviderStatus>
        {
            ["claude"] = TestData.Provider(64, 41, "rate_limited"),
            ["antigravity"] = TestData.Provider(null, null, "missing_credentials"),
        });

        var text = Build(snap, true, TestData.FetchedAt.AddMinutes(23));

        Assert.Equal(
            "Claude\n" +
            "  5 horas: 64% (—)\n" +
            "  Semana: 41% (—)\n" +
            "  atualizado há 23 min\n" +
            "  ⚠ limite de consultas — tentando de novo mais tarde\n" +
            "\n" +
            "Antigravity\n" +
            "  ⚠ faça login com agy para ver o uso",
            text);
    }

    [Fact]
    public void Unreadable_file_adds_footer()
    {
        var text = Build(null, false, TestData.FetchedAt);

        Assert.EndsWith("\n\n⚠ não foi possível ler o status.json", text);
        Assert.Contains("⚠ sem dados ainda (o coletor está rodando?)", text);
    }
}

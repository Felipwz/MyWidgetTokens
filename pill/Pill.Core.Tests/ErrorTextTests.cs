using Xunit;

namespace Pill.Core.Tests;

public class ErrorTextTests
{
    [Theory]
    [InlineData("claude", "token_expired", "token expirado — abra o Claude Code")]
    [InlineData("claude", "missing_credentials", "faça login no Claude Code")]
    [InlineData("antigravity", "token_expired", "faça login com agy para ver o uso")]
    [InlineData("antigravity", "missing_credentials", "faça login com agy para ver o uso")]
    [InlineData("claude", "rate_limited", "limite de consultas — tentando de novo mais tarde")]
    [InlineData("claude", "timeout", "tempo esgotado na consulta")]
    [InlineData("claude", "network", "sem rede")]
    [InlineData("claude", "schema", "resposta em formato inesperado")]
    [InlineData("antigravity", "cli_missing", "comando agy não encontrado")]
    [InlineData("claude", "internal", "erro interno do coletor")]
    [InlineData("claude", "wsl_missing", "WSL não instalado")]
    [InlineData("claude", "collector_failed", "coletor não iniciou: confira se o WSL está instalado e python3 --version (≥ 3.10) na distro padrão")]
    [InlineData("claude", "no_data", "sem dados ainda (o coletor está rodando?)")]
    [InlineData("claude", "http_503", "erro HTTP 503")]
    [InlineData("claude", "weird", "erro: weird")]
    public void Describes_codes(string provider, string code, string expected)
    {
        Assert.Equal(expected, ErrorText.Describe(provider, code));
    }
}

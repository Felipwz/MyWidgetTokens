namespace Pill.Core;

public static class ErrorText
{
    public static string Describe(string providerKey, string code) => (providerKey, code) switch
    {
        ("antigravity", "token_expired" or "missing_credentials") => "faça login com agy para ver o uso",
        (_, "token_expired") => "token expirado — abra o Claude Code",
        (_, "missing_credentials") => "faça login no Claude Code",
        (_, "rate_limited") => "limite de consultas — tentando de novo mais tarde",
        (_, "timeout") => "tempo esgotado na consulta",
        (_, "network") => "sem rede",
        (_, "schema") => "resposta em formato inesperado",
        (_, "cli_missing") => "comando agy não encontrado",
        (_, "internal") => "erro interno do coletor",
        (_, CollectorFailure.WslMissing) => "WSL não instalado",
        (_, CollectorFailure.CollectorFailed) => "coletor não iniciou: confira se o WSL está instalado e python3 --version (≥ 3.10) na distro padrão",
        (_, ProviderEvaluator.NoData) => "sem dados ainda (o coletor está rodando?)",
        _ when code.StartsWith("http_", StringComparison.Ordinal) => $"erro HTTP {code[5..]}",
        _ => $"erro: {code}",
    };
}

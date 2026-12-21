# MyWidgetTokens

Uma pílula pequena, sempre visível no Windows, que mostra **quanto você já usou do limite do Claude**: a janela de 5 horas e a semanal.

```
 42% · 63%        ← 5 horas · semana
```

Cada número muda de cor conforme o uso. Passe o mouse para ver o detalhe e a hora em que cada limite zera.

- Mostra **só o seu uso, em %**. Sem custo em dinheiro, sem nada centralizado.
- O Antigravity aparece junto, mas só se você tiver o `agy` no WSL.
- A única chamada de rede vai para `api.anthropic.com`.

---

## Instalar (2 minutos)

### 1. Confira os pré-requisitos

| Precisa de | Como conferir |
|---|---|
| Windows 11 com **WSL2** | `wsl --status` no PowerShell |
| **Claude Code logado dentro do WSL** (conta de assinatura) | no WSL, rode `claude` e faça login |
| **Python 3.10 ou mais novo** na distro padrão do WSL | no WSL, `python3 --version` |

### 2. Baixe e abra

1. Baixe o **`MyWidgetTokens.exe`** no link que o autor compartilhou com o time.
2. Dê dois cliques.
3. O Windows vai avisar "O Windows protegeu o computador" (o `.exe` não tem assinatura digital). Clique em **Mais informações → Executar assim mesmo**.

Pronto. Na primeira vez a pílula se instala sozinha e passa a abrir junto com o Windows.

> **Segurança:** o coletor embutido lê o token do Claude Code no seu WSL para consultar o seu uso. Baixe o `.exe` só de quem você confia.

---

## Usar

| Ação | Como |
|---|---|
| Mover | Arraste com o botão esquerdo. A posição fica salva. |
| Ver detalhes | Passe o mouse sobre a pílula. |
| Atualizar agora | Ícone da bandeja → **Atualizar agora** |
| Mudar opacidade / fixar posição | Ícone da bandeja |
| Fechar | Ícone da bandeja → **Sair** |
| Abrir de novo | Tecle Windows e digite `MyWidgetTokens` |

### Cores

| Cor | Significa |
|---|---|
| 🟢 Verde | menos de 50% usado |
| 🟡 Amarelo | 50% a 80% |
| 🔴 Vermelho | mais de 80% |
| ⚪ Cinza com 🕒 | dado velho (10 min ou mais) ou último valor conhecido após um erro |
| `--` | token expirado ou sem login |
| `!` | erro e nenhum dado |

---

## Deu problema?

Passe o mouse na pílula: ela diz o motivo em uma linha.

| Mensagem | O que fazer |
|---|---|
| `faça login no Claude Code` | No WSL, rode `claude` e faça login. |
| `token expirado — abra o Claude Code` | Abra o `claude` no WSL uma vez para renovar. |
| `coletor não iniciou: confira se o WSL está instalado e python3 --version (≥ 3.10)...` | Instale o WSL e confira `python3 --version` na distro **padrão** (o `/usr/bin/python3`, não o do pyenv/conda). |
| `WSL não instalado` | Instale o WSL: `wsl --install` no PowerShell como administrador. |
| `sem rede` / `limite de consultas` | Temporário. Ela tenta de novo sozinha. |

## Atualizar e remover

- **Atualizar:** abra o `.exe` novo. Ele substitui o antigo.
- **Remover:** **Sair** na bandeja, apague `%LOCALAPPDATA%\MyWidgetTokens` e o atalho `MyWidgetTokens` no Menu Iniciar e em `shell:startup` (para só desligar o início automático, apague apenas o da Inicialização).

---

## Para quem desenvolve

```
pill/       app Windows (WPF, .NET 10): a pílula
collector/  coletor Python que roda no WSL e grava o status.json
docs/       specs e planos
```

- Pílula: [`pill/README.md`](pill/README.md). Testes: `dotnet test pill/Pill.Core.Tests` (no WSL).
- Coletor: [`collector/README.md`](collector/README.md). Testes: `python3 -m unittest discover -s collector/tests -t collector -v`.
- Gerar o `.exe` (com o coletor embutido): `pill/publish.sh` → `pill/publish/MyWidgetTokens.exe`.
- Como a instalação funciona: [`docs/superpowers/specs/2026-12-20-team-install-design.md`](docs/superpowers/specs/2026-12-20-team-install-design.md).

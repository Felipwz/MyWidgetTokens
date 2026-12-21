# MyWidgetTokens — Pílula de uso de limites (Claude + Antigravity)

- **Data:** 2026-12-18
- **Status:** design aprovado em conversa; visual validado com mockup (`docs/design/pill-mockup.html`) em 2026-12-20
- **Ambiente-alvo:** Windows 11 (usuário `lfsouza`) + WSL2 `Ubuntu-24.04` (usuário `felipwz`)
  > **Substituído por `2026-12-20-team-install-design.md`:** qualquer usuário Windows e qualquer distro WSL2, com Claude Code logado dentro do WSL e Python ≥ 3.10.
- **Revisão 2026-12-20 (Plano 2):** .NET 8 → .NET 10 (fim de suporte do 8 em 10/11/2026); coletor ganha `--exit-on-stdin-eof`; pílula com instância única; tooltip em texto simples até o Plano 3; com `status.json` ausente/ilegível e SEM dado anterior o provedor mostra `!` (erro sem dado, código `no_data`), com dado anterior mostra cinza + relógio (defasado).

## 1. Objetivo

Mostrar **sempre visível** na tela, sem clicar, quanto do limite de uso já foi consumido em cada provedor de IA:

- **Claude (plano Team):** % da janela de 5 horas e % da janela semanal.
- **Antigravity:** % das janelas de 5 horas e semanal do grupo Gemini; grupo Claude/GPT no detalhe.

Hoje esses números existem no Orca (painel) e no Claude Desktop (menu de clique direito na bandeja), mas exigem ação para ver.

## 2. Requisitos de segurança (não negociáveis)

O motivo de construir em vez de usar widget de terceiros é não expor credenciais a código não auditado.

1. **Nenhuma credencial nova.** Só se usam credenciais que o Claude Code e o Antigravity já guardam na máquina.
2. **Claude:** o coletor lê **apenas** o campo `claudeAiOauth.accessToken` de `~/.claude/.credentials.json`. O arquivo também contém tokens de conectores MCP (`mcpOAuth.*`) e o `refreshToken`; esses nunca são lidos para variáveis nem repassados.
3. **Proibido renovar token.** O coletor nunca usa `refreshToken`. Renovar rotaciona a credencial e deslogaria o Claude Code. Token expirado → estado `token_expired`, aguardando o Claude Code renovar.
4. **Antigravity:** o coletor **não lê** nenhum arquivo de token. Usa o comando oficial `agy usage --output-format json`, que faz a autenticação sozinho.
5. **Destinos de rede:** o código do coletor só faz requisições a `https://api.anthropic.com`. O `agy` faz a própria comunicação com o Google; o coletor não participa dela.
6. **Token nunca aparece** em `status.json`, logs, mensagens de erro ou exceções. Coberto por teste automatizado.
7. **A pílula (Windows) não tem acesso a segredo nem faz chamada de rede.** Só lê `status.json`.
8. **Coletor só com biblioteca padrão do Python** (sem `pip install`), para ser auditável em minutos e sem risco de cadeia de suprimentos.

## 3. Arquitetura

```
WSL Ubuntu-24.04                                   Windows 11
┌──────────────────────────────────┐              ┌──────────────────────────────┐
│ collector/  (Python 3.12, stdlib)│              │ pill/  (C# .NET 10, WPF)     │
│                                  │              │                              │
│ providers/claude.py ── HTTPS ──► api.anthropic  │ inicia o coletor via wsl.exe │
│ providers/antigravity.py ─► agy  │ status.json  │ lê status.json a cada 5 s    │
│ main.py: loop, backoff, escrita  │ ───────────► │ desenha pílula transparente  │
│          atômica do JSON         │ (só números) │ ícone de bandeja (menu)      │
└──────────────────────────────────┘              └──────────────────────────────┘
```

Caminho do contrato:
- Windows: `C:\Users\lfsouza\AppData\Local\MyWidgetTokens\status.json`
- WSL: `/mnt/c/Users/lfsouza/AppData/Local/MyWidgetTokens/status.json`

> **Substituído por `2026-12-20-team-install-design.md`:** o usuário não é mais fixo. A pílula passa `%LOCALAPPDATA%\MyWidgetTokens\status.json` ao coletor pela variável `MWT_STATUS_PATH` (via `WSLENV`).

### Alternativas descartadas

- **App único no Windows lendo tokens via `\\wsl$`:** a camada de interface passaria a segurar segredos.
- **Usar o login do Claude Desktop:** token protegido por DPAPI/safeStorage; frágil e invasivo.
- **Ler dados internos do Orca:** sem API pública; formato muda a cada versão.
- **Claude via payload `rate_limits` da statusLine:** zero credencial, mas só atualiza com o Claude Code em uso (uso pelo Desktop não aparece) e a statusLine já é disputada por `claude-hud` e Orca. Fica como plano B se o endpoint for bloqueado.
- **Ícone de bandeja como exibição principal:** quadrado de 16–24 px não comporta logo + dois percentuais.
- **Embutir na barra de tarefas (`SetParent` em `Shell_TrayWnd`):** não suportado; quebra com atualizações do Windows.
- **Widget no papel de parede:** fica atrás de janelas maximizadas.

## 4. Coletor (WSL)

### 4.1 Interface de provedor

Cada provedor é um módulo com uma função:

```python
def fetch() -> ProviderResult: ...
```

`ProviderResult` (dataclass):

| campo | tipo | significado |
|---|---|---|
| `five_hour` | `int \| None` | % usado da janela de 5h (0–100) |
| `weekly` | `int \| None` | % usado da janela semanal (0–100) |
| `five_hour_resets_at` | `str \| None` | ISO-8601 UTC |
| `weekly_resets_at` | `str \| None` | ISO-8601 UTC |
| `extra` | `list[dict]` | linhas adicionais para o tooltip (ex.: grupo Claude/GPT do Antigravity) |
| `error` | `str \| None` | `null`, `token_expired`, `missing_credentials`, `rate_limited`, `http_<código>`, `timeout`, `network`, `schema`, `cli_missing`, `internal` (exceção inesperada; mensagem nunca logada) |

A conversão "resposta bruta → `ProviderResult`" fica em função pura `parse(raw) -> ProviderResult`, separada da E/S, para ser testada com fixtures.

### 4.2 Provedor Claude

- **Requisição:** `GET https://api.anthropic.com/api/oauth/usage`, `Authorization: Bearer <accessToken>`, timeout 10 s, `User-Agent: MyWidgetTokens/0.1` (honesto; não imita o Claude Code).
- **Confirmado em 2026-12-20** (chamada real): responde 200 com o `User-Agent` honesto e sem cabeçalho `anthropic-beta`. Campos usados: `five_hour.utilization` / `seven_day.utilization` (float 0–100) e `*.resets_at` (ISO-8601 com offset). Demais campos ignorados.
- **Leitura do token:** abre o arquivo, extrai só `claudeAiOauth.accessToken` e `claudeAiOauth.expiresAt`. Se `expiresAt` já passou, não chama a API: devolve `token_expired`.
- **Erros:**
  - `401` → `token_expired`; não tenta de novo até o `mtime` do arquivo de credenciais mudar.
  - `429` → `rate_limited`; backoff exponencial 3 → 6 → 12 → 24 → 30 min (teto); volta a 3 min no primeiro sucesso.
  - `5xx`, timeout, erro de rede → `http_<código>` / `timeout` / `network`; tenta no próximo ciclo normal.
  - JSON sem os campos esperados → `schema`.

### 4.3 Provedor Antigravity

- **Comando:** `agy usage --output-format json` (verificado com `agy` 1.5.31), timeout 30 s, ambiente com `AGY_CLI_DISABLE_AUTO_UPDATE=true`. Como `wsl.exe --exec` não carrega o perfil do shell, procurar `agy` no `PATH` e, em seguida, em `~/.local/bin/agy`.
- **Formato** (verificado): `command.data.groups[]`, cada grupo com `name` e `buckets[]`; cada bucket com `window` (`"5h"` | `"weekly"`), `remaining_fraction` (0–1) e `reset_time` (ISO-8601; **ausente** quando a janela não foi usada).
- **Mapeamento:** uso % = `round((1 - remaining_fraction) * 100)`.
  - Grupo cujo `name` começa com `Gemini` → `five_hour` / `weekly` (vai para a pílula).
  - Demais grupos (hoje `Claude and GPT models`) → `extra` (vai para o tooltip).
- **Erros:** `agy` ausente → `cli_missing`; timeout → `timeout`; `status != "SUCCESS"` ou formato inesperado → `schema`; saída indicando login ausente → `missing_credentials`.

### 4.4 Loop principal (`main.py`)

- Ciclo a cada **180 s** (por provedor, respeitando o backoff individual).
- Verifica a cada 5 s se existe o arquivo `refresh.request` ao lado do `status.json`; se existir, apaga e executa um ciclo imediato (botão "Atualizar agora" da pílula). Mesmo assim respeita o backoff de `rate_limited`.
- Provedores são independentes: falha em um não impede o outro.
- **Escrita atômica:** grava `status.json.tmp` no mesmo diretório e faz `os.replace` para `status.json`.
- Log em stderr, só com nome do provedor, código de erro e duração. Nunca conteúdo de resposta nem cabeçalhos.
- Encerra de forma limpa com SIGTERM/SIGINT.

### 4.5 Contrato `status.json` (versão 1)

```json
{
  "schema_version": 1,
  "updated_at": "2026-12-18T12:53:00Z",
  "providers": {
    "claude": {
      "five_hour": 22, "weekly": 27,
      "five_hour_resets_at": "2026-12-18T16:20:00Z",
      "weekly_resets_at": "2026-12-22T10:00:00Z",
      "extra": [],
      "fetched_at": "2026-12-18T12:53:00Z",
      "error": null
    },
    "antigravity": {
      "five_hour": 0, "weekly": 3,
      "five_hour_resets_at": "2026-12-18T23:56:08Z",
      "weekly_resets_at": "2026-12-22T22:48:26Z",
      "extra": [{"label": "Claude/GPT", "five_hour": 0, "weekly": 0}],
      "fetched_at": "2026-12-18T12:53:00Z",
      "error": null
    }
  }
}
```

Em caso de erro, o provedor mantém os últimos valores bons e o `fetched_at` deles, preenchendo `error`. Assim a pílula mostra o último dado conhecido como desatualizado em vez de apagar.

## 5. Pílula (Windows)

### 5.1 Projetos

- `pill/Pill.Core` (`net10.0`, sem WPF): leitura e validação do `status.json`, regras de cor, detecção de desatualizado, textos de tooltip. **Testável no Linux.**
- `pill/Pill.App` (`net10.0-windows`, WPF + `UseWindowsForms` para o `NotifyIcon`): janela, bandeja, inicialização do coletor.
- `pill/Pill.Core.Tests` (xUnit, `net10.0`): roda no WSL com `dotnet test`.

### 5.2 Janela

- `WindowStyle=None`, `AllowsTransparency=True`, fundo escuro arredondado, opacidade padrão **0,85** (configurável).
- `Topmost=True`, reafirmado a cada 2 s, porque o Windows às vezes põe a barra de tarefas por cima ao ser clicada.
- Sem entrada na barra de tarefas (`ShowInTaskbar=False`).
- Arrastável com o botão esquerdo; ao soltar, salva a **borda direita** e o topo (âncora à direita: ao mudar de largura, a pílula cresce para a esquerda e não sai da tela).
- Conteúdo (layout **A — compacto**, entregue primeiro): `[logo Claude] 22%·27%   [logo Antigravity] 0%·3%` (5h·semana).
- Layouts **B — com rótulos** (`5h 22% sem 27%`) e **C — com barrinhas** entram na Fase 5. Os três são `DataTemplate`s sobre o mesmo `ViewModel`; a lógica não muda por layout. Referência visual: `docs/design/pill-mockup.html`.
- Números com largura fixa (tabular) para a pílula não mudar de largura com o valor.
- Logos: ícones simples embutidos como recurso (SVG/PNG pequeno).
- **Esconde automaticamente em tela cheia** (jogo, apresentação, vídeo), via `SHQueryUserNotificationState`.

### 5.3 Estados por provedor

Avaliados nesta ordem (o primeiro que casar vence):

| # | Estado | Regra | Visual |
|---|---|---|---|
| 1 | Token expirado | `error` é `token_expired` ou `missing_credentials` | `--` cinza; tooltip: "abra o Claude Code" / "faça login com `agy`" |
| 2 | Erro sem dado | outro `error` e nenhum valor anterior (`five_hour` e `weekly` nulos) | `!` cinza; tooltip com o código |
| 3 | Desatualizado | `fetched_at` há 10 min ou mais, ou `status.json` ausente/ilegível, ou `error` com valores anteriores | últimos números em cinza + 🕒; tooltip com o código de erro, se houver |
| 4 | Normal | demais casos | **cada número com a própria cor**: verde < 50%, amarelo 50–80%, vermelho > 80% |

Tooltip ao passar o mouse: para cada provedor, % de 5h e semanal, horário de reset no fuso local ("reinicia às 13:20", "reinicia seg 07:00"), linhas `extra` e "atualizado há X min".

### 5.4 Ícone de bandeja

Menu: **Atualizar agora** (cria `refresh.request`), **Opacidade** (60/70/85/100%), **Fixar posição** (desliga o arraste), **Layout › A / B / C** (Fase 5), **Sair** (encerra pílula e coletor).

### 5.5 Inicialização do coletor

> **Substituído por `2026-12-20-team-install-design.md` (seção 4.3):** o coletor vem embutido no `.exe`, é extraído para `%LOCALAPPDATA%\MyWidgetTokens\collector\` e iniciado com `wsl.exe --cd <pasta> --exec python3 -B main.py --exit-on-stdin-eof`, na distro padrão. O texto abaixo é o histórico.

A pílula inicia o coletor como processo filho:

```
wsl.exe -d Ubuntu-24.04 --exec python3 /home/felipwz/ProjetosPessoais/MyWidgetTokens/collector/main.py --exit-on-stdin-eof
```

- Se o processo filho morrer, reinicia com backoff (10 s → 1 min → 5 min).
- Ao sair, encerra o filho.
- A pílula segura o stdin do coletor aberto (pipe). Com `--exit-on-stdin-eof`, o coletor encerra quando o stdin fecha — inclusive se a pílula morrer sem chance de limpar. Isso evita coletores órfãos no WSL.
- stdout/stderr do coletor são lidos e descartados (sem isso o pipe enche e o coletor trava).
- Instância única (mutex `Local\MyWidgetTokens.Pill`): abrir a pílula de novo não cria segundo coletor.
- A pílula não lê nada da saída do coletor além do código de término; o contrato é só o `status.json`.
- Um único ponto de auto-início: atalho da pílula na pasta Inicializar do Windows (`shell:startup`).
- Efeito colateral aceito: mantém a VM do WSL ligada enquanto a pílula roda.

### 5.6 Configuração

> **Substituído por `2026-12-20-team-install-design.md` (seção 4.4):** `distro` e `collectorPath` saem do `pill.json`; chaves antigas são ignoradas. O texto abaixo é o histórico.

`%LOCALAPPDATA%\MyWidgetTokens\pill.json`: posição (borda direita, topo), opacidade (padrão 0,85), layout (`A`/`B`/`C`, padrão `A`), posição fixa, faixas de cor (50/80), distro e caminho do coletor. Criado com padrões se não existir. Sem tela de configuração (fora de escopo).

## 6. Estrutura do repositório

```
collector/
  main.py
  status_writer.py
  providers/__init__.py
  providers/claude.py
  providers/antigravity.py
  tests/fixtures/claude_usage_ok.json
  tests/fixtures/agy_usage_ok.json
  tests/test_claude.py
  tests/test_antigravity.py
  tests/test_status_writer.py
  tests/test_no_token_leak.py
pill/
  Pill.sln
  Pill.Core/
  Pill.Core.Tests/
  Pill.App/
docs/superpowers/specs/
```

## 7. Testes

**Coletor** (`python3 -m unittest`, sem dependências):
- `parse` do Claude e do Antigravity com fixtures reais (identificadores removidos): valores, arredondamento, reset vazio, grupos extras.
- Formatos inválidos → `schema`.
- Mapeamento de status HTTP (401/429/5xx/timeout) com o transporte HTTP injetado (função fake), sem rede.
- Backoff: sequência 3/6/12/24/30 min e reset ao sucesso.
- Token expirado por `expiresAt` não dispara requisição.
- **Vazamento:** com um token-sentinela, roda ciclos de sucesso e de cada erro e verifica que o sentinela não aparece no `status.json` nem no stderr capturado.
- Escrita atômica: arquivo final sempre é JSON válido.

**Pílula** (`dotnet test` no WSL, só `Pill.Core`):
- Faixas de cor por número (49/50/80/81).
- Âncora à direita: dada borda direita salva e nova largura, calcula `Left` corretamente e mantém a pílula dentro da área de trabalho.
- Regra de desatualizado (9:59 vs 10:00).
- JSON ausente, truncado ou com `schema_version` desconhecida → estado desatualizado, sem exceção.
- Formatação de reset no fuso local e "atualizado há X min".

**Manual** (Windows): transparência, arraste e persistência de posição, topmost após clicar na barra de tarefas, esconder em tela cheia, menu da bandeja, reinício do coletor ao matar o processo.

## 8. Build e execução

> **Substituído por `2026-12-20-team-install-design.md` (seção 4.8):** `pill/publish.sh` só gera `pill/publish/MyWidgetTokens.exe`; a instalação é a primeira execução do `.exe`. O texto abaixo é o histórico.

- WSL: instalar `dotnet-sdk-10.0` (apt).
- Publicação: `dotnet publish pill/Pill.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true`.
- Saída copiada para `C:\Users\lfsouza\AppData\Local\MyWidgetTokens\app\`.
- Coletor roda direto do repositório no WSL (sem build).

## 9. Fases

0. **Validação visual (concluída):** mockup HTML com layouts, estados, tooltip e menu; decisões: layout A primeiro, cor por número, opacidade 85%.
1. **Coletor Claude:** confirmar cabeçalhos e campos com chamada real, salvar fixture, `parse` + testes, escrita do `status.json`.
2. **Coletor Antigravity:** `agy usage` + fixture + testes.
3. **Pílula mínima:** `Pill.Core` com testes, janela transparente lendo o JSON, cores e estados.
4. **Integração:** pílula inicia o coletor, bandeja, "Atualizar agora", posição salva.
5. **Acabamento:** tooltip completo, esconder em tela cheia, auto-início no Windows, layouts B e C + item de menu Layout.

## 10. Fora de escopo (YAGNI)

Histórico e gráficos, notificações/alertas, custo em dólar, tela de configuração, instalador, outros provedores (a interface de provedor permite adicionar depois), suporte a outros sistemas operacionais.

## 11. Riscos aceitos

| Risco | Impacto | Mitigação |
|---|---|---|
| Anthropic altera ou fecha `api/oauth/usage` (não documentado) | Claude mostra `!` (`schema`/`http_*`) | Mesmo risco do Orca e do Claude Desktop; plano B: payload `rate_limits` da statusLine |
| Anthropic bloqueia User-Agent não oficial | `http_403`/`rate_limited` | Reavaliar conscientemente: imitar o Claude Code (como o Orca faz) ou plano B |
| `agy usage` muda de formato | Antigravity mostra `!` | Validação + fixture; atualizar `parse` |
| Windows cobre a pílula com a barra de tarefas | pílula some até o próximo ciclo de topmost | Reafirmar topmost a cada 2 s |
| Token do Claude expira com o Claude Code fechado | `--` até abrir o Claude Code | Comportamento intencional (regra 3 de segurança) |
| WSL desligado | números congelam e ficam cinza | Pílula religa o coletor via `wsl.exe`, o que liga o WSL |

# Instalação para o time — design curto

- **Data:** 2026-12-20
- **Base:** `origin/feat/pill` (contém o coletor e a pílula). Branch de trabalho: `feat/team-install`.
- **Altera:** spec `2026-12-18-token-usage-pill-design.md`, seções 2 (ambiente-alvo), 5.5 (inicialização do coletor), 5.6 (configuração) e 9 (build).

## 1. Por quê

A pílula vai ser usada pelo time, não só pelo autor. Hoje ela só funciona na máquina original. Três valores estão fixos no código:

- o usuário Windows `lfsouza` (em `collector/main.py` e `pill/publish.sh`);
- a distro `Ubuntu-24.04` (em `PillSettings.cs`);
- o caminho `/home/felipwz/ProjetosPessoais/...` (em `PillSettings.cs`).

Numa segunda máquina, com usuário `luizf`, distro `Ubuntu-22.04` e repositório em outra pasta, o coletor nunca sobe. A pílula fica parada em "sem dados ainda".

**Objetivo:** o colega recebe um `.exe`, dá dois cliques e vê o próprio uso em %.

## 2. Decisões (fechadas com o usuário)

| # | Decisão |
|---|---|
| 1 | Ambiente suportado: Windows 11 + WSL2, qualquer distro e qualquer usuário. O Claude Code fica logado **dentro do WSL**, com conta de assinatura (OAuth). |
| 2 | O Antigravity é **opcional**: só o autor usa. Sem `agy`, o provedor não aparece. |
| 3 | Distribuição: **um `.exe` único**, com o coletor Python embutido. É compartilhado como arquivo (Teams/SharePoint). Sem clone, sem `gh`, sem acesso ao repo privado e sem `install.sh`. |
| 4 | Sem tela de setup. Se o ambiente não estiver pronto, a pílula mostra **um diagnóstico de uma linha**. |
| 5 | Cada pessoa vê **só o próprio uso, em %**. Nada de custo em dinheiro e nada centralizado. Continua valendo a regra "rede só para `api.anthropic.com`". |
| 6 | Na primeira execução, a pílula se instala em `%LOCALAPPDATA%\MyWidgetTokens\app\` e cria os atalhos no Menu Iniciar e na Inicialização, sem perguntar. Atualizar = abrir um `.exe` novo. Sem auto-update. |

## 3. Abordagens consideradas

| Abordagem | Prós | Contras | Resultado |
|---|---|---|---|
| A. `git clone` + `install.sh` + `.exe` do GitHub Release via `gh` | Coletor roda direto do repo | Cada colega precisa de acesso ao repo, de `gh` instalado e autenticado, e de vários passos | Descartada |
| B. Colega compila com `dotnet` | Nenhum binário para distribuir | ~700 MB de SDK e mais um passo que pode falhar | Descartada |
| **C. `.exe` único com o coletor embutido** | Dois cliques. Não precisa de repo nem de `gh` | Aviso do SmartScreen (exe sem assinatura). Cada versão nova é um arquivo a redistribuir | **Escolhida** |
| D. `.exe` commitado no git | Simples | ~70 MB por versão, para sempre | Descartada |

Também ficaram de fora: GitHub Actions (minutos pagos no runner Windows de repo privado), tela de setup, auto-update e suporte a Mac/Linux nativo.

## 4. Desenho

### 4.1 Primeira execução e atualização (pílula, `App.xaml.cs`)

Antes da checagem do mutex:

1. Se o `.exe` atual **não** está em `%LOCALAPPDATA%\MyWidgetTokens\app\`:
   1. encerra qualquer `MyWidgetTokens.exe` rodando a partir dessa pasta. O coletor filho sai sozinho por `--exit-on-stdin-eof`;
   2. copia o próprio `.exe` para lá, sobrescrevendo;
   3. cria ou sobrescreve os atalhos `MyWidgetTokens.lnk` no Menu Iniciar e em `shell:startup`;
   4. inicia a cópia instalada e sai.
2. Se já está na pasta `app\`, segue o fluxo atual (mutex, janela, coletor).

Quem não quer auto-início apaga o atalho em `shell:startup`. Não há item de menu para isso.

### 4.2 Coletor embutido

- O `Pill.App.csproj` inclui `collector/**/*.py` como `EmbeddedResource`, **excluindo** `collector/tests/`.
- A cada início, antes de subir o coletor, a pílula extrai os `.py` para `%LOCALAPPDATA%\MyWidgetTokens\collector\`, sobrescrevendo. São ~30 KB e não há comparação de versão: isso garante coletor e pílula sempre da mesma versão.

### 4.3 Comando do coletor (`CollectorCommand.cs`)

```
wsl.exe --cd <%LOCALAPPDATA%>\MyWidgetTokens\collector --exec python3 -B main.py --exit-on-stdin-eof
```

- **Distro:** sem `-d`, ou seja, usa a distro padrão do WSL.
- **Pasta do coletor:** o `--cd` aceita caminho Windows e o próprio WSL converte. Não há função de conversão em C#.
- **`-B`:** evita gravar `__pycache__` em `/mnt/c`.
- **Caminho do status:** a pílula define, em `ProcessStartInfo.Environment`, `MWT_STATUS_PATH=<%LOCALAPPDATA%>\MyWidgetTokens\status.json` e `WSLENV=MWT_STATUS_PATH/p`. O próprio WSL converte o caminho.
- Os três pontos acima (`--cd` com caminho Windows, Python 3.10 a partir de `/mnt/c`, `WSLENV` com `/p`) foram **verificados em 2026-12-20** numa máquina com usuário `luizf` e `Ubuntu-22.04`. Ainda falta testar caminho com espaço, por exemplo o usuário "Luiz Felipe".

### 4.4 Configuração (`PillSettings.cs`)

- **Saem:** `Distro` e `CollectorPath`. Nenhuma chave entra no lugar.
- **Migração:** as chaves antigas presentes em `pill.json` passam a ser ignoradas, porque o `System.Text.Json` ignora propriedades desconhecidas. Isso conserta automaticamente o `pill.json` errado da segunda máquina.
- **Fluxo do autor:** testa o coletor com `python3 collector/main.py --once`, com `MWT_STATUS_PATH` definido, e testa a pílula com o `.exe` compilado, que embute o coletor do repo.

### 4.5 Coletor (`collector/main.py`)

- **`DEFAULT_STATUS_PATH`:** sai. Sem `MWT_STATUS_PATH`, o coletor sai com código 2 e uma mensagem clara no stderr. Rodar na mão passa a exigir a variável, e o README mostra como.
- **Python mínimo:** checagem `sys.version_info >= (3, 10)` no topo. Se falhar, sai com erro. A pílula não interpreta o código de saída: esse caso cai no diagnóstico genérico da seção 4.7.
- **Antigravity:** `build_providers()` só inclui o provedor se `find_agy()` achar o binário. A checagem é feita uma vez, no início.

### 4.6 Pílula mostra só provedores presentes (`PillPresenter.cs`)

- O `claude` aparece sempre.
- Os demais provedores de `ProviderOrder` aparecem só se existirem em `status.json`.

### 4.7 Diagnóstico de uma linha (`CollectorHost` + `ErrorText`)

| Situação | Texto |
|---|---|
| `wsl.exe` não inicia (`Win32Exception`) | "WSL não instalado" |
| Coletor sai em < 10 s **e** `status.json` não existe | "coletor não iniciou: confira se o WSL está instalado e `python3 --version` (≥ 3.10) na distro padrão" (texto ampliado após a revisão: no Windows 11 o `wsl.exe` existe sem o WSL instalado, então "WSL não instalado" quase nunca dispara) |
| Claude não logado | já coberto: "faça login no Claude Code" (`missing_credentials`) |

O diagnóstico substitui o "sem dados ainda (o coletor está rodando?)" enquanto a condição persistir.

### 4.8 `pill/publish.sh`

- Fica só o `dotnet publish`. Saem a cópia para `lfsouza` e a criação de atalho, porque a instalação agora é a primeira execução do próprio `.exe`.
- Para instalar localmente: rodar o `.exe` de `pill/publish/`.

### 4.9 Documentação

- O README da pílula ganha uma seção "Para o time": baixar, dar dois cliques, passar pelo aviso do SmartScreen ("Mais informações → Executar assim mesmo"). Também traz os pré-requisitos: WSL, Claude Code logado no WSL e `python3 ≥ 3.10`.
- O spec original é atualizado nas seções listadas no topo.

## 5. Riscos e validação

- **Formato do `oauth/usage` no plano do time:** só foi verificado com a conta do autor. **Antes de distribuir**, rodar o `.exe` na máquina de um colega e conferir o `status.json`.
- **SmartScreen:** o `.exe` não tem assinatura, então o aviso é aceito e fica documentado. Assinatura de código (~US$ 200/ano) fica fora.
- **Confiança:** o `.exe` roda um coletor que lê o token OAuth do Claude de cada colega. Só o autor publica builds, por um canal que o time confie.
- **`WSLENV` exige interop do WSL ligado.** É o padrão. Se alguém desligou no `wsl.conf`, o coletor sai com código 2 e cai no diagnóstico "coletor não iniciou".
- **`status.json` antigo:** ele pode conter provedores que não são mais coletados, como o `antigravity` depois que o `agy` sumiu. A pílula continua mostrando esses números, cinza e com 🕒 (desatualizado). Isso é aceito e não é tratado.
- **Ubuntu 20.04 vem com Python 3.8:** quem usa essa versão vê o diagnóstico de Python.

## 6. Fica a critério de quem implementar

- Nomes de métodos e classes novos.
- Montagem dos argumentos e do ambiente do coletor: fica em `Pill.Core` (`CollectorCommand`), para ter teste no Linux.
- Como encerrar a instância antiga (`Process.GetProcessesByName` filtrando pelo caminho).

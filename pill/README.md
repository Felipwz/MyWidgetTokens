# Pílula MyWidgetTokens (Windows)

Janela pequena, sempre visível, com o % usado das janelas de 5 h e semanal do Claude (e do Antigravity, se o `agy` existir no WSL).
A pílula lê `%LOCALAPPDATA%\MyWidgetTokens\status.json` (gravado pelo coletor), lê/grava `pill.json` e cria `refresh.request`. O processo da pílula não lê segredo nem faz chamada de rede; o coletor que ela inicia faz.

## Para o time

**Pré-requisitos** (Windows 11 + WSL2):
- WSL instalado, com a distro padrão funcionando.
- Claude Code logado **dentro do WSL** (conta de assinatura).
- `python3 --version` ≥ 3.10 na distro padrão.

**Instalar:** baixe `MyWidgetTokens.exe` e dê dois cliques. No aviso do SmartScreen: **Mais informações → Executar assim mesmo**.
Na primeira execução a pílula se copia para `%LOCALAPPDATA%\MyWidgetTokens\app\` e cria o atalho `MyWidgetTokens` no Menu Iniciar e na Inicialização.

**Atualizar:** abra o `.exe` novo; ele substitui o antigo.

**Remover:** Sair na bandeja, apague `%LOCALAPPDATA%\MyWidgetTokens` e o atalho `MyWidgetTokens` em `shell:startup` e no Menu Iniciar.

**Diagnóstico** (aparece ao passar o mouse na pílula):
- "WSL não instalado": o `wsl.exe` não abriu (raro no Windows 11, veja o próximo item).
- "coletor não iniciou: confira se o WSL está instalado e python3 --version (≥ 3.10) na distro padrão": o coletor saiu logo e não gravou nada. No Windows 11 o `wsl.exe` existe mesmo sem o WSL instalado, então este texto também cobre "WSL não instalado". Confira o WSL e o Python da distro padrão (o `/usr/bin/python3`, não o do pyenv/conda).
- "faça login no Claude Code": rode `claude` dentro do WSL e faça login.

## Desenvolvimento
Pré-requisito (WSL): `sudo apt-get install -y dotnet-sdk-10.0`

Testes (rodam no WSL):

    dotnet test pill/Pill.Core.Tests

Gerar o `.exe` (com o coletor do repositório embutido):

    pill/publish.sh        # saída: pill/publish/MyWidgetTokens.exe

Para instalar a sua própria build, rode esse `.exe` no Windows.

## Usar
- Abrir: tecle Windows e digite `MyWidgetTokens`. A pílula inicia o coletor no WSL sozinha
  (`wsl.exe --cd %LOCALAPPDATA%\MyWidgetTokens\collector --exec python3 -B main.py --exit-on-stdin-eof`).
- Arraste com o botão esquerdo; a posição fica salva.
- Bandeja: Atualizar agora, Opacidade, Fixar posição, Sair.
- Configuração: `%LOCALAPPDATA%\MyWidgetTokens\pill.json` (criado com padrões; arquivo inválido é ignorado e os padrões são usados, mas uma cópia dele fica em `pill.json.bad`, pois o próximo salvamento sobrescreve o `pill.json`).

## Cores e símbolos
- Verde < 50%, amarelo 50–80%, vermelho > 80% (cada número com a própria cor).
- Cinza + 🕒: dado com 10 min ou mais, ou último dado conhecido após erro.
- `--`: token expirado/sem login. `!`: erro sem nenhum dado. Passe o mouse para ver o motivo.

## Roteiro de teste manual
Ver Task 11 em `docs/superpowers/plans/2026-12-20-pill.md`.

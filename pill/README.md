# Pílula MyWidgetTokens (Windows)

Janela pequena, sempre visível, com o % usado das janelas de 5 h e semanal do Claude e do Antigravity.
A pílula lê `%LOCALAPPDATA%\MyWidgetTokens\status.json` (gravado pelo coletor), lê/grava `pill.json` e cria `refresh.request`. O processo da pílula não lê segredo nem faz chamada de rede; o coletor que ela inicia faz.

## Pré-requisito (WSL)
    sudo apt-get install -y dotnet-sdk-10.0

## Testes (rodam no WSL)
    dotnet test pill/Pill.Core.Tests

## Instalar / atualizar
    pill/publish.sh        # feche a pílula antes (bandeja > Sair)

Gera `C:\Users\lfsouza\AppData\Local\MyWidgetTokens\app\MyWidgetTokens.exe`.

## Usar
- Abrir: tecle Windows e digite `MyWidgetTokens` (atalho criado pelo `publish.sh`), ou execute
  `C:\Users\lfsouza\AppData\Local\MyWidgetTokens\app\MyWidgetTokens.exe`. Ela inicia o coletor no WSL sozinha
  (`wsl.exe -d Ubuntu-24.04 --exec python3 .../collector/main.py --exit-on-stdin-eof`).
- Arraste com o botão esquerdo; a posição fica salva.
- Bandeja: Atualizar agora, Opacidade, Fixar posição, Sair.
- Configuração: `%LOCALAPPDATA%\MyWidgetTokens\pill.json` (criado com padrões; arquivo inválido é ignorado e os padrões são usados, mas uma cópia dele fica em `pill.json.bad`, pois o próximo salvamento sobrescreve o `pill.json`).

## Cores e símbolos
- Verde < 50%, amarelo 50–80%, vermelho > 80% (cada número com a própria cor).
- Cinza + 🕒: dado com 10 min ou mais, ou último dado conhecido após erro.
- `--`: token expirado/sem login. `!`: erro sem nenhum dado. Passe o mouse para ver o motivo.

## Roteiro de teste manual
Ver Task 11 em `docs/superpowers/plans/2026-12-20-pill.md`.

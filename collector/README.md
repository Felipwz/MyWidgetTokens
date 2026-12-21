# Coletor MyWidgetTokens

Consulta o uso de limites do Claude e do Antigravity e grava `status.json` para a pílula do Windows.

## Segurança
- Claude: lê só `claudeAiOauth.accessToken`/`expiresAt` de `~/.claude/.credentials.json`; nunca renova token.
- Antigravity: não lê token; usa `agy usage --output-format json`.
- Rede: só `https://api.anthropic.com/api/oauth/usage`.
- `tests/test_no_token_leak.py` garante que o token não vai para o JSON nem para o log.

## Rodar
    MWT_STATUS_PATH=/tmp/mwt/status.json python3 collector/main.py --once
    MWT_STATUS_PATH=/tmp/mwt/status.json python3 collector/main.py            # loop (a cada 3 min; Ctrl+C para sair)
    MWT_STATUS_PATH=/tmp/mwt/status.json python3 collector/main.py --exit-on-stdin-eof   # encerra quando o stdin fecha (modo usado pela pílula)

Sem `MWT_STATUS_PATH` o coletor sai com código 2. A pílula define a variável sozinha. O Antigravity só é consultado se `agy` existir.
Para forçar atualização, crie `refresh.request` na mesma pasta do `status.json`.

## Testes
    python3 -m unittest discover -s collector/tests -t collector -v

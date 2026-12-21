#!/usr/bin/env bash
# Publica a pílula para Windows x64 como um .exe único (com o coletor embutido).
# A instalação acontece na primeira execução do próprio .exe.
set -euo pipefail
repo="$(cd "$(dirname "$0")/.." && pwd)"

dotnet publish "$repo/pill/Pill.App/Pill.App.csproj" -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -o "$repo/pill/publish"

echo "Gerado: pill/publish/MyWidgetTokens.exe (rode-o no Windows para instalar)"

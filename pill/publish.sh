#!/usr/bin/env bash
# Publica a pílula para Windows x64 e instala em %LOCALAPPDATA%\MyWidgetTokens\app.
set -euo pipefail
repo="$(cd "$(dirname "$0")/.." && pwd)"
dest="/mnt/c/Users/lfsouza/AppData/Local/MyWidgetTokens/app"

dotnet publish "$repo/pill/Pill.App/Pill.App.csproj" -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -o "$repo/pill/publish"

if tasklist.exe /FI "IMAGENAME eq MyWidgetTokens.exe" 2>/dev/null | grep -qi "MyWidgetTokens.exe"; then
  echo "A pílula está aberta. Feche (bandeja > Sair ou taskkill.exe /IM MyWidgetTokens.exe /F) e rode de novo." >&2
  exit 1
fi

mkdir -p "$dest"
cp "$repo/pill/publish/MyWidgetTokens.exe" "$dest/"
echo "Instalado em $dest/MyWidgetTokens.exe"

# Atalho no Menu Iniciar (Windows + digitar "MyWidgetTokens" abre a pílula). Sobrescreve se já existir.
powershell.exe -NoProfile -Command '
  $exe = Join-Path $env:LOCALAPPDATA "MyWidgetTokens\app\MyWidgetTokens.exe"
  $lnk = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\MyWidgetTokens.lnk"
  $s = (New-Object -ComObject WScript.Shell).CreateShortcut($lnk)
  $s.TargetPath = $exe
  $s.WorkingDirectory = Split-Path $exe
  $s.Save()' >/dev/null
echo "Atalho no Menu Iniciar: MyWidgetTokens"

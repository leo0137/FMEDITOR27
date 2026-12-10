#!/usr/bin/env bash
# FMEDITOR27 – Build-Skript für Linux/macOS (Entwicklung mit dem Mock-Provider, CI)
#   ./build.sh          # Restore, Build, Tests
#   ./build.sh run      # App starten (Mock-Daten; Live-Zugriff nur unter Windows)
set -euo pipefail
cd "$(dirname "$0")"
CONFIGURATION="${CONFIGURATION:-Release}"

dotnet restore FmEditor.slnx
dotnet build FmEditor.slnx -c "$CONFIGURATION" --no-restore
dotnet test --solution FmEditor.slnx -c "$CONFIGURATION" --no-build

if [[ "${1:-}" == "run" ]]; then
  dotnet run --project src/FmEditor.App/FmEditor.App.csproj -c "$CONFIGURATION" --no-build -- --dev
fi

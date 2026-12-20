#!/usr/bin/env bash
# ============================================================
#  Làng Nghề — Clean-Room 1-Command Launcher (Linux / macOS)
#  Usage: ./run.sh
# ============================================================
set -euo pipefail
cd "$(dirname "$0")"

URL="${ASPNETCORE_URLS:-http://127.0.0.1:5000}"

if ! command -v dotnet >/dev/null 2>&1; then
  echo "[ERROR] .NET SDK not found in PATH. Please install .NET 10 SDK."
  exit 1
fi

echo "=================================================="
echo "  Lang Nghe - Clean-Room Full-Stack Launcher"
echo "=================================================="
echo "Building LangNghe.Server (Release)..."
dotnet build src/LangNghe.Server/LangNghe.Server.csproj -c Release --nologo

echo "Starting LangNghe.Server at $URL ..."
(
  sleep 2
  if command -v xdg-open >/dev/null 2>&1; then xdg-open "$URL" >/dev/null 2>&1 || true
  elif command -v open >/dev/null 2>&1; then open "$URL" >/dev/null 2>&1 || true
  fi
) &

exec dotnet run --project src/LangNghe.Server/LangNghe.Server.csproj -c Release --no-build --urls "$URL"

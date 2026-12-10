#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
export PATH="$HOME/.dotnet:$PATH"

cleanup() {
  echo ""
  echo "Stopping FraudShield services..."
  kill 0 2>/dev/null || true
}
trap cleanup EXIT INT TERM

echo "[1/3] Starting Python ML Engine on http://localhost:8000 ..."
(
  cd "$ROOT_DIR/src/ml-python"
  .venv/bin/uvicorn app.main:app --host 0.0.0.0 --port 8000
) &

sleep 2

echo "[2/3] Starting .NET 8 Core Gateway on http://localhost:5050 ..."
(
  cd "$ROOT_DIR/src/backend-dotnet/FraudShield.Api"
  ASPNETCORE_URLS="http://localhost:5050" dotnet run --no-launch-profile
) &

sleep 2

echo "[3/3] Starting React SOC Dashboard on http://localhost:5173 ..."
(
  cd "$ROOT_DIR/src/frontend-react"
  npm run dev
) &

wait

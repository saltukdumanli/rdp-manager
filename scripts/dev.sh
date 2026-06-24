#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
BACKEND_DIR="$ROOT_DIR/oldBackend"
FRONTEND_DIR="$ROOT_DIR/frontend"
UI_URL="http://localhost:5173"
BACKEND_PID=""
FRONTEND_PID=""

. "$ROOT_DIR/scripts/node-env.sh"

cleanup() {
  if [ -n "$BACKEND_PID" ]; then
    kill "$BACKEND_PID" 2>/dev/null || true
  fi
  if [ -n "$FRONTEND_PID" ]; then
    kill "$FRONTEND_PID" 2>/dev/null || true
  fi
}
trap cleanup EXIT INT TERM

wait_for_url() {
  url="$1"
  seconds="$2"
  elapsed=0
  while [ "$elapsed" -lt "$seconds" ]; do
    if curl -fsS "$url" >/dev/null 2>&1; then
      return 0
    fi
    elapsed=$((elapsed + 1))
    sleep 1
  done
  echo "Timed out waiting for $url" >&2
  return 1
}

cd "$BACKEND_DIR"
dotnet restore
RDP_MANAGER_OPEN_BROWSER=false dotnet run --project RdpManager.Api/RdpManager.Api.csproj --no-launch-profile &
BACKEND_PID=$!

cd "$FRONTEND_DIR"
npm install
npm run dev -- --host 127.0.0.1 --port 5173 &
FRONTEND_PID=$!

wait_for_url "http://127.0.0.1:5088/api/health" 30
wait_for_url "http://127.0.0.1:5173" 30
open "$UI_URL" >/dev/null 2>&1 || true

while kill -0 "$BACKEND_PID" 2>/dev/null && kill -0 "$FRONTEND_PID" 2>/dev/null; do
  sleep 2
done

wait "$BACKEND_PID" 2>/dev/null || true
wait "$FRONTEND_PID" 2>/dev/null || true
exit 1

#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

. "$ROOT_DIR/scripts/node-env.sh"

dotnet build "$ROOT_DIR/oldBackend/RdpManager.Api/RdpManager.Api.csproj"
dotnet test "$ROOT_DIR/oldBackend/RdpManager.Tests/RdpManager.Tests.csproj"

cd "$ROOT_DIR/frontend"
npm ci
npm run build

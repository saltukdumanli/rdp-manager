#!/usr/bin/env bash
set -euo pipefail

node_major_version() {
  node -p "Number(process.versions.node.split('.')[0])" 2>/dev/null || echo 0
}

use_node_if_supported() {
  if command -v node >/dev/null 2>&1 && [ "$(node_major_version)" -ge 20 ]; then
    return 0
  fi

  return 1
}

if use_node_if_supported; then
  return 0 2>/dev/null || exit 0
fi

if [ -s "$HOME/.nvm/nvm.sh" ]; then
  # Non-login Bash on macOS often misses the user's nvm-managed Node.
  . "$HOME/.nvm/nvm.sh"
  nvm use --silent 20 >/dev/null 2>&1 || nvm use --silent default >/dev/null 2>&1 || true
fi

if use_node_if_supported; then
  return 0 2>/dev/null || exit 0
fi

CODEX_NODE_DIR="$HOME/.cache/codex-runtimes/codex-primary-runtime/dependencies/node/bin"
if [ -x "$CODEX_NODE_DIR/node" ]; then
  export PATH="$CODEX_NODE_DIR:$PATH"
fi

if use_node_if_supported; then
  return 0 2>/dev/null || exit 0
fi

echo "Node.js 20+ is required by the frontend toolchain. Install it with nvm or Homebrew, then rerun this script." >&2
echo "Current node: $(command -v node 2>/dev/null || echo not found) $(node -v 2>/dev/null || true)" >&2
return 1 2>/dev/null || exit 1

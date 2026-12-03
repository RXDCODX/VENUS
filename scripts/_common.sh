#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"

c_reset='\033[0m'; c_cyan='\033[0;36m'; c_green='\033[0;32m'; c_yellow='\033[0;33m'; c_red='\033[0;31m'
step() { echo -e "${c_cyan}==> $*${c_reset}"; }
ok() { echo -e "${c_green}OK: $*${c_reset}"; }
warn() { echo -e "${c_yellow}WARN: $*${c_reset}"; }
err() { echo -e "${c_red}ERROR: $*${c_reset}"; }

require() {
  if ! command -v "$1" >/dev/null 2>&1; then
    err "Required command '$1' not found in PATH"; exit 1
  fi
}

run() { step "$*"; "$@"; }

load_env() {
  local f="${1:-$REPO_ROOT/.env}"
  [ -f "$f" ] || return 0
  set -a
  # shellcheck disable=SC1090
  source "$f"
  set +a
}
compose_file() { echo "$REPO_ROOT/deploy/docker-compose.yml"; }
cd_root() { cd "$REPO_ROOT"; }

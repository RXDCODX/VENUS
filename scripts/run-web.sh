#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "$0")/_common.sh"
cd_root

PORT="5173"
while [[ $# -gt 0 ]]; do
  case "$1" in
    --port) PORT="$2"; shift 2 ;;
    *) echo "Unknown option $1"; exit 1 ;;
  esac
done

require npm
step "Starting Vite dev server (port $PORT)"
(cd web && PORT="$PORT" npm run dev)

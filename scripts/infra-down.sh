#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "$0")/_common.sh"
cd_root

VOLUMES=false
while [[ $# -gt 0 ]]; do
  case "$1" in
    --volumes) VOLUMES=true; shift ;;
    *) echo "Unknown option $1"; exit 1 ;;
  esac
done

require docker
CF="$(compose_file)"
args=(compose -f "$CF" down)
[ "$VOLUMES" = true ] && args+=(-v)

step "Stopping containers"
run docker "${args[@]}"
ok "Stopped"

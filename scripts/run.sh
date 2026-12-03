#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "$0")/_common.sh"
cd_root

INFRA_ONLY=false; NO_INFRA=false
while [[ $# -gt 0 ]]; do
  case "$1" in
    --infra-only) INFRA_ONLY=true; shift ;;
    --no-infra) NO_INFRA=true; shift ;;
    *) echo "Unknown option $1"; exit 1 ;;
  esac
done

if [ "$NO_INFRA" = false ]; then
  step "Starting infrastructure"
  bash "$SCRIPT_DIR/infra-up.sh"
fi
[ "$INFRA_ONLY" = true ] && exit 0

step "Launching API and web"
bash "$SCRIPT_DIR/run-api.sh" --background
bash "$SCRIPT_DIR/run-web.sh" &
ok "Launched. Ctrl+C to stop web; kill API process manually."
wait

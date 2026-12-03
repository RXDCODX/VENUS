#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "$0")/_common.sh"
cd_root

DOCKER=false; DEEP=false
while [[ $# -gt 0 ]]; do
  case "$1" in
    --docker) DOCKER=true; shift ;;
    --deep) DEEP=true; shift ;;
    *) echo "Unknown option $1"; exit 1 ;;
  esac
done

step "Cleaning .NET build artifacts"
find . -type d \( -name bin -o -name obj \) -prune -exec rm -rf {} + 2>/dev/null || true
step "Cleaning frontend artifacts"
rm -rf web/dist web/node_modules/.cache
step "Cleaning publish/test results"
rm -rf publish TestResults

if [ "$DOCKER" = true ]; then
  require docker
  step "Pruning Docker"
  docker container prune -f >/dev/null 2>&1 || true
  docker image prune -f >/dev/null 2>&1 || true
fi

if [ "$DEEP" = true ]; then
  step "Deep clean (node_modules)"
  rm -rf web/node_modules
fi

ok "Clean complete"

#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "$0")/_common.sh"
cd_root

CONFIG="Release"; BACKEND=true; FRONTEND=true; CLEAN=false; RESTORE=false
while [[ $# -gt 0 ]]; do
  case "$1" in
    --config) CONFIG="$2"; shift 2 ;;
    --no-backend) BACKEND=false; shift ;;
    --no-frontend) FRONTEND=false; shift ;;
    --clean) CLEAN=true; shift ;;
    --restore) RESTORE=true; shift ;;
    *) echo "Unknown option $1"; exit 1 ;;
  esac
done

if [ "$CLEAN" = true ]; then
  step "Cleaning build artifacts"
  find . -type d \( -name bin -o -name obj \) -prune -exec rm -rf {} + 2>/dev/null || true
  rm -rf web/dist
fi

[ "$RESTORE" = true ] && run dotnet restore BooruAutoposter.slnx

if [ "$BACKEND" = true ]; then
  step "Building .NET solution ($CONFIG)"
  run dotnet build BooruAutoposter.slnx -c "$CONFIG"
fi

if [ "$FRONTEND" = true ]; then
  step "Building frontend"
  (cd web && npm run build)
fi

ok "Build complete"

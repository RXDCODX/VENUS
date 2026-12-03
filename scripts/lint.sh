#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "$0")/_common.sh"
cd_root

BACKEND=true; FRONTEND=true; FIX=false
while [[ $# -gt 0 ]]; do
  case "$1" in
    --no-backend) BACKEND=false; shift ;;
    --no-frontend) FRONTEND=false; shift ;;
    --fix) FIX=true; shift ;;
    *) echo "Unknown option $1"; exit 1 ;;
  esac
done

if [ "$BACKEND" = true ]; then
  step "Checking .NET formatting"
  if [ "$FIX" = true ]; then run dotnet format BooruAutoposter.slnx
  else run dotnet format BooruAutoposter.slnx --verify-no-changes; fi
fi

if [ "$FRONTEND" = true ]; then
  step "Linting frontend"
  (cd web && if [ "$FIX" = true ]; then npm run lint -- --fix; else npm run lint; fi)
fi

ok "Lint complete"

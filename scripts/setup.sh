#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "$0")/_common.sh"
cd_root

SKIP_ENV=false; SKIP_INSTALL=false
while [[ $# -gt 0 ]]; do
  case "$1" in
    --skip-env) SKIP_ENV=true; shift ;;
    --skip-install) SKIP_INSTALL=true; shift ;;
    *) echo "Unknown option $1"; exit 1 ;;
  esac
done

step "Checking required tools"
for t in dotnet node npm docker git; do
  if command -v "$t" >/dev/null 2>&1; then ok "$t found"; else warn "$t not found"; fi
done
require dotnet; require node; require npm

if [ "$SKIP_ENV" = false ]; then
  if [ ! -f .env ] && [ -f .env.example ]; then
    cp .env.example .env
    ok "Created .env from .env.example (fill secrets)"
  elif [ -f .env ]; then
    ok ".env already exists"
  fi
fi

if [ "$SKIP_INSTALL" = false ]; then
  step "Restoring .NET solution"
  run dotnet restore BooruAutoposter.slnx
  step "Installing frontend dependencies"
  (cd web && if [ -f package-lock.json ]; then npm ci; else npm install; fi)
fi

ok "Setup complete"
cat <<EOF

Next steps:
  1. Edit .env and set TELEGRAM__BOTTOKEN, MATOI__*, admin bootstrap credentials.
  2. Start infra:    ./scripts/infra-up.sh
  3. Run API:        ./scripts/run-api.sh
  4. Run web:        ./scripts/run-web.sh
  5. Build all:      ./scripts/build.sh
  6. Run tests:      ./scripts/test.sh
EOF

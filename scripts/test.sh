#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "$0")/_common.sh"
cd_root

CONFIG="Release"; UNIT=true; INTEGRATION=true; FRONTEND=true; ALL=false; START_INFRA=false; FILTER=""; COVERAGE=false
while [[ $# -gt 0 ]]; do
  case "$1" in
    --config) CONFIG="$2"; shift 2 ;;
    --unit-only) INTEGRATION=false; FRONTEND=false; shift ;;
    --integration-only) UNIT=false; FRONTEND=false; shift ;;
    --frontend-only) UNIT=false; INTEGRATION=false; shift ;;
    --all) ALL=true; shift ;;
    --start-infra) START_INFRA=true; shift ;;
    --filter) FILTER="$2"; shift 2 ;;
    --coverage) COVERAGE=true; shift ;;
    *) echo "Unknown option $1"; exit 1 ;;
  esac
done

if [ "$ALL" = true ]; then UNIT=true; INTEGRATION=true; FRONTEND=true; fi
if [ "$UNIT" = false ] && [ "$INTEGRATION" = false ] && [ "$FRONTEND" = false ]; then
  UNIT=true; INTEGRATION=true; FRONTEND=true
fi

if [ "$START_INFRA" = true ]; then
  step "Starting infrastructure for integration tests"
  bash "$SCRIPT_DIR/infra-up.sh"
  load_env
  export DATABASE__CONNECTIONSTRING="Host=localhost;Database=autoposter_test;Username=autoposter;Password=autoposter"
  export REDIS__CONNECTION="localhost:6379"
fi

if [ "$UNIT" = true ] || [ "$INTEGRATION" = true ]; then
  if [ "$UNIT" = true ]; then
    step "Testing unit tests"
    args=(test tests/BooruAutoposter.UnitTests/BooruAutoposter.UnitTests.csproj -c "$CONFIG")
    [ -n "$FILTER" ] && args+=(--filter "$FILTER")
    [ "$COVERAGE" = true ] && args+=(--collect "XPlat Code Coverage")
    run dotnet "${args[@]}"
  fi
  if [ "$INTEGRATION" = true ]; then
    step "Testing integration tests"
    args=(test tests/BooruAutoposter.IntegrationTests/BooruAutoposter.IntegrationTests.csproj -c "$CONFIG")
    [ -n "$FILTER" ] && args+=(--filter "$FILTER")
    [ "$COVERAGE" = true ] && args+=(--collect "XPlat Code Coverage")
    run dotnet "${args[@]}"
  fi
fi

if [ "$FRONTEND" = true ]; then
  if grep -q '"test"' web/package.json; then
    step "Running frontend tests"
    (cd web && if [ -n "$FILTER" ]; then npm test -- --run -t "$FILTER"; else npm test -- --run; fi)
  else
    warn "No frontend test script found; skipping"
  fi
fi

ok "Tests complete"

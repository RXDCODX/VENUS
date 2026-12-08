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

# Compose creates only POSTGRES_DB (default `autoposter`); the integration suite
# runs against `autoposter_test`, so create it once if it is missing. Idempotent:
# a second run finds the database and does nothing.
ensure_test_database() {
  local cf db user exists attempt
  cf="$(compose_file)"
  db="${TEST_DATABASE_NAME:-autoposter_test}"
  user="${POSTGRES_USER:-autoposter}"

  # `compose up -d` returns before the server accepts connections; wait for the
  # healthcheck equivalent instead of failing on the first psql attempt.
  step "Waiting for PostgreSQL to accept connections"
  for attempt in $(seq 1 60); do
    if docker compose -f "$cf" exec -T postgres pg_isready -U "$user" -d postgres >/dev/null 2>&1; then
      break
    fi
    if [ "$attempt" -eq 60 ]; then
      err "PostgreSQL did not become ready within 120 seconds"
      exit 1
    fi
    sleep 2
  done

  step "Ensuring test database '$db' exists"
  if ! exists="$(docker compose -f "$cf" exec -T postgres \
      psql -U "$user" -d postgres -tAc "SELECT 1 FROM pg_database WHERE datname='$db'")"; then
    err "Cannot query PostgreSQL in the postgres container; is the compose stack up?"
    exit 1
  fi

  if [ -z "${exists//[[:space:]]/}" ]; then
    if ! docker compose -f "$cf" exec -T postgres createdb -U "$user" "$db"; then
      err "Failed to create test database '$db' as role '$user'"
      exit 1
    fi
    ok "Test database '$db' created"
  else
    ok "Test database '$db' already exists"
  fi
}

if [ "$START_INFRA" = true ]; then
  step "Starting infrastructure for integration tests"
  bash "$SCRIPT_DIR/infra-up.sh"
  load_env
  ensure_test_database
  export DATABASE__CONNECTIONSTRING="Host=localhost;Database=autoposter_test;Username=autoposter;Password=autoposter"
  export REDIS__CONNECTION="localhost:6379"
fi

if [ "$UNIT" = true ] || [ "$INTEGRATION" = true ]; then
  if [ "$UNIT" = true ]; then
    step "Testing unit tests"
    args=(test tests/VENUS.UnitTests/VENUS.UnitTests.csproj -c "$CONFIG")
    [ -n "$FILTER" ] && args+=(--filter "$FILTER")
    [ "$COVERAGE" = true ] && args+=(--collect "XPlat Code Coverage")
    run dotnet "${args[@]}"
  fi
  if [ "$INTEGRATION" = true ]; then
    step "Testing integration tests"
    args=(test tests/VENUS.IntegrationTests/VENUS.IntegrationTests.csproj -c "$CONFIG")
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

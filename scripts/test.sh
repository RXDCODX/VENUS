#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "$0")/_common.sh"
cd_root

CONFIG="Release"; UNIT=true; INTEGRATION=true; FRONTEND=true; ALL=false; START_INFRA=false; FILTER=""; COVERAGE=false
# Filled in the --start-infra branch after load_env; empty when it is not used.
TEST_DB_HOST=""; TEST_DB_PORT=""; TEST_DB_USER=""; TEST_DB_PASSWORD=""; TEST_DB_NAME=""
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

# Hide the password before printing a connection string.
mask_password() {
  printf '%s' "${1/Password=[^;]*/Password=***}"
}

# Compose creates only POSTGRES_DB (default `autoposter`); the integration suite
# runs against TEST_DB_NAME, so create it once if it is missing. Idempotent:
# a second run finds the database and does nothing.
ensure_test_database() {
  local cf exists attempt
  cf="$(compose_file)"

  # `compose up -d` returns before the server accepts connections; wait for the
  # healthcheck equivalent instead of failing on the first psql attempt.
  step "Waiting for PostgreSQL to accept connections"
  for attempt in $(seq 1 60); do
    if docker compose -f "$cf" exec -T postgres pg_isready -U "$TEST_DB_USER" -d postgres >/dev/null 2>&1; then
      break
    fi
    if [ "$attempt" -eq 60 ]; then
      err "PostgreSQL did not become ready within 120 seconds"
      exit 1
    fi
    sleep 2
  done

  step "Ensuring test database '$TEST_DB_NAME' exists"
  if ! exists="$(docker compose -f "$cf" exec -T postgres \
      psql -U "$TEST_DB_USER" -d postgres -tAc "SELECT 1 FROM pg_database WHERE datname='$TEST_DB_NAME'")"; then
    err "Cannot query PostgreSQL in the postgres container; is the compose stack up?"
    exit 1
  fi

  if [ -z "${exists//[[:space:]]/}" ]; then
    if ! docker compose -f "$cf" exec -T postgres createdb -U "$TEST_DB_USER" "$TEST_DB_NAME"; then
      err "Failed to create test database '$TEST_DB_NAME' as role '$TEST_DB_USER'"
      exit 1
    fi
    ok "Test database '$TEST_DB_NAME' created"
  else
    ok "Test database '$TEST_DB_NAME' already exists"
  fi
}

# `docker compose port` prints a host mapping like `0.0.0.0:15432` (one line per
# address family) or nothing/`:0` when the port is not published. Return the host
# port, or the fallback when the output cannot be parsed as a port.
read_published_port() {
  local mapping="$1" fallback="$2" port
  port="${mapping##*:}"
  port="${port//[[:space:]]/}"
  if [ -z "$port" ] || [ "$port" = "0" ]; then
    return 1
  fi
  if [[ "$port" =~ ^[0-9]+$ ]]; then
    printf '%s' "$port"
  else
    printf '%s' "$fallback"
  fi
}

# The connection strings are only useful to host-run tests if compose publishes
# the corresponding port. deploy/docker-compose.yml deliberately does not (see
# the deploy README security checklist), so warn instead of promising dead ones.
configure_test_connection() {
  local cf mapping pg_port redis_mapping redis_port
  cf="$(compose_file)"

  step "Checking whether PostgreSQL is reachable from the host"
  if ! mapping="$(docker compose -f "$cf" port postgres 5432)"; then
    err "Cannot inspect the published postgres port; is the compose stack up?"
    exit 1
  fi

  if pg_port="$(read_published_port "$mapping" "${POSTGRES_PORT:-5432}")"; then
    export DATABASE__CONNECTIONSTRING="Host=$TEST_DB_HOST;Port=$pg_port;Database=$TEST_DB_NAME;Username=$TEST_DB_USER;Password=$TEST_DB_PASSWORD"
    ok "PostgreSQL is published on host port $pg_port; DATABASE__CONNECTIONSTRING is exported for host-run tests"
  else
    warn "PostgreSQL port 5432 is not published by deploy/docker-compose.yml"
    warn "The compose file is production-oriented and intentionally publishes no postgres/redis ports; do not add them there."
    warn "Database '$TEST_DB_NAME' exists inside the postgres container, but host-run tests cannot reach ${TEST_DB_HOST}:${TEST_DB_PORT}."
    warn "Run the tests inside the compose network, or use Testcontainers; a published port is only possible via a local dev override."
  fi

  step "Checking whether Redis is reachable from the host"
  if ! redis_mapping="$(docker compose -f "$cf" port redis 6379)"; then
    err "Cannot inspect the published redis port; is the compose stack up?"
    exit 1
  fi

  if redis_port="$(read_published_port "$redis_mapping" "6379")"; then
    export REDIS__CONNECTION="$TEST_DB_HOST:$redis_port"
    ok "Redis is published on host port $redis_port; REDIS__CONNECTION is exported"
  else
    warn "Redis port 6379 is not published by deploy/docker-compose.yml; REDIS__CONNECTION is not exported"
  fi
}

if [ "$START_INFRA" = true ]; then
  step "Starting infrastructure for integration tests"
  bash "$SCRIPT_DIR/infra-up.sh"
  load_env

  # `.env` carries container-network values (Host=postgres, redis:6379). Drop them
  # so the summary and the tests see only what this run actually exports.
  unset DATABASE__CONNECTIONSTRING REDIS__CONNECTION

  # Single source for createdb and the exported connection string. Defaults
  # match deploy/docker-compose.yml and .env.example.
  TEST_DB_HOST="${POSTGRES_HOST:-localhost}"
  TEST_DB_PORT="${POSTGRES_PORT:-5432}"
  TEST_DB_USER="${POSTGRES_USER:-autoposter}"
  TEST_DB_PASSWORD="${POSTGRES_PASSWORD:-change_me}"
  TEST_DB_NAME="${TEST_DATABASE_NAME:-autoposter_test}"

  ensure_test_database
  configure_test_connection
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

if [ "$START_INFRA" = true ]; then
  step "Test environment summary"
  echo "  database:   $TEST_DB_NAME (compose postgres container)"
  if [ -n "${DATABASE__CONNECTIONSTRING:-}" ]; then
    echo "  connection: $(mask_password "$DATABASE__CONNECTIONSTRING")"
  else
    warn "connection: not exported - postgres port is not published (host tests cannot reach the database)"
  fi
  if [ -n "${REDIS__CONNECTION:-}" ]; then
    echo "  redis:      $REDIS__CONNECTION"
  else
    warn "redis: not exported - redis port is not published (host tests cannot reach it)"
  fi
fi

ok "Tests complete"

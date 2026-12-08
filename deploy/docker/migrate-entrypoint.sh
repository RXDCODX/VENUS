#!/bin/sh
# One-shot startup gate used by the compose `migrate` service.
#
# VENUS has no "migrate and exit" CLI mode: the API applies EF Core migrations, seeds the
# Quartz schema and creates the bootstrap admin inside Program.cs *before* the web host
# starts listening. So this gate starts the normal entrypoint, waits for /health/live to
# answer (which can only happen after startup initialization completed), stops it and
# exits 0. Non-zero on failure, so `depends_on: condition: service_completed_successfully`
# works for `api`.
#
# Environment:
#   APP__AutoMigrate            must be true for migrations to be applied (compose sets it)
#   MIGRATE_TIMEOUT_SECONDS     how long to wait for startup (default 180)
#   MIGRATE_PORT                port to probe (default 8080)
set -eu

PORT="${MIGRATE_PORT:-8080}"
LIMIT="${MIGRATE_TIMEOUT_SECONDS:-180}"
URL="http://127.0.0.1:${PORT}/health/live"

echo "migrate: applying migrations and startup initialization (APP__AutoMigrate=${APP__AutoMigrate:-unset})"

dotnet /app/VENUS.Api.dll &
app_pid=$!

cleanup() {
  if kill -0 "$app_pid" 2>/dev/null; then
    kill -TERM "$app_pid" 2>/dev/null || true
    wait "$app_pid" 2>/dev/null || true
  fi
}
trap cleanup EXIT INT TERM

elapsed=0
while [ "$elapsed" -lt "$LIMIT" ]; do
  if ! kill -0 "$app_pid" 2>/dev/null; then
    set +e
    wait "$app_pid"
    code=$?
    set -e
    if [ "$code" -eq 0 ]; then
      code=1
    fi
    echo "migrate: FAILED - application exited before startup completed (exit ${code})" >&2
    exit "$code"
  fi
  if curl -fsS -o /dev/null --max-time 3 "$URL" 2>/dev/null; then
    echo "migrate: startup initialization complete after ${elapsed}s"
    exit 0
  fi
  sleep 2
  elapsed=$((elapsed + 2))
done

echo "migrate: FAILED - timed out after ${LIMIT}s waiting for ${URL}" >&2
echo "migrate: check 'docker compose logs migrate' for the startup error" >&2
exit 1

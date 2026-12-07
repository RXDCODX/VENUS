#!/usr/bin/env bash
# Show the state of the VENUS stack: compose status, container health, the image tags in
# use and the /health/live + /health/ready endpoints. Exits non-zero when the stack is
# unhealthy, so it can be used from cron/monitoring.
#
#   ./deploy/status.sh                     # probe http://localhost:<API_PORT from .env>
#   ./deploy/status.sh --base-url https://venus.example.com
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
COMPOSE_FILE="$SCRIPT_DIR/docker-compose.yml"
ENV_FILE="$REPO_ROOT/.env"
BASE_URL_OVERRIDE=""
BASE_URL=""

c_reset='\033[0m'; c_cyan='\033[0;36m'; c_green='\033[0;32m'; c_yellow='\033[0;33m'; c_red='\033[0;31m'
step() { echo -e "${c_cyan}==> $*${c_reset}"; }
ok() { echo -e "${c_green}OK: $*${c_reset}"; }
warn() { echo -e "${c_yellow}WARN: $*${c_reset}"; }
err() { echo -e "${c_red}ERROR: $*${c_reset}" >&2; }

usage() {
  cat <<'EOF'
Usage: ./deploy/status.sh [options]

Options:
  --base-url <url>   Base URL for the health probes (default http://localhost:<API_PORT from .env>).
  --help             Show this help and exit.

Exit code 0 = every service is up/healthy and both health endpoints answer 200.
EOF
}

while [ "$#" -gt 0 ]; do
  case "$1" in
    --help|-h) usage; exit 0 ;;
    --base-url) BASE_URL_OVERRIDE="${2:-}"; shift 2 ;;
    --base-url=*) BASE_URL_OVERRIDE="${1#*=}"; shift ;;
    *) err "unknown option: $1"; usage; exit 1 ;;
  esac
done

if [ -n "$BASE_URL_OVERRIDE" ]; then
  BASE_URL="$BASE_URL_OVERRIDE"
else
  api_port="8080"
  if [ -f "$ENV_FILE" ]; then
    api_port="$(sed -n 's/^API_PORT=//p' "$ENV_FILE" | tr -d '\r' | tail -n 1)"
    case "$api_port" in
      ''|*[!0-9]*) api_port="8080" ;;
    esac
  fi
  BASE_URL="http://localhost:${api_port}"
fi

if ! command -v docker >/dev/null 2>&1 || ! docker compose version >/dev/null 2>&1; then
  err "docker with the Compose v2 plugin is required"
  exit 2
fi

COMPOSE=(docker compose --env-file "$ENV_FILE" -f "$COMPOSE_FILE")
problems=0

step "docker compose ps"
if ! "${COMPOSE[@]}" ps; then
  err "docker compose ps failed"
  problems=$((problems + 1))
fi

configured_image="venus:local"
if [ -f "$ENV_FILE" ]; then
  configured_image="$(sed -n 's/^VENUS_IMAGE=//p' "$ENV_FILE" | tr -d '\r' | tail -n 1)"
  [ -n "$configured_image" ] || configured_image="venus:local"
fi

step "Images in use"
echo "  .env VENUS_IMAGE: ${configured_image}"
"${COMPOSE[@]}" images 2>/dev/null || warn "docker compose images failed"
for service in api migrate; do
  container="$("${COMPOSE[@]}" ps -q "$service" 2>/dev/null | head -n 1 || true)"
  if [ -n "$container" ]; then
    image_ref="$(docker inspect --format '{{.Config.Image}}' "$container" 2>/dev/null || true)"
    repo_digest="$(docker inspect --format '{{if .RepoDigests}}{{index .RepoDigests 0}}{{else}}-{{end}}' "$container" 2>/dev/null || true)"
    echo "  ${service}: ${image_ref} ${repo_digest}"
  fi
done

step "Container health"
for service in postgres redis matoi api; do
  container="$("${COMPOSE[@]}" ps -q "$service" 2>/dev/null | head -n 1 || true)"
  if [ -z "$container" ]; then
    err "${service}: no container (not started)"
    problems=$((problems + 1))
    continue
  fi
  state="$(docker inspect --format '{{.State.Status}}' "$container" 2>/dev/null || echo unknown)"
  health="$(docker inspect --format '{{if .State.Health}}{{.State.Health.Status}}{{else}}none{{end}}' "$container" 2>/dev/null || echo unknown)"
  if [ "$state" = "running" ] && { [ "$health" = "healthy" ] || [ "$health" = "none" ]; }; then
    ok "${service}: ${state} (health: ${health})"
  else
    err "${service}: ${state} (health: ${health})"
    problems=$((problems + 1))
  fi
done

migrate_container="$("${COMPOSE[@]}" ps -q -a migrate 2>/dev/null | head -n 1 || true)"
if [ -z "$migrate_container" ]; then
  warn "migrate: no container yet (never run)"
else
  exit_code="$(docker inspect --format '{{.State.ExitCode}}' "$migrate_container" 2>/dev/null || echo unknown)"
  if [ "$exit_code" = "0" ]; then
    ok "migrate: completed (exit 0)"
  else
    err "migrate: exit code ${exit_code} - see docker compose logs migrate"
    problems=$((problems + 1))
  fi
fi

step "Health endpoints on ${BASE_URL}"
if command -v curl >/dev/null 2>&1; then
  for path in /health/live /health/ready; do
    code="$(curl -sS -o /dev/null -w '%{http_code}' --max-time 5 "${BASE_URL}${path}" 2>/dev/null || echo 000)"
    if [ "$code" = "200" ]; then
      ok "${path} -> ${code}"
    else
      err "${path} -> ${code}"
      problems=$((problems + 1))
    fi
  done
else
  warn "curl not found on the host - skipping HTTP probes"
fi

echo
if [ "$problems" -eq 0 ]; then
  ok "VENUS stack is healthy"
  exit 0
fi
err "${problems} problem(s) detected - see deploy/README.md (Troubleshooting)"
exit 1

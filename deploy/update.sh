#!/usr/bin/env bash
# Update a running VENUS stack to another published image tag.
#
# Dumps PostgreSQL first, records the tag it replaces, writes VENUS_IMAGE into .env, pulls,
# recreates the containers without building, and waits for /health/live. On failure it
# prints the exact rollback command.
#
#   ./deploy/update.sh                 # update to ghcr.io/rxdcodx/venus:latest
#   ./deploy/update.sh --tag 1.2.4     # update to a specific release
#   ./deploy/update.sh --tag pr-42-abc1234 --no-backup   # try a PR build
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
COMPOSE_FILE="$SCRIPT_DIR/docker-compose.yml"
ENV_FILE="$REPO_ROOT/.env"
REGISTRY_IMAGE="ghcr.io/rxdcodx/venus"
API_PORT="8080"
HEALTH_URL="http://localhost:8080/health/live"
BACKUP_DIR="${VENUS_BACKUP_DIR:-$REPO_ROOT/backups}"
HISTORY_FILE="$BACKUP_DIR/deploy-history.log"
DEFAULT_WAIT=180
DEFAULT_TAG=latest

c_reset='\033[0m'; c_cyan='\033[0;36m'; c_green='\033[0;32m'; c_yellow='\033[0;33m'; c_red='\033[0;31m'
step() { echo -e "${c_cyan}==> $*${c_reset}"; }
ok() { echo -e "${c_green}OK: $*${c_reset}"; }
warn() { echo -e "${c_yellow}WARN: $*${c_reset}"; }
err() { echo -e "${c_red}ERROR: $*${c_reset}" >&2; }

usage() {
  cat <<'EOF'
Usage: ./deploy/update.sh [options]

Options:
  --tag <tag>    Image tag to deploy (default: latest). Tag names only, [A-Za-z0-9._-]+.
                 e.g. 1.2.4, 1.2, sha-abc1234, pr-42-abc1234
  --image <ref>  Full image reference to deploy verbatim, e.g.
                 ghcr.io/rxdcodx/venus@sha256:... (digest pinning).
  --no-backup    Skip the pre-update PostgreSQL dump (not recommended).
  --wait <sec>   Seconds to wait for /health/live after the update (default 180).
  --help         Show this help and exit.

The previous image is recorded in backups/deploy-history.log and printed at the end,
and every rollback hint reuses the full previous reference (--image keeps digests intact).
Health probe: http://localhost:<API_PORT from .env>/health/live
EOF
}

require_docker() {
  if ! command -v docker >/dev/null 2>&1; then
    err "docker not found in PATH"
    exit 1
  fi
  if ! docker compose version >/dev/null 2>&1; then
    err "'docker compose' (Compose v2 plugin) is not available"
    exit 1
  fi
}

get_env_var() {
  local key="$1"
  [ -f "$ENV_FILE" ] || return 0
  sed -n "s/^${key}=//p" "$ENV_FILE" | tr -d '\r' | tail -n 1
}

set_env_var() {
  local key="$1" value="$2" tmp
  tmp="$(mktemp)"
  awk -v k="$key" -v v="$value" '
    BEGIN { done = 0 }
    index($0, k "=") == 1 { print k "=" v; done = 1; next }
    { print }
    END { if (!done) print k "=" v }
  ' "$ENV_FILE" > "$tmp"
  mv "$tmp" "$ENV_FILE"
  chmod 600 "$ENV_FILE" 2>/dev/null || true
}

is_registry_image() {
  local image="$1"
  case "$image" in
    ""|venus|venus:local) return 1 ;;
  esac
  case "$image" in
    */*) return 0 ;;
    *.*:*) return 0 ;;
  esac
  return 1
}

resolve_api_port() {
  local port
  port="$(get_env_var API_PORT)"
  case "$port" in
    ''|*[!0-9]*) port="8080" ;;
  esac
  API_PORT="$port"
  HEALTH_URL="http://localhost:${API_PORT}/health/live"
}

backup_database() {
  local file ts
  ts="$(date +%Y%m%d-%H%M%S)"
  mkdir -p "$BACKUP_DIR"
  file="$BACKUP_DIR/venus-$ts.dump"

  if "${COMPOSE[@]}" ps --services --filter status=running 2>/dev/null | grep -qx postgres; then
    step "Backing up PostgreSQL to $file"
    # pg_dump runs inside the postgres container: no host pg_dump/psql needed and the
    # container expands POSTGRES_USER/POSTGRES_DB from its own environment.
    if ! "${COMPOSE[@]}" exec -T postgres sh -c 'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Fc' > "$file"; then
      rm -f "$file"
      err "database backup failed - aborting the update (use --no-backup to override)"
      exit 1
    fi
  elif [ -f "$REPO_ROOT/scripts/backup.sh" ] && command -v pg_dump >/dev/null 2>&1; then
    step "postgres container is not running - delegating to scripts/backup.sh --local"
    local db user password
    db="$(get_env_var POSTGRES_DB)"; user="$(get_env_var POSTGRES_USER)"
    db="${db:-autoposter}"; user="${user:-autoposter}"
    password="$(get_env_var POSTGRES_PASSWORD)"
    # scripts/backup.sh is flag-only (--output/--database/--user/--local) and may not carry
    # the executable bit in every checkout, so run it through bash with an explicit output.
    # PGPASSWORD is supplied as a one-shot environment assignment: it is never part of the
    # argv, never exported into this shell and never printed. xtrace is suspended across the
    # assignment so a caller running this script with `set -x` cannot echo the secret.
    local xtrace_was_on=false backup_status=0
    case "$-" in *x*) xtrace_was_on=true; set +x ;; esac
    if [ -n "$password" ]; then
      PGPASSWORD="$password" bash "$REPO_ROOT/scripts/backup.sh" \
        --output "$file" --database "$db" --user "$user" --local || backup_status=$?
    else
      bash "$REPO_ROOT/scripts/backup.sh" \
        --output "$file" --database "$db" --user "$user" --local || backup_status=$?
    fi
    if [ "$xtrace_was_on" = true ]; then set -x; fi
    if [ "$backup_status" -ne 0 ]; then
      rm -f "$file"
      err "scripts/backup.sh --local failed - aborting the update (use --no-backup to override)"
      exit 1
    fi
  else
    err "cannot back up: postgres is not running and scripts/backup.sh/pg_dump are unavailable"
    echo "  Start the stack first, or pass --no-backup if you accept the risk."
    exit 1
  fi

  if [ -n "${file:-}" ] && [ ! -s "$file" ]; then
    err "backup file is empty: $file"
    exit 1
  fi
  ok "Backup written: ${file:-$BACKUP_DIR}"
}

probe_health() {
  if command -v curl >/dev/null 2>&1; then
    curl -fsS --max-time 3 "$HEALTH_URL" >/dev/null 2>&1 || return 1
    return 0
  fi
  "${COMPOSE[@]}" exec -T api curl -fsS --max-time 3 http://localhost:8080/health/live >/dev/null 2>&1
}

wait_for_health() {
  local limit="$1" waited=0
  step "Waiting up to ${limit}s for $HEALTH_URL"
  while [ "$waited" -lt "$limit" ]; do
    if probe_health; then
      ok "API is healthy after ${waited}s"
      return 0
    fi
    sleep 3
    waited=$((waited + 3))
  done
  return 1
}

TAG=""
TAG_SEEN=false
IMAGE_ARG=""
IMAGE_SEEN=false
DO_BACKUP=true
WAIT_SECONDS="$DEFAULT_WAIT"

while [ "$#" -gt 0 ]; do
  case "$1" in
    --help|-h) usage; exit 0 ;;
    --tag)
      TAG=""
      if [ "$#" -ge 2 ]; then TAG="$2"; shift 2; else shift; fi
      TAG_SEEN=true
      ;;
    --tag=*) TAG="${1#*=}"; TAG_SEEN=true; shift ;;
    --image)
      IMAGE_ARG=""
      if [ "$#" -ge 2 ]; then IMAGE_ARG="$2"; shift 2; else shift; fi
      IMAGE_SEEN=true
      ;;
    --image=*) IMAGE_ARG="${1#*=}"; IMAGE_SEEN=true; shift ;;
    --no-backup) DO_BACKUP=false; shift ;;
    --wait) WAIT_SECONDS="${2:-}"; shift 2 ;;
    --wait=*) WAIT_SECONDS="${1#*=}"; shift ;;
    *) err "unknown option: $1"; usage; exit 1 ;;
  esac
done

case "$WAIT_SECONDS" in
  ''|*[!0-9]*) err "--wait expects a whole number of seconds"; exit 1 ;;
esac

# An explicitly empty value must never fall through to the default `latest` tag.
if [ "$TAG_SEEN" = true ] && [ -z "$TAG" ]; then
  err "--tag was given an empty value"
  echo "  Refusing to fall back to '${DEFAULT_TAG}'. Pass --tag <tag>, --image <ref>, or no flag at all."
  exit 1
fi
if [ "$IMAGE_SEEN" = true ] && [ -z "$IMAGE_ARG" ]; then
  err "--image was given an empty value"
  echo "  Pass a full image reference (e.g. ghcr.io/rxdcodx/venus@sha256:...), or no flag at all."
  exit 1
fi

if [ -n "$TAG" ] && [ -n "$IMAGE_ARG" ]; then
  err "--tag and --image are mutually exclusive"
  exit 1
fi
if [ -n "$TAG" ]; then
  case "$TAG" in
    *[!A-Za-z0-9._-]*)
      err "--tag '${TAG}' is not a valid tag name (allowed: A-Z a-z 0-9 . _ -)"
      echo "  For a full reference (registry/repo@sha256:...) use --image instead."
      exit 1
      ;;
  esac
fi
if [ -n "$IMAGE_ARG" ]; then
  case "$IMAGE_ARG" in
    *" "*) err "--image must not contain spaces: ${IMAGE_ARG}"; exit 1 ;;
  esac
fi

# Default target is the `latest` tag, but only when neither flag was passed at all;
# an explicitly empty value is rejected above instead of silently becoming `latest`.
if [ "$TAG_SEEN" = false ] && [ "$IMAGE_SEEN" = false ]; then
  TAG="$DEFAULT_TAG"
fi

require_docker

if [ ! -f "$ENV_FILE" ]; then
  err "$ENV_FILE not found - run ./deploy/install.sh first"
  exit 1
fi

COMPOSE=(docker compose --env-file "$ENV_FILE" -f "$COMPOSE_FILE")

resolve_api_port

PREVIOUS_IMAGE="$(get_env_var VENUS_IMAGE)"
[ -n "$PREVIOUS_IMAGE" ] || PREVIOUS_IMAGE="venus:local"

if [ -n "$IMAGE_ARG" ]; then
  NEW_IMAGE="$IMAGE_ARG"
else
  NEW_IMAGE="${REGISTRY_IMAGE}:${TAG}"
fi

if is_registry_image "$PREVIOUS_IMAGE"; then
  ROLLBACK_CMD="./deploy/update.sh --image '${PREVIOUS_IMAGE}' --no-backup"
else
  ROLLBACK_CMD="./deploy/install.sh --local"
fi

step "Updating ${PREVIOUS_IMAGE} -> ${NEW_IMAGE}"

if [ "$DO_BACKUP" = true ]; then
  backup_database
else
  warn "skipping database backup (--no-backup)"
fi

set_env_var VENUS_IMAGE "$NEW_IMAGE"

step "Pulling ${NEW_IMAGE}"
if ! docker pull "$NEW_IMAGE"; then
  set_env_var VENUS_IMAGE "$PREVIOUS_IMAGE"
  err "pull failed - .env restored to ${PREVIOUS_IMAGE}, the running stack is untouched"
  echo "  Anonymous pull requires the GHCR package to be public: https://github.com/RXDCODX/VENUS/pkgs/container/venus"
  echo "  For a private package run: docker login ghcr.io"
  exit 1
fi

step "Recreating the stack"
if ! "${COMPOSE[@]}" up -d --no-build; then
  err "docker compose up failed"
  echo "  Rollback: ${ROLLBACK_CMD}"
  exit 1
fi

if wait_for_health "$WAIT_SECONDS"; then
  mkdir -p "$BACKUP_DIR"
  echo "$(date -u +%Y-%m-%dT%H:%M:%SZ) ${PREVIOUS_IMAGE} -> ${NEW_IMAGE} OK" >> "$HISTORY_FILE"
  echo
  ok "VENUS updated: ${PREVIOUS_IMAGE} -> ${NEW_IMAGE}"
  echo "  Previous image: ${PREVIOUS_IMAGE}"
  echo "  History:      ${HISTORY_FILE}"
  echo "  Status:       ./deploy/status.sh"
  echo "  Rollback:     ${ROLLBACK_CMD}"
  echo "  Note: EF Core migrations are forward-only - rolling the image back does not revert the schema."
  exit 0
fi

err "the API is not healthy on ${NEW_IMAGE} - rolling back is recommended"
echo "  Logs:     docker compose --env-file .env -f deploy/docker-compose.yml logs --tail 100 migrate api"
echo "  Rollback: ${ROLLBACK_CMD}"
echo "  .env still points at ${NEW_IMAGE}; the rollback command rewrites it."
exit 1

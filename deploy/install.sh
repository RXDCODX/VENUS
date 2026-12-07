#!/usr/bin/env bash
# First install of the VENUS stack on a machine that has Docker + Docker Compose v2.
#
# Idempotent: re-running is safe. Creates .env from .env.example when missing, refuses to
# start while placeholder secrets are still in place, pulls the configured image (or builds
# from source for VENUS_IMAGE=venus:local), starts the stack and waits for /health/live.
#
#   ./deploy/install.sh                        # build from source (VENUS_IMAGE=venus:local)
#   ./deploy/install.sh --tag 1.2.3            # pull ghcr.io/rxdcodx/venus:1.2.3
#   ./deploy/install.sh --tag pr-42-abc1234    # test a pull-request build
#   ./deploy/install.sh --no-pull              # never pull, always use what is local
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
COMPOSE_FILE="$SCRIPT_DIR/docker-compose.yml"
ENV_FILE="$REPO_ROOT/.env"
ENV_EXAMPLE="$REPO_ROOT/.env.example"
REGISTRY_IMAGE="ghcr.io/rxdcodx/venus"
API_PORT="8080"
HEALTH_URL="http://localhost:8080/health/live"
DEFAULT_WAIT=180

c_reset='\033[0m'; c_cyan='\033[0;36m'; c_green='\033[0;32m'; c_yellow='\033[0;33m'; c_red='\033[0;31m'
step() { echo -e "${c_cyan}==> $*${c_reset}"; }
ok() { echo -e "${c_green}OK: $*${c_reset}"; }
warn() { echo -e "${c_yellow}WARN: $*${c_reset}"; }
err() { echo -e "${c_red}ERROR: $*${c_reset}" >&2; }

usage() {
  cat <<'EOF'
Usage: ./deploy/install.sh [options]

First install (or a safe re-run) of the VENUS compose stack.

Options:
  --tag <tag>      Use the published image ghcr.io/rxdcodx/venus:<tag> and write it to .env
                   (e.g. 1.2.3, latest, pr-42-abc1234). Tag names only, [A-Za-z0-9._-]+.
  --image <ref>    Use a full image reference verbatim (e.g. ghcr.io/rxdcodx/venus@sha256:...).
  --local          Build from source: write VENUS_IMAGE=venus:local to .env.
  --no-pull        Never pull; build/serve whatever is available locally.
  --wait <sec>     Seconds to wait for /health/live after start (default 180).
  --help           Show this help and exit.

Compose file: deploy/docker-compose.yml   Env file: .env (repo root)
Health probe: http://localhost:<API_PORT from .env>/health/live
EOF
}

require_docker() {
  if ! command -v docker >/dev/null 2>&1; then
    err "docker not found in PATH. Install Docker Engine 24+ (or Docker Desktop) first."
    exit 1
  fi
  if ! docker compose version >/dev/null 2>&1; then
    err "'docker compose' (Compose v2 plugin) is not available. Install the Compose v2 plugin."
    exit 1
  fi
  if ! docker info >/dev/null 2>&1; then
    err "cannot talk to the Docker daemon. Is it running, and are you in the docker group?"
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

ensure_env_file() {
  if [ -f "$ENV_FILE" ]; then
    ok ".env exists ($ENV_FILE)"
    return 0
  fi
  if [ ! -f "$ENV_EXAMPLE" ]; then
    err "neither .env nor .env.example found in $REPO_ROOT"
    exit 1
  fi
  step "Creating .env from .env.example"
  cp "$ENV_EXAMPLE" "$ENV_FILE"
  chmod 600 "$ENV_FILE" 2>/dev/null || true
  warn "Created $ENV_FILE - fill in the values marked [REQUIRED], then re-run this script."
}

check_placeholders() {
  local problems=() value lower

  value="$(get_env_var TELEGRAM__BOTTOKEN)"
  lower="$(printf '%s' "$value" | tr 'A-Z' 'a-z')"
  case "$lower" in
    ""|change_me*) problems+=("TELEGRAM__BOTTOKEN is empty or still a change_me placeholder") ;;
  esac

  value="$(get_env_var POSTGRES_PASSWORD)"
  lower="$(printf '%s' "$value" | tr 'A-Z' 'a-z')"
  case "$lower" in
    ""|change_me*) problems+=("POSTGRES_PASSWORD is empty or still a change_me placeholder") ;;
  esac

  value="$(get_env_var ADMIN_BOOTSTRAP_PASSWORD)"
  lower="$(printf '%s' "$value" | tr 'A-Z' 'a-z')"
  case "$lower" in
    ""|change_me*) problems+=("ADMIN_BOOTSTRAP_PASSWORD is empty or still a change_me placeholder") ;;
  esac

  value="$(get_env_var DATABASE__CONNECTIONSTRING)"
  lower="$(printf '%s' "$value" | tr 'A-Z' 'a-z')"
  case "$lower" in
    ""|*password=change_me*) problems+=("DATABASE__CONNECTIONSTRING is empty or still contains Password=change_me") ;;
  esac

  if [ "${#problems[@]}" -gt 0 ]; then
    err "refusing to start: required values in $ENV_FILE are not set"
    for value in "${problems[@]}"; do echo "  - $value"; done
    echo "  Edit .env (see deploy/README.md, 'Configuration reference'), then re-run ./deploy/install.sh"
    exit 1
  fi

  if [ -z "$(get_env_var MATOI__APIKEY)" ]; then
    warn "MATOI__APIKEY is empty - set it to the API key your Matoi instance expects"
  fi

  # The bootstrap only runs while the user table is empty, so this is a warning rather than
  # a hard stop: re-running install.sh against an existing database must never be blocked.
  local admin_password
  admin_password="$(get_env_var ADMIN_BOOTSTRAP_PASSWORD)"
  if [ -n "$admin_password" ]; then
    case "$admin_password" in
      *[0-9]*) ;;
      *) warn "ADMIN_BOOTSTRAP_PASSWORD has no digit - the first start will fail with 'Passwords must have at least one digit ('0'-'9')'" ;;
    esac
    if [ "${#admin_password}" -lt 8 ]; then
      warn "ADMIN_BOOTSTRAP_PASSWORD is shorter than 8 characters - the first start will fail the password policy"
    fi
  fi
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

probe_health() {
  if command -v curl >/dev/null 2>&1; then
    curl -fsS --max-time 3 "$HEALTH_URL" >/dev/null 2>&1 || return 1
    return 0
  fi
  # No curl on the host: the api image ships curl, so ask it from inside the container.
  docker compose --env-file "$ENV_FILE" -f "$COMPOSE_FILE" exec -T api \
    curl -fsS --max-time 3 http://localhost:8080/health/live >/dev/null 2>&1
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
IMAGE_ARG=""
LOCAL=false
NO_PULL=false
WAIT_SECONDS="$DEFAULT_WAIT"

while [ "$#" -gt 0 ]; do
  case "$1" in
    --help|-h) usage; exit 0 ;;
    --tag) TAG="${2:-}"; shift 2 ;;
    --tag=*) TAG="${1#*=}"; shift ;;
    --image) IMAGE_ARG="${2:-}"; shift 2 ;;
    --image=*) IMAGE_ARG="${1#*=}"; shift ;;
    --local) LOCAL=true; shift ;;
    --no-pull) NO_PULL=true; shift ;;
    --wait) WAIT_SECONDS="${2:-}"; shift 2 ;;
    --wait=*) WAIT_SECONDS="${1#*=}"; shift ;;
    *) err "unknown option: $1"; usage; exit 1 ;;
  esac
done

case "$WAIT_SECONDS" in
  ''|*[!0-9]*) err "--wait expects a whole number of seconds"; exit 1 ;;
esac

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
if [ "$LOCAL" = true ] && { [ -n "$TAG" ] || [ -n "$IMAGE_ARG" ]; }; then
  err "--local cannot be combined with --tag/--image"
  exit 1
fi

require_docker

step "Preparing $ENV_FILE"
ensure_env_file

if [ -n "$IMAGE_ARG" ]; then
  step "Selecting image ${IMAGE_ARG}"
  set_env_var VENUS_IMAGE "${IMAGE_ARG}"
elif [ -n "$TAG" ]; then
  step "Selecting image ${REGISTRY_IMAGE}:${TAG}"
  set_env_var VENUS_IMAGE "${REGISTRY_IMAGE}:${TAG}"
elif [ "$LOCAL" = true ]; then
  step "Selecting source build (venus:local)"
  set_env_var VENUS_IMAGE "venus:local"
fi

check_placeholders
resolve_api_port

IMAGE="$(get_env_var VENUS_IMAGE)"
[ -n "$IMAGE" ] || IMAGE="venus:local"

COMPOSE=(docker compose --env-file "$ENV_FILE" -f "$COMPOSE_FILE")

if [ "$NO_PULL" = false ] && is_registry_image "$IMAGE"; then
  step "Pulling $IMAGE"
  if ! docker pull "$IMAGE"; then
    err "failed to pull $IMAGE"
    echo "  Anonymous pull of ${REGISTRY_IMAGE} requires the GHCR package to be public."
    echo "  For private builds: docker login ghcr.io, or install from source without --tag."
    exit 1
  fi
else
  if is_registry_image "$IMAGE"; then
    warn "--no-pull given: using the local image $IMAGE if present (nothing is pulled or built)"
  else
    step "Building ${IMAGE} from source (the first build downloads npm/NuGet packages)"
    if ! "${COMPOSE[@]}" build; then
      err "docker compose build failed"
      echo "  Re-run to see the failing step: docker compose --env-file .env -f deploy/docker-compose.yml build"
      exit 1
    fi
  fi
fi

UP_ARGS=(up -d --no-build)

step "Starting the stack"
if ! "${COMPOSE[@]}" "${UP_ARGS[@]}"; then
  err "docker compose failed to start the stack"
  echo "  Inspect: docker compose --env-file .env -f deploy/docker-compose.yml ps"
  echo "  Logs:    docker compose --env-file .env -f deploy/docker-compose.yml logs --tail 100 migrate api"
  exit 1
fi

if ! wait_for_health "$WAIT_SECONDS"; then
  err "the API did not become healthy within ${WAIT_SECONDS}s"
  echo "  Status: docker compose --env-file .env -f deploy/docker-compose.yml ps"
  echo "  Logs:   docker compose --env-file .env -f deploy/docker-compose.yml logs --tail 100 migrate api"
  echo "  Guide:  deploy/README.md (Troubleshooting)"
  exit 1
fi

"${COMPOSE[@]}" ps || true

echo
ok "VENUS is running with image ${IMAGE}"
echo "  Open:     http://localhost:${API_PORT}  (replace localhost with this machine's host name/IP)"
echo "  Login:    $(get_env_var ADMIN_BOOTSTRAP_USERNAME) - password from ADMIN_BOOTSTRAP_PASSWORD in .env"
echo "  Status:   ./deploy/status.sh"
echo "  Logs:     docker compose --env-file .env -f deploy/docker-compose.yml logs -f api"
echo "  Update:   ./deploy/update.sh --tag <tag>"
echo "  Stop:     docker compose --env-file .env -f deploy/docker-compose.yml down"
echo "  Next:     set TELEGRAM__BOTTOKEN / MATOI__APIKEY, then put HTTPS in front (deploy/README.md)."

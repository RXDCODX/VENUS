#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "$0")/_common.sh"
cd_root

OUTPUT=""; CONTAINER="booru-autoposter-postgres-1"; DATABASE="autoposter"; USER="autoposter"; LOCAL=false
while [[ $# -gt 0 ]]; do
  case "$1" in
    --output) OUTPUT="$2"; shift 2 ;;
    --container) CONTAINER="$2"; shift 2 ;;
    --database) DATABASE="$2"; shift 2 ;;
    --user) USER="$2"; shift 2 ;;
    --local) LOCAL=true; shift ;;
    *) echo "Unknown option $1"; exit 1 ;;
  esac
done

if [ -z "$OUTPUT" ]; then
  stamp="$(date +%Y%m%d_%H%M%S)"
  OUTPUT="$REPO_ROOT/backups/autoposter_${stamp}.dump"
fi
mkdir -p "$(dirname "$OUTPUT")"

if [ "$LOCAL" = true ]; then
  require pg_dump
  step "Running local pg_dump"
  pg_dump -h localhost -U "$USER" -d "$DATABASE" -Fc -f "$OUTPUT"
else
  require docker
  step "Running pg_dump inside container $CONTAINER"
  docker exec "$CONTAINER" pg_dump -U "$USER" -d "$DATABASE" -Fc > "$OUTPUT"
fi

ok "Backup saved to $OUTPUT"

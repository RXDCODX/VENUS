#!/usr/bin/env bash
set -euo pipefail
HOST="${1:-localhost}"
PORT="${2:-5432}"
DB="${3:-autoposter}"
USER="${4:-autoposter}"
OUT_DIR="${5:-./backups}"

mkdir -p "$OUT_DIR"
TS="$(date +%Y%m%d-%H%M%S)"
FILE="$OUT_DIR/autoposter-$TS.dump"

echo "Creating backup: $FILE"
# Requires pg_dump in PATH and PGPASSWORD env var set
pg_dump -h "$HOST" -p "$PORT" -U "$USER" -d "$DB" -Fc -f "$FILE"
echo "Backup created: $FILE"
echo "Verify restore periodically: pg_restore --clean --if-exists -h <host> -U <user> -d <scratch_db> $FILE"

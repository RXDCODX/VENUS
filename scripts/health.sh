#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "$0")/_common.sh"

BASE_URL="http://localhost:8080"
while [[ $# -gt 0 ]]; do
  case "$1" in
    --base-url) BASE_URL="$2"; shift 2 ;;
    *) echo "Unknown option $1"; exit 1 ;;
  esac
done

for path in /health/live /health/ready; do
  url="$BASE_URL$path"
  if curl -fsS "$url" >/dev/null 2>&1; then ok "$path -> 200"; else err "$path -> failed"; fi
done

#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "$0")/_common.sh"
cd_root

BUILD=false; ALL=false
SERVICES=(postgres redis)
while [[ $# -gt 0 ]]; do
  case "$1" in
    --build) BUILD=true; shift ;;
    --all) ALL=true; shift ;;
    --services) shift; SERVICES=("$@"); break ;;
    *) echo "Unknown option $1"; exit 1 ;;
  esac
done

require docker
CF="$(compose_file)"
args=(compose -f "$CF" up -d)
[ "$BUILD" = true ] && args+=(--build)
if [ "$ALL" = false ]; then args+=("${SERVICES[@]}"); fi

step "Starting infrastructure"
run docker "${args[@]}"
ok "Infrastructure is up"

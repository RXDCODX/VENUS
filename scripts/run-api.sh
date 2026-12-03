#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "$0")/_common.sh"
cd_root

PROJECT="src/Venera.Api/Venera.Api.csproj"
CONFIG="Debug"; NOBUILD=false; BG=false
while [[ $# -gt 0 ]]; do
  case "$1" in
    --project) PROJECT="$2"; shift 2 ;;
    --config) CONFIG="$2"; shift 2 ;;
    --no-build) NOBUILD=true; shift ;;
    --background) BG=true; shift ;;
    *) echo "Unknown option $1"; exit 1 ;;
  esac
done

require dotnet
load_env
args=(run --project "$PROJECT" -c "$CONFIG")
[ "$NOBUILD" = true ] && args+=(--no-build)

step "Starting API ($PROJECT)"
if [ "$BG" = true ]; then
  nohup dotnet "${args[@]}" >/tmp/venera-api.log 2>&1 &
  echo "API started in background (PID $!); logs /tmp/venera-api.log"
else
  exec dotnet "${args[@]}"
fi

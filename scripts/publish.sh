#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "$0")/_common.sh"
cd_root

CONFIG="Release"; OUTPUT="publish"; DOCKER=false; TAG="latest"; FRONTEND=true; BACKEND=true
while [[ $# -gt 0 ]]; do
  case "$1" in
    --config) CONFIG="$2"; shift 2 ;;
    --output) OUTPUT="$2"; shift 2 ;;
    --docker) DOCKER=true; shift ;;
    --tag) TAG="$2"; shift 2 ;;
    --no-frontend) FRONTEND=false; shift ;;
    --no-backend) BACKEND=false; shift ;;
    *) echo "Unknown option $1"; exit 1 ;;
  esac
done

rm -rf "$OUTPUT"; mkdir -p "$OUTPUT"

if [ "$BACKEND" = true ]; then
  step "Publishing API ($CONFIG)"
  run dotnet publish src/BooruAutoposter.Api/BooruAutoposter.Api.csproj -c "$CONFIG" -o "$OUTPUT/api" /p:UseAppHost=false
fi

if [ "$FRONTEND" = true ]; then
  step "Building frontend"
  (cd web && npm run build)
  mkdir -p "$OUTPUT/web"
  cp -r web/dist/* "$OUTPUT/web/"
fi

if [ "$DOCKER" = true ]; then
  require docker
  step "Building Docker image booru-autoposter:$TAG"
  run docker build -t "booru-autoposter:$TAG" .
fi

ok "Published to $OUTPUT"
[ "$DOCKER" = true ] && ok "Docker image booru-autoposter:$TAG built"

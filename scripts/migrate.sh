#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "$0")/_common.sh"
cd_root

ACTION="update"; NAME=""; PROJECT="src/VENUS.Infrastructure/VENUS.Infrastructure.csproj"
STARTUP="src/VENUS.Api/VENUS.Api.csproj"; OUTDIR="Data/Migrations"; OUTPUT="efbundle"
while [[ $# -gt 0 ]]; do
  case "$1" in
    --action) ACTION="$2"; shift 2 ;;
    --name) NAME="$2"; shift 2 ;;
    --project) PROJECT="$2"; shift 2 ;;
    --startup) STARTUP="$2"; shift 2 ;;
    --output-dir) OUTDIR="$2"; shift 2 ;;
    --output) OUTPUT="$2"; shift 2 ;;
    *) echo "Unknown option $1"; exit 1 ;;
  esac
done

require dotnet
# dotnet-ef теперь локальный инструмент (.config/dotnet-tools.json), а не
# глобальный: без restore манифеста `dotnet ef` не существует. Restore
# идемпотентен и в сеть не ходит, если пакет уже в кэше.
step "Restoring local dotnet tools"
dotnet tool restore
load_env
common=(--project "$PROJECT" --startup-project "$STARTUP")

case "$ACTION" in
  add)
    [ -z "$NAME" ] && { err "Provide --name"; exit 1; }
    step "Adding migration '$NAME'"
    run dotnet ef migrations add "$NAME" "${common[@]}" --output-dir "$OUTDIR"
    ;;
  update)
    step "Applying migrations"
    run dotnet ef database update "${common[@]}"
    ;;
  bundle)
    step "Creating migration bundle"
    run dotnet ef migrations bundle "${common[@]}" -o "$OUTPUT"
    ;;
  remove)
    step "Removing last migration"
    run dotnet ef migrations remove "${common[@]}"
    ;;
  script)
    step "Generating SQL script"
    run dotnet ef migrations script "${common[@]}" -o migrations.sql
    ;;
  *) err "Unknown action $ACTION"; exit 1 ;;
esac
ok "Migration action '$ACTION' complete"

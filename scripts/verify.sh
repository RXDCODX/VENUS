#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "$0")/_common.sh"
cd_root

STRICT=false; UNIT_ONLY=false; NO_TESTS=false; NO_FRONTEND=false
while [[ $# -gt 0 ]]; do
  case "$1" in
    --strict) STRICT=true; shift ;;
    --unit-only) UNIT_ONLY=true; shift ;;
    --no-tests) NO_TESTS=true; shift ;;
    --no-frontend) NO_FRONTEND=true; shift ;;
    -h|--help)
      cat <<'USAGE'
Usage: ./scripts/verify.sh [options]

  --strict       формат .NET блокирует гейт (по умолчанию только предупреждает)
  --unit-only    только unit-тесты, без integration
  --no-tests     пропустить тесты
  --no-frontend  не собирать фронтенд

Порядок: restore -> формат -> сборка Release -> тесты -> сборка фронтенда.
USAGE
      exit 0 ;;
    *) echo "Unknown option $1"; exit 1 ;;
  esac
done

RESULTS=()

add_result() { RESULTS+=("$1|$2"); }

print_summary() {
  step "Итог verify"
  local entry status name
  for entry in "${RESULTS[@]}"; do
    status="${entry%%|*}"
    name="${entry#*|}"
    case "$status" in
      ok)   echo -e "  ${c_green}[ok]${c_reset}   $name" ;;
      warn) echo -e "  ${c_yellow}[warn]${c_reset} $name" ;;
      skip) echo -e "  ${c_yellow}[skip]${c_reset} $name" ;;
      *)    echo -e "  ${c_red}[fail]${c_reset} $name" ;;
    esac
  done
}

fail_gate() {
  add_result fail "$1"
  print_summary
  err "verify не пройден: $1"
  exit 1
}

require dotnet

step "Восстановление пакетов .NET"
dotnet restore VENUS.slnx || fail_gate "restore (dotnet restore VENUS.slnx)"
add_result ok "restore (dotnet restore VENUS.slnx)"

# Формат не блокирует по умолчанию: в репозитории есть унаследованный долг
# (порядок using, IDE0005, whitespace). --strict делает шаг блокирующим.
step "Проверка форматирования .NET"
if dotnet format VENUS.slnx --verify-no-changes; then
  add_result ok "формат .NET"
else
  if [ "$STRICT" = true ]; then
    fail_gate "формат .NET (--strict)"
  fi
  warn "Форматирование отличается от требуемого (не блокирует)."
  warn "Поправить: ./scripts/lint.sh --fix    Блокировать: ./scripts/verify.sh --strict"
  add_result warn "формат .NET (не блокирует; исправить: ./scripts/lint.sh --fix)"
fi

step "Сборка бэкенда (Release)"
if ! bash "$SCRIPT_DIR/build.sh" --no-frontend; then
  fail_gate "сборка бэкенда (Release)"
fi
add_result ok "сборка бэкенда (Release)"

if [ "$NO_TESTS" = true ]; then
  warn "Тесты пропущены (--no-tests)"
  add_result skip "тесты (--no-tests)"
elif [ "$UNIT_ONLY" = true ]; then
  if ! bash "$SCRIPT_DIR/test.sh" --unit-only; then
    fail_gate "unit-тесты"
  fi
  add_result ok "тесты (unit)"
else
  # test.sh по умолчанию гоняет unit + integration; frontend-тестов в
  # package.json нет, и test.sh сам предупреждает об этом и пропускает шаг.
  if ! bash "$SCRIPT_DIR/test.sh"; then
    fail_gate "тесты (unit + integration)"
  fi
  add_result ok "тесты (unit + integration)"
fi

if [ "$NO_FRONTEND" = true ]; then
  warn "Сборка фронтенда пропущена (--no-frontend)"
  add_result skip "сборка фронтенда (--no-frontend)"
elif [ ! -d web/node_modules ]; then
  warn "web/node_modules не найден — сборка фронтенда пропущена."
  warn "Установить зависимости: ./scripts/setup.sh (или cd web && npm ci)"
  add_result skip "сборка фронтенда (нет web/node_modules; ./scripts/setup.sh)"
else
  step "Сборка фронтенда"
  if ! bash "$SCRIPT_DIR/build.sh" --no-backend; then
    fail_gate "сборка фронтенда"
  fi
  add_result ok "сборка фронтенда"
fi

print_summary
ok "verify пройден — можно коммитить и пушить в свою ветку"

#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "$0")/_common.sh"
cd_root

BASE="master"; TITLE=""; DRAFT=false; DRY_RUN=false
while [[ $# -gt 0 ]]; do
  case "$1" in
    --title) TITLE="$2"; shift 2 ;;
    --draft) DRAFT=true; shift ;;
    --dry-run) DRY_RUN=true; shift ;;
    -h|--help)
      cat <<'USAGE'
Usage: ./scripts/pr.sh --title "feat: ..." [options]

  --title <text>  заголовок PR (conventional-коммит, по-русски)
  --draft         создать черновик PR
  --dry-run       напечатать команды и ничего не пушить

Ветка не должна быть master или orch/*/integration, рабочее дерево — чистым.
Тело PR содержит разделы: Что / Зачем / Как / Проверка / Миграция и откат.
USAGE
      exit 0 ;;
    *) echo "Unknown option $1"; exit 1 ;;
  esac
done

require git
require gh

branch=$(git rev-parse --abbrev-ref HEAD)
if [ -z "$branch" ] || [ "$branch" = "HEAD" ]; then
  err "Detached HEAD: переключитесь на рабочую ветку перед открытием PR."
  exit 1
fi

if [ "$branch" = "master" ]; then
  err "Текущая ветка — master. Работа идёт в отдельной ветке, PR открывается из неё."
  exit 1
fi

case "$branch" in
  orch/*/integration)
    err "Текущая ветка '$branch' — интеграционная. PR в master открывается из тематической ветки, а не из неё."
    exit 1
    ;;
esac

if [ -n "$(git status --porcelain)" ]; then
  err "Рабочее дерево грязное — закоммитьте изменения или спрячьте их (git stash) и повторите."
  git status --porcelain | sed 's/^/  /'
  exit 1
fi

if [ -z "$TITLE" ]; then
  err "Нужен --title: conventional-коммит по-русски, например 'feat: validate uploads'."
  exit 1
fi

BODY=$(cat <<'EOF'
## Что
<одно предложение: какое поведение изменилось>

## Зачем
<проблема или требование, из которого это следует; ссылка на задачу>

## Как
<ключевые решения и почему именно так>

## Проверка
локально: ./scripts/verify.sh — <впишите результат: зелёный / не запускался>
CI: <ссылка на прогон после пуша>

## Миграция и откат
<что нужно владельцу: переменные, миграции, перезапуск; как откатить — или «не требуется»>
EOF
)

if [ "$DRY_RUN" = true ]; then
  step "Dry run: ничего не пушится и не создаётся"
  echo "  git push -u origin $branch"
  if [ "$DRAFT" = true ]; then
    echo "  gh pr create --base $BASE --head $branch --draft --title \"$TITLE\" --body <шаблон ниже>"
  else
    echo "  gh pr create --base $BASE --head $branch --title \"$TITLE\" --body <шаблон ниже>"
  fi
  echo
  echo "  Тело PR:"
  echo "$BODY" | sed 's/^/    /'
  ok "Dry run завершён: ветка $branch -> $BASE, ничего не отправлено"
  exit 0
fi

if ! gh auth status >/dev/null 2>&1; then
  err "gh не залогинен. Выполните: gh auth login"
  exit 1
fi

step "Пуш ветки $branch"
git push -u origin "$branch"

existing=$(gh pr view --json url -q .url 2>/dev/null || true)
if [ -n "$existing" ]; then
  warn "PR для этой ветки уже открыт: $existing"
  ok "Ветка запушена, новый PR не создавался"
  exit 0
fi

args=(pr create --base "$BASE" --head "$branch" --title "$TITLE" --body "$BODY")
[ "$DRAFT" = true ] && args+=(--draft)

step "Создание PR в $BASE"
if ! gh "${args[@]}"; then
  err "gh pr create не удался. Проверить существующие PR: gh pr list --head $branch"
  exit 1
fi

ok "PR создан"

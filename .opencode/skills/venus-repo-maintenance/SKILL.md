---
name: venus-repo-maintenance
description: Cross-cutting change checklist for VENUS — adding a package, project, migration, script, Docker/compose or .env variable, renaming or deleting anything, and how CI, docs, scripts parity and the branch/PR gate actually work. Use when a change touches more than one top-level area or before finishing any branch.
---

# VENUS repo maintenance

Правило одно: изменение в VENUS почти всегда затрагивает больше одного места.
Ниже — фактические места и чек-листы «что ещё обязано измениться».

## Сквозные изменения

| Что меняется | Что ещё обязано измениться |
|---|---|
| Новая NuGet-зависимость | `PackageVersion` в `Directory.Packages.props`; `PackageReference` без `Version` в нужном `.csproj` (иначе **NU1008**); `dotnet restore VENUS.slnx`. Версии нигде больше не дублируются. |
| Новый `.csproj` | `VENUS.slnx` (папка `/src/` или `/tests/`) + строка `COPY <path>.csproj` в `Dockerfile` до `dotnet restore`. Детали — skill `venus-project-structure`. |
| Новая миграция | Только `./scripts/migrate.sh --action add --name X`; файлы в `src/VENUS.Infrastructure/Data/Migrations`. Применение — на старте (`Program.cs`) или `--action update`. Убедись, что миграция не ломает `APP__AutoMigrate`. |
| Новый скрипт | `scripts/X.sh` **и** `scripts/X.ps1` с теми же флагами; запись в `scripts/README.md`; CI скрипты не запускает — проверяй локально сам. |
| Dockerfile | Список `COPY ... .csproj` синхронизирован с `VENUS.slnx`; targets `final`/`migrate` сохраняют смысл; healthcheck compose'а ходит на `/health/live` через `curl` из образа. |
| `deploy/docker-compose.yml` | `env_file: ../.env` и `environment:` не конфликтуют; `${...}` интерполяция объявлена в `.env.example`; обнови `deploy/README.md` («What gets deployed», «Configuration reference») и сверь `deploy/install.sh`, `update.sh`, `status.sh` и их `.ps1`. |
| Новая переменная конфигурации | `.env.example` + дефолт в `appsettings.json` (если нужен) + таблица в `deploy/README.md` + `docs/deployment.md` (список обязательных). Секреты — только в `.env`, которого в репозитории нет. |

## Паритет скриптов

В `scripts/` 16 пар, у каждого `.sh` есть `.ps1` с тем же поведением:
`backup, build, clean, health, infra-down, infra-up, lint, migrate, pr, publish,
run-api, run-web, run, setup, test, verify` (+ `_common.sh`/`_common.ps1`).

- Обе версии меняются одним коммитом. Скрипт без пары — недоделка.
- Флаги пишутся по-разному: в bash `--no-backend`, `--fix`, `--strict`; в
  PowerShell — `-Backend:$false`, `-Fix`, `-Strict`. Смысл и дефолты совпадают
  (`build`: backend+frontend оба включены).
- После правки — обновить `scripts/README.md`: список скриптов, флаги,
  поведение блокирующих/неблокирующих шагов.
- `verify` — локальный гейт: restore → формат (не блокирует без `--strict`)
  → Release build → тесты → фронтенд (только если есть `web/node_modules`).
  В PowerShell он всегда завершается `exit 0` при успехе, даже если
  неблокирующая проверка формата вернула 1.

## `.env` и секреты

- В репозитории есть только `.env.example`; `.env` в `.gitignore`
  (`.env`, `.env.*`, исключение `!.env.example`). Секретов в git быть не может.
- Compose читает `.env` через `env_file: ../.env`, а интерполяцию
  (`VENUS_IMAGE`, `POSTGRES_*`, `API_PORT`, `MATOI_TAG`) — через
  `--env-file .env`; deploy-скрипты передают его сами.
- `APP__AutoMigrate` в `.env` **не добавлять**: compose задаёт его только
  сервису `migrate`, иначе значение через `env_file` достанется и `api`.
- `install.sh`/`install.ps1` отказываются стартовать, пока
  `TELEGRAM__BOTTOKEN`, `POSTGRES_PASSWORD`, `ADMIN_BOOTSTRAP_PASSWORD`,
  `DATABASE__CONNECTIONSTRING` содержат `change_me`.
- Новая переменная: добавить в `.env.example` с комментарием, в
  `deploy/README.md` (таблица), при необходимости — в `appsettings.json`
  (дефолт для локального `dotnet run`) и `docs/deployment.md`.

## Безопасный sweep при переименовании/удалении

```bash
git grep -n -i "<старое-имя>" -- . ':!**/bin' ':!**/obj' ':!web/node_modules'
git grep -n "<старое-имя>" -- VENUS.slnx Dockerfile .github deploy scripts web docs AGENTS.md
```

Проверить по списку: `*.cs`/`*.csproj`, `VENUS.slnx`, `Dockerfile`, `.github/workflows/*`,
`deploy/docker-compose.yml` и deploy-скрипты, `scripts/*.sh|ps1` + `scripts/README.md`,
`web/src`, `docs/`, `AGENTS.md`, `README.md`. Затем — `./scripts/verify.sh`.

Удаление проекта/пакета: убрать `ProjectReference`/`PackageReference` у всех
потребителей, запись из `VENUS.slnx`, строку `COPY` из `Dockerfile`,
`PackageVersion` из `Directory.Packages.props` (если пакет больше нигде не нужен).

## CI: что реально проверяется

`.github/workflows/ci.yml`, три job'а:

- **backend** (ubuntu, сервисы `postgres:17-alpine` + `redis:7-alpine`):
  `dotnet restore` → `dotnet format --verify-no-changes || true` → `dotnet build -c
  Release` (блокирует) → `dotnet test -c Release` (блокирует, но тестов сейчас
  ноль) → `dotnet list package --vulnerable || true`.
- **frontend**: `npm ci || npm install` → `npm run lint || true` →
  `npm run build` (блокирует) → `npm test -- --run || true` (скрипта `test` в
  `web/package.json` нет) → `npm audit || true`.
- **docker** (`needs: [backend, frontend]`): собирает targets `final` и
  `migrate`; same-repo PR публикует `pr-<n>` теги в GHCR, push в ветку и fork PR —
  только smoke-build без push.

`.github/workflows/release.yml` вызывает `ci.yml` как жёсткий гейт и публикует
образ по тегам `v*` (+ `workflow_dispatch`). Вывод: новый тестовый проект без
записи в `VENUS.slnx` не увидит `dotnet test`; новый скрипт CI не запускает
вообще; проверка, помеченная `|| true`, в CI не блокирует — не путай её
зелёный статус с проверенным кодом.

## Документация

Обновляется в том же коммите, что и поведение:

- `AGENTS.md` — layout, команды, gotchas (это входная точка для агентов).
- `scripts/README.md` — скрипты, флаги, `verify`/`pr`.
- `docs/deployment.md` — деплой, обязательные переменные, миграции, backup.
- `docs/runbook.md` — локальный запуск, ручные EF-команды, troubleshooting.
- `deploy/README.md` — kit, теги образов, «Configuration reference».
- `README.md` — quick start, если изменился способ запуска.
- `web/package.json` — если меняются frontend-скрипты (тестового нет).

## Завершение работы

1. Отдельная ветка от `master` (`git switch -c <type>/<short-name>`). Прямые
   коммиты в `master` запрещены; `pr.ps1` откажется работать на `master` и на
   `orch/*/integration`.
2. `./scripts/verify.sh` (`.\scripts\verify.ps1`) — exit 0. Помни, что означают
   `[warn]` формата, `[skip]` фронтенда без `node_modules` и «нет доступных
   тестов»; см. skill `make-no-mistake`.
3. Коммит — conventional, одна причина: `docs(skills): add ...`, не `wip`.
4. `./scripts/pr.sh --title "<type>: <что>"` (или `pr.ps1 -Title ...`) — push
   текущей ветки и PR в `master`. Сначала можно `--dry-run`/`-DryRun`.
5. В теле PR заполнить «Проверка» фактическим результатом verify — шаблон
   оставляет placeholder, выдумывать результат нельзя.

Один коммит — один смысл. Рефакторинг, поведение и документация не смешиваются
без причины; чужие незакоммиченные файлы и `bin/`/`obj/`/`.env` в коммит не идут.

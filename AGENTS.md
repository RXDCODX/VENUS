# AGENTS.md

Правила работы в репозитории VENUS: команды, границы слоёв и фактическое состояние гейтов. Детали реализации — в skills из `.opencode/skills/`, не дублировать их здесь и не восстанавливать по памяти. При расхождении верить коду и конфигурации (последний раздел).

## Project

VENUS — сервис автопостинга: ASP.NET Core (.NET 10) API находит изображения на Booru-площадках и публикует их в Telegram-каналы через Matoi, SPA на React 19/Vite управляет конфигурациями, очередью и историей.

Бэкенд — монолит из пяти слоёв в `src/`: один процесс API, одна PostgreSQL, планировщик Quartz внутри того же процесса. Микросервисов, gRPC, RabbitMQ и отдельного gateway нет; не проектировать их.

## Layout

- `src/VENUS.Domain` — сущности и enum'ы; без EF Core, HTTP и Quartz.
- `src/VENUS.Common` — `Result`/`Error`, `IClock`/`SystemClock`.
- `src/VENUS.Application` — контракты сервисов и клиентов, DTO, `CronHelper`.
- `src/VENUS.Infrastructure` — EF Core + PostgreSQL, Quartz jobs, HTTP-клиенты Matoi и Telegram, реализации сервисов.
- `src/VENUS.Api` — entrypoint: DI-композиция, контроллеры, cookie-auth, antiforgery, health, раздача SPA.
- `tests/VENUS.{UnitTests,IntegrationTests}` — xunit v2; тестовых файлов и `ProjectReference` пока нет.
- `web/` — React 19 + TypeScript + Vite. Сгенерированные API-типы в git не попадают (правило в `.gitignore`).
- `deploy/docker-compose.yml` — postgres, redis, matoi, api, migrate; рядом deployment kit `deploy/README.md`.
- `scripts/` — парные `.sh`/`.ps1` хелперы; запускать из корня, пути разрешаются сами.
- `docs/` — архитектура, деплой, runbook, планы; `.qa/` — тест-план.
- `.opencode/skills/` — skills (см. раздел Skills).

В корне репозитория нет каталогов `VENUS.*`: реальные проекты лежат в `src/` и `tests/`. Если в рабочем каталоге появится `VENUS.Api/`, `VENUS.Domain/` и подобные каталоги рядом с `src/` — это устаревший скаффолд `dotnet new webapi` с weatherforecast: в `VENUS.slnx` его нет, код оттуда не переносить и не чинить.

## Быстрый старт и команды

Первый запуск: `setup` → `infra-up` → `run`. Скрипты парные; ниже Windows (PowerShell) и Unix (bash).

| Действие | Windows | Unix |
|---|---|---|
| Инструменты, `.env`, зависимости | `.\scripts\setup.ps1` | `./scripts/setup.sh` |
| postgres + redis (`-All`/`--all` добавляет matoi, `-Build`/`--build` пересобирает) | `.\scripts\infra-up.ps1` | `./scripts/infra-up.sh` |
| API + Vite вместе (`-NoInfra`, `-InfraOnly`) | `.\scripts\run.ps1` | `./scripts/run.sh` |
| Только API (грузит `.env`, Debug) | `.\scripts\run-api.ps1` | `./scripts/run-api.sh` |
| Сборка, Release по умолчанию | `.\scripts\build.ps1` | `./scripts/build.sh` |
| Тесты | `.\scripts\test.ps1` | `./scripts/test.sh` |
| Форматирование и линт | `.\scripts\lint.ps1 -Fix` | `./scripts/lint.sh --fix` |
| Гейт перед пушем | `.\scripts\verify.ps1` | `./scripts/verify.sh` |
| Миграции | `.\scripts\migrate.ps1 -Action add -Name X` | `./scripts/migrate.sh --action add --name X` |
| Push ветки и PR в `master` | `.\scripts\pr.ps1 -Title "feat: ..."` | `./scripts/pr.sh --title "feat: ..."` |

Флаги `test`: `-Unit`, `-Integration`, `-Frontend`, `-All`, `-StartInfra`, `-Filter <expr>`, `-Coverage`, `-Configuration`; Unix — `--unit-only`, `--integration-only`, `--frontend-only`, `--all`, `--start-infra`, `--filter`, `--coverage`, `--config`. Без флагов включаются unit, integration и фронтовый шаг; фронтовый шаг только предупреждает и пропускается — в `web/package.json` нет скрипта `test`.

Флаги `verify`: `-Strict` (`--strict`) делает проверку формата блокирующей, `-UnitOnly` (`--unit-only`), `-NoTests` (`--no-tests`), `-NoFrontend` (`--no-frontend`).

Флаги `migrate`: `-Action`/`--action` (`add|update|bundle|remove|script`), `-Name`/`--name`, `-Project`/`--project`, `-Startup`/`--startup`, `-OutputDir`/`--output-dir`, `-Output`/`--output`. Флаги `pr`: `-Title`/`--title` (обязателен), `-Draft`/`--draft`, `-DryRun`/`--dry-run`.

Точные команды для точечной проверки:

```bash
dotnet build VENUS.slnx -c Release
dotnet test tests/VENUS.UnitTests/VENUS.UnitTests.csproj --filter "FullyQualifiedName~CronHelper"
cd web && npm run build      # tsc -b && vite build
cd web && npm run lint       # oxlint
```

### Подводные камни окружения

- `.env` не подхватывается ASP.NET Core автоматически: его читают скрипты (`run-api.sh` через `load_env`) и `deploy/docker-compose.yml` через `env_file`. Обычный `dotnet run` берёт `src/VENUS.Api/appsettings.json`, где БД — `localhost`.
- В `.env.example` `DATABASE__CONNECTIONSTRING` указывает на `Host=postgres` (имя compose-сервиса). Для запуска API вне Docker переопределить хост на `localhost`.
- Миграции применяются на старте, если `IsDevelopment()` **или** `APP:AutoMigrate=true`; в `src/VENUS.Api/appsettings.json` флаг уже `true`. При падении `MigrateAsync` код откатывается на `EnsureCreatedAsync`. Таблицы Quartz (`qrtz_`) создаются из встроенного SQL-ресурса, если их нет.
- Bootstrap-админ создаётся, когда таблица пользователей пуста: `ADMIN_BOOTSTRAP_USERNAME`/`ADMIN_BOOTSTRAP_PASSWORD`. В non-production без переменных берутся `admin`/`Admin123!`, в production старт без них падает.
- Аутентификация — Identity cookie, антифоргери — заголовок `X-XSRF-TOKEN` и cookie `XSRF-TOKEN`. Фронтенд обязан получить токен через `GET /api/v1/auth/xsrf` и отправлять заголовок в небезопасных запросах; `web/src/api/client.ts` уже это делает.
- Health: `/health/live` не выполняет проверок, `/health/ready` проверяет БД. Compose healthcheck смотрит на `/health/live`.
- Quartz кластеризуется только при `QUARTZ__ISCLUSTERED=true` (так в `.env.example`); в `src/VENUS.Api/appsettings.json` — `false`. Включать кластеризацию только для нескольких инстансов.
- В `web/package.json` нет скрипта `test`: `npm test` — ожидаемая ошибка, `scripts/test.sh`/`test.ps1` предупреждают и пропускают шаг.
- `global.json` фиксирует SDK `10.0.0` с `rollForward: latestMajor`, поэтому установленный 11.x собирает решение. Если rollForward отключат, понадобится .NET 10 SDK.

## Рабочий процесс

1. Работать в отдельной ветке `feat/*`, `fix/*`, `chore/*` или `docs/*`. Прямые коммиты в `master` запрещены; `scripts/pr.ps1`/`scripts/pr.sh` отказываются работать из `master` и из `orch/*/integration`.
2. Изменение поведения начинать с теста: Red → Green → Refactor. Тест, который ничего не утверждает, изменением не считается.
3. Перед пушем прогнать `./scripts/verify.ps1` (`.sh`) и добиться кода 0. `[warn]` по форматированию допустим только при отсутствии новых расхождений (см. «Форматирование и известный долг»).
4. Пушить только свою ветку и открывать PR в `master` через `.\scripts\pr.ps1 -Title "..."` (`./scripts/pr.sh --title "..."`). Скрипт не коммитит и не мержит; рабочее дерево перед ним должно быть чистым.
5. Тело PR заполнять по шаблону **Что / Зачем / Как / Проверка / Миграция и откат**. В «Проверке» — реально выполненные команды и их результат, а не «должно работать».
6. Перед завершением просмотреть полный diff (`git diff`, `git diff --staged`) и поискать остаточные ссылки на переименованные/удалённые символы, ключи конфигурации, порты и файлы.
7. Задача считается выполненной только когда ветка запушена и PR открыт. Локальный коммит без PR — незавершённая работа.

## Архитектурные инварианты

- Направление зависимостей: `Api → {Application, Infrastructure, Common}`, `Infrastructure → {Application, Domain, Common}`, `Application → {Domain, Common}`. Обратных ссылок нет; `Domain` и `Common` не знают ни о ком. `Api` не ссылается на `Domain` напрямую.
- Перед добавлением, разделением, объединением, перемещением или переименованием `.csproj` и перед добавлением папки-слоя загрузить skill `venus-project-structure`.
- Версия пакета — только в `Directory.Packages.props`; `Version` в `PackageReference` даёт ошибку restore NU1008, а не предупреждение. Новый пакет: `PackageVersion` в props, затем `PackageReference` без версии.
- Общие свойства (`net10.0`, `ImplicitUsings`, `Nullable`, `IsPackable=false`, `TreatWarningsAsErrors`, `NoWarn NU1902;NU1903`) — в `Directory.Build.props`. Новый `.csproj` их не повторяет: только `Sdk`, ссылки и реальные отличия.
- Новый `.csproj` получает запись в `VENUS.slnx` **и** строку `COPY <путь>/<проект>.csproj <каталог>/` в `Dockerfile` до `dotnet restore VENUS.slnx`. `Directory.Packages.props` и `Directory.Build.*` уже копируются явно — без них restore в образе падает (NU1015) при рабочем локальном restore.
- Миграции создавать только скриптом `./scripts/migrate.sh --action add --name X`, файлы — в `src/VENUS.Infrastructure/Data/Migrations`. Применённую миграцию не редактировать.
- Тесты — против настоящего PostgreSQL (compose или Testcontainers). EF InMemory и SQLite запрещены: код опирается на `FOR UPDATE SKIP LOCKED`, snake_case, Npgsql-параметры и NodaTime.
- Секретов нет в репозитории, `.env`, примерах конфигурации, логах и URL. `TELEGRAM__BOTTOKEN` и `MATOI__APIKEY` приходят только из окружения.
- Скрипты в `scripts/` обязаны быть парными: одинаковые имена, флаги и поведение у `.sh` и `.ps1`. Меняя один, менять оба и `scripts/README.md`.

## Стиль и качество

Короткий свод; полные правила — skill `venus-code-conventions`.

- File-scoped namespaces, отступ 4 пробела, скобки на новой строке, `System`-директивы первыми.
- `.cs`, `.csproj`, `.slnx`, `.props`, `.targets` — CRLF; остальное, включая `.md` и `.sh`, — LF. Так задано в `.editorconfig` и `.gitattributes`; не перезаписывать.
- Nullable включён глобально; `!` — только после доказанной проверки.
- `TreatWarningsAsErrors=true`: предупреждение валит сборку. Чинить код; глушить точечно (`NoWarn`/`WarningsNotAsErrors` у конкретного проекта) и с комментарием-причиной.
- `async`/`await` без `.Result` и `.Wait()`; `CancellationToken` — последний параметр с `ct = default` и прокинут в EF/HTTP. Отмену не глотать.
- Ожидаемый бизнес-отказ — `Result`/`Error` с кодом (`not_found`, `conflict`, `invalid_state`, `validation_error`), а не исключение. Системная ошибка — исключение на границе.
- Ошибки не глотать: пустой `catch` допустим только для best-effort (пауза/удаление Quartz-триггера, разбор необязательных форм ответа Matoi) и с указанием причины.
- Логи — `ILogger<T>` со структурированными параметрами (`provider={Provider}`), а не интерполяцией строк. Токены и секреты не логировать.
- Контроллер тонкий: DTO → сервис из Application → `Result` → HTTP-статус. Бизнес-логика и EF-запросы — в Infrastructure/Application; исключение — существующий `MediaController`.
- Настройки — через options pattern (`IOptions<MatoiOptions>`, `IOptions<TelegramOptions>`); ключи окружения плоские (`DATABASE__CONNECTIONSTRING`).

## Форматирование и известный долг

`dotnet format VENUS.slnx --verify-no-changes` сейчас **красный**: порядок using/IMPORTS, IDE0005 (лишние using) и whitespace в отдельных файлах, включая `src/VENUS.Infrastructure/Services/ConfigService.cs` и контроллеры `VENUS.Api`. Это унаследованный долг, а не разрешение.

- `./scripts/verify.*` печатает на этом шаге `[warn]` и не блокирует гейт; `--strict`/`-Strict` делает шаг блокирующим.
- Правило: новая правка не добавляет новых расхождений. Перед пушем обязателен `./scripts/lint.sh --fix` (`.\scripts\lint.ps1 -Fix`).
- Не утверждать «формат ок», пока проверка красная. Не отключать шаг и не добавлять `|| true` вместо починки.

## Тесты

- Сейчас в `tests/VENUS.UnitTests` и `tests/VENUS.IntegrationTests` ноль тестовых файлов и ноль `ProjectReference`. `dotnet test` завершается кодом 0 с сообщением «нет доступных тестов», поэтому зелёный прогон ничего не доказывает.
- Первые тесты брать из `.qa/test-plan.md`: там перечислены области, типы тестов и конкретные ожидания.
- Запуск и разбор вывода — skill `dotnet-test-run` (xunit v2 + VSTest, фильтр `--filter "FullyQualifiedName~X"`). Фикстуры, заглушки `IMatoiClient`/`ITelegramClient`, запрет сети — skill `backend-test-helpers`.
- Интеграционные тесты требуют PostgreSQL и Redis. `./scripts/test.sh --integration-only --start-infra` поднимает compose и идемпотентно создаёт базу `autoposter_test`. Строку `DATABASE__CONNECTIONSTRING` скрипт экспортирует только если порт postgres опубликован: `deploy/docker-compose.yml` намеренно публикует порт только у сервиса `api`. Без опубликованного порта (обычный compose, локальный dev-оверрайд не задан) печатается WARN, и тесты с хоста к базе не подключатся — запускай их внутри сети compose или через Testcontainers.
- Тест без утверждений и тест, тихо пропущенный при недоступной БД, покрытием не считаются.

## CI

`.github/workflows/ci.yml`, джобы `backend`, `frontend`, `docker`.

- Блокируют: `dotnet restore`, `dotnet build -c Release --no-restore`, `dotnet test -c Release --no-build` (Postgres `17-alpine` и Redis как services), `npm ci || npm install`, `npm run build` (`tsc -b && vite build`).
- Не блокируют (`|| true`): `dotnet format --verify-no-changes`, `npm run lint`, `npm test -- --run` (скрипта нет), `dotnet list package --vulnerable --include-transitive`, `npm audit --audit-level=high`.
- `docker` идёт только после зелёных `backend` и `frontend`: собирает образы `final` и `migrate`, для PR из этого же репозитория публикует `pr-<number>` в GHCR.
- CI гоняет решение целиком, поэтому новый тестовый проект проверяется только после записи в `VENUS.slnx`. Новый скрипт CI не проверяет вообще — его проверка остаётся локальной.

## Skills

Детали не дублировать в этом файле: загружать skill по необходимости.

| Skill | Когда использовать |
|---|---|
| `venus-project-structure` | Границы пяти проектов, куда класть тип, любое изменение состава `.csproj` |
| `venus-code-conventions` | Реализация C#, async/`CancellationToken`, `Result`, EF Core, Quartz, тесты, фронтенд |
| `venus-repo-maintenance` | Сквозные правки: пакет, проект, миграция, скрипт, Docker/compose, `.env`, переименование |
| `dotnet-test-run` | Запуск и фильтрация .NET-тестов, разбор вывода VSTest |
| `backend-test-helpers` | Тесты в `tests/`: фикстуры, PostgreSQL, `CancellationToken`, заглушки клиентов |
| `frontend-type-check` | Проверка `web/`: `npm ci`, oxlint, `tsc -b && vite build` |
| `code-review` | Ревью ветки или PR по двум осям: стандарты репозитория и соответствие задаче |
| `code-review-and-quality` | Многомерное ревью перед мержем: корректность, читаемость, архитектура, security, performance |
| `make-no-mistake` | Финальная самопроверка: реальный гейт, реальный diff, только проверенные утверждения |
| `build-for-good-ux` | UI/UX: состояния загрузки, ошибок и пустоты, обратная связь, доступность |

Skills лежат только в `.opencode/skills/`; зеркала для mimocode в VENUS нет — обновлять одну копию.

## Документация

- `docs/README.md` — индекс: архитектура, деплой, runbook, планы, правила.
- `docs/architecture.md` — состав решения, рантайм, поток публикации, Quartz, данные, фронтенд.
- `.qa/test-plan.md` — что покрывать и по каким правилам.
- `docs/plans/*` — проектные заметки и история решений, не контракт. Пункт плана считается выполненным только когда изменение есть в коде и проверяется файлами или тестами.

## Источники истины и устаревшие материалы

При расхождении верить коду и конфигурации: `VENUS.slnx`, `Directory.Build.props`, `Directory.Build.targets`, `Directory.Packages.props`, `.config/dotnet-tools.json`, `global.json`, `Dockerfile`, `deploy/docker-compose.yml`, `src/**/appsettings*.json`, `.github/workflows/*`, `scripts/*`.

- `docs/plans/*` — планы и предложения; API, схему БД и поведение не задают.
- Каталоги `VENUS.*` в корне (если такие появятся) — устаревший скаффолд `dotnet new webapi`, в решение не входят.
- Этот файл описывает состояние репозитория; при изменении команд, гейтов или структуры обновлять его в том же PR.

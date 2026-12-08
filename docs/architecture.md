# Архитектура VENUS

Сервис автоматического поиска изображений на Booru-площадках и публикации их в Telegram-каналы через [Matoi](https://github.com/sinkaroid/matoi). Документ описывает только то, что реализовано в `src/` и `web/`; планы и предложения лежат в [`plans/`](plans/README.md) и требованиями не являются.

## Состав решения

Пять проектов бэкенда (`VENUS.slnx`) и два тестовых проекта.

| Проект | Роль | Ссылается на |
|---|---|---|
| `src/VENUS.Api` | Entrypoint: ASP.NET Core host, контроллеры, аутентификация, health, раздача SPA | Application, Infrastructure, Common |
| `src/VENUS.Application` | Контракты (`IConfigService`, `IPublicationService`, `IMatoiClient`, `ITelegramClient`), DTO, `CronHelper` | Domain, Common |
| `src/VENUS.Domain` | Сущности и enum'ы, без внешних зависимостей кроме NodaTime | — |
| `src/VENUS.Infrastructure` | Реализации: EF Core + PostgreSQL, Quartz, HTTP-клиенты Matoi и Telegram, `ConfigService`, `PublicationService` | Application, Domain, Common |
| `src/VENUS.Common` | `Result`, `IClock`/`SystemClock` | — |
| `tests/VENUS.UnitTests`, `tests/VENUS.IntegrationTests` | xunit-проекты; пока не содержат ни одного тестового файла и не ссылаются ни на один проект решения | — |

Направление зависимостей — внутрь: `Api` собирает граф (`AddApplication()` в `src/VENUS.Application/DependencyInjection.cs` пуст, вся регистрация в `AddInfrastructure()`), `Infrastructure` зависит от `Application`/`Domain`, а `Domain` и `Common` не знают ни о ком. Обратных ссылок из `Domain` в `Infrastructure` нет.

## Рантайм ASP.NET Core

`src/VENUS.Api/Program.cs` задаёт конвейер:

1. Serilog с JSON-выводом в консоль (`ReadFrom.Configuration` + `JsonFormatter`).
2. `AddApplication()` + `AddInfrastructure(configuration)`.
3. Identity-cookie: `DefaultScheme = IdentityConstants.ApplicationScheme`, cookie `HttpOnly`, `SameSite=Lax`, срок 12 часов. Для путей `/api/*` вместо редиректа на логин отдаётся `401`, вместо access denied — `403` (`OnRedirectToLogin`/`OnRedirectToAccessDenied`).
4. Antiforgery: заголовок `X-XSRF-TOKEN`, cookie `XSRF-TOKEN` (`HttpOnly = false`, чтобы JS мог прочитать токен).
5. Rate limiter `login`: 5 запросов в минуту, окно фиксированное, очередь 0.
6. `AddControllers()`, Swagger только в Development, `AddProblemDetails()`.
7. Health checks: `AddDbContextCheck<AppDbContext>("database")`.

Порядок middleware: `UseSerilogRequestLogging` → `UseRouting` → `UseRateLimiter` → `UseAuthentication` → `UseAuthorization` → `UseAntiforgery` → `MapHealthChecks` → `MapControllers` → `UseDefaultFiles`/`UseStaticFiles`/`MapFallbackToFile("index.html")`.

Health-эндпоинты: `/health/live` регистрируется с `Predicate = _ => false`, то есть не запускает ни одной проверки; `/health/ready` выполняет проверку БД. Compose healthcheck api использует `/health/live`.

Аутентификация (`src/VENUS.Api/Controllers/AuthController.cs`, база `api/v1/auth`): `POST login` (`AllowAnonymous`, `IgnoreAntiforgeryToken`, политика `login`), `POST logout`, `GET me`, `GET xsrf` (все кроме `login` — `[Authorize]`). `xsrf` вызывает `IAntiforgery.GetAndStoreTokens` и выставляет cookie `XSRF-TOKEN`; фронтенд читает её и отправляет заголовок `X-XSRF-TOKEN`.

Остальные контроллеры (`src/VENUS.Api/Controllers/`): `ConfigsController` (`api/v1/configs` — CRUD, enable/disable, validate канала, search-test, queue, publications), `PublicationsController` (`api/v1/publications/{id}`, retry, cancel, resolve-unknown, `queue`, `history`), `MediaController` (`api/v1/media/preview/{candidateId}` — проксирует превью через Matoi, лимит 5 МБ), `SystemController` (`dashboard/stats`, `cron/preview`, `timezones`, `providers`). Все, кроме `auth/login`, требуют аутентификации.

## Поток публикации

1. **Конфигурация.** `ConfigsController` → `ConfigService.CreateAsync`/`UpdateAsync` валидирует имя, chat id, теги (≤2000), cron (`CronHelper.IsValid`), timezone (`TZConvert`), хотя бы один включённый провайдер, непустой список рейтингов, `MaxQueueSize`. Валидация отклоняет `MaxQueueSize` вне 1..1000 (`validation_error`), после чего сохранённое значение клампится в 1..500. Канал проверяется через Telegram (`getChat` + `getChatMember`, нужен статус administrator/creator с `can_post_messages`). Новая конфигурация создаётся с `Enabled = false`.
2. **Подбор кандидатов.** `DiscoveryJob` (каждые 30 минут) перебирает включённые конфигурации и вызывает `PublicationService.RunDiscoveryAsync`. Провайдеры сортируются по `Priority`, запрос идёт в `MatoiClient.SearchPostsAsync(provider, tags, limit: 20, page: SearchPageCursor)`. Ответ маппится в `MatoiSearchState` (`Success`/`Empty`/`RateLimited`/`Unauthorized`/`Timeout`/`UpstreamError`/`InvalidResponse`/`GatewayUnavailable`), состояние пишется в `ProviderHealth` (cooldown при 429 и после 5 подряд ошибок). Рейтинг нормализуется `ConfigService.NormalizeRating` и фильтруется `IsRatingAllowed` (`UnknownRatingPolicy`), дубликаты отсекаются по паре `(ProviderKey, ExternalPostId)`, слот считается `ComputeNextSlotAsync` по cron конфигурации. После первого провайдера, давшего результаты, цикл прерывается (priority failover).
3. **Публикация.** `PublishingJob` вызывает `PublicationService.PublishDueAsync`: атомарный claim через raw SQL `UPDATE ... FOR UPDATE SKIP LOCKED` (lease 2 минуты, `claimed_by` = `APP:INSTANCE_ID` либо `MachineName-Pid`), проверка `SendWindows` (`TELEGRAM:MINSENDINTERVALSECONDS`), создание `PublicationAttempt`, скачивание файла `MatoiClient.OpenMediaAsync` (лимит `MEDIA:MAXBYTES`, по умолчанию 10 МБ), отправка `TelegramClient.SendPhotoAsync` (multipart `sendPhoto`, подпись из первых 10 тегов). Ошибки классифицируются в `TelegramErrorCategory`: `429` → `RetryWait` с `retry_after`, 5xx/сеть → retry с экспоненциальной задержкой и джиттером (до 5 попыток), таймаут после начала отправки → `DeliveryUnknown`, остальное → `FailedPermanent`.
4. **Восстановление.** `RecoveryJob` (каждые 30 секунд) вызывает `RecoverLeasesAsync`: просроченный lease в `Claimed` возвращает публикацию в `Scheduled`, просроченный lease в `Sending` переводит в `DeliveryUnknown`.

| Шаг | Файл |
|---|---|
| Подбор кандидатов | `src/VENUS.Infrastructure/Services/PublicationService.cs` (`RunDiscoveryAsync`) |
| Claim и отправка | `src/VENUS.Infrastructure/Services/PublicationService.cs` (`PublishDueAsync`, `SendClaimedAsync`, `FinalizeAttempt`) |
| Транспорт Matoi | `src/VENUS.Infrastructure/Matoi/MatoiClient.cs` |
| Транспорт Telegram | `src/VENUS.Infrastructure/Telegram/TelegramClient.cs` |
| Валидация и расписания | `src/VENUS.Infrastructure/Services/ConfigService.cs` |

## Планировщик Quartz

Регистрация — `src/VENUS.Infrastructure/DependencyInjection.cs`, `AddQuartz`:

- Персистентное хранилище PostgreSQL (`UsePostgres`, префикс таблиц `qrtz_`), сериализатор `UseNewtonsoftJsonSerializer`, `UseProperties = true`.
- Кластеризация включается только при `QUARTZ:ISCLUSTERED=true` (`CheckinInterval` 10 с).
- Две глобальные durable-джобы: `DiscoveryJob` (`discovery-global`, каждые 30 минут) и `RecoveryJob` (`recovery-global`, каждые 30 секунд). `services.AddQuartzHostedService`.

Третья джоба — `PublishingJob` — не регистрируется на старте. Её создаёт `ConfigService.SyncSchedulerForConfig` для каждой включённой конфигурации: `JobKey publish-{configId}` в группе `autoposter`, `TriggerKey publish-trigger-{configId}` с cron-расписанием из `AutopostConfig.CronExpression` в таймзоне `TimeZoneId` и `WithMisfireHandlingInstructionDoNothing`. Enable/update вызывает синхронизацию, disable ставит триггер на паузу, archive удаляет джобу. `Program.cs` при старте вызывает `IConfigService.SyncSchedulersAsync()`, чтобы восстановить триггеры после рестарта (ошибки логируются как warning и не валят старт).

Схема `qrtz_` создаётся из встроенного ресурса `src/VENUS.Infrastructure/Quartz/tables_postgres.sql`, если таблицы отсутствуют (`EnsureQuartzTablesAsync` при старте). Те же таблицы входят в начальную EF-миграцию `src/VENUS.Infrastructure/Data/Migrations/20261120182155_InitialCreate.cs`.

## Данные

PostgreSQL 17, EF Core с Npgsql, NodaTime и `UseSnakeCaseNamingConvention()`. `src/VENUS.Infrastructure/Data/AppDbContext.cs` наследует `IdentityDbContext<ApplicationUser>` и содержит `AutopostConfigs`, `AutopostConfigProviders`, `PostCandidates`, `Publications`, `PublicationAttempts`, `ProviderHealths`, `SendWindows`, `AuditEvents`; конфигурации сущностей — `Data/Configurations/*.cs` (`ApplyConfigurationsFromAssembly`).

Миграции: `src/VENUS.Infrastructure/Data/Migrations/` (`20261120182155_InitialCreate`). Применяются при старте в `Program.cs`, если `app.Environment.IsDevelopment()` **или** `APP:AutoMigrate` = true; при исключении в `MigrateAsync` выполняется fallback на `EnsureCreatedAsync`. В `appsettings.json` `APP:AutoMigrate` уже `true`, поэтому дефолтная конфигурация мигрирует на старте в любом окружении. Compose дополнительно запускает one-shot сервис `migrate` с `APP__AutoMigrate: "true"`.

Bootstrap администратора: если таблица пользователей пуста, создаётся пользователь из `ADMIN_BOOTSTRAP_USERNAME`/`ADMIN_BOOTSTRAP_PASSWORD`; в non-production при отсутствии переменных берутся `admin`/`Admin123!`, в production отсутствие переменных бросает исключение.

## Инфраструктурные заготовки

- **Redis.** Есть в `deploy/docker-compose.yml` (`redis:7-alpine`), api получает `REDIS__CONNECTION`, в `VENUS.Infrastructure.csproj` подключён пакет `StackExchange.Redis`, в `appsettings.json` есть секция `REDIS`. При этом C#-код Redis не использует: единственное упоминание — литерал `["redis"] = "unknown"` в `PublicationService.GetDashboardStatsAsync`. Фактически Redis нужен Matoi (`MATOI_REDIS_URL`), а для VENUS это инфраструктурная заготовка, кодом пока не используется.
- **`APP:DEFAULTTIMEZONE` и `MEDIA:TEMPDIR`** объявлены в `appsettings.json`, но кодом не читаются: таймзона всегда берётся из конфигурации автопостинга, файлы скачиваются в поток без временного каталога.
- **`GET api/v1/providers`** возвращает захардкоженный список ключей в `SystemController`, без проверки возможностей и валидации.

## Фронтенд

`web/` — React 19 + TypeScript + Vite (плагины `@vitejs/plugin-react`, `@tailwindcss/vite`), роутер `react-router-dom` 7, `@tanstack/react-query`, формы на `react-hook-form` + `zod`. Dev-сервер на порту 5173 проксирует `/api` и `/health` на `http://localhost:8080` (`web/vite.config.ts`). Маршруты объявлены в `web/src/App.tsx`: `/login`, далее под `Protected` + `Layout` — `/`, `/configs`, `/configs/new`, `/configs/:id`, `/queue`, `/history`, `/errors`, `/system`. В production SPA раздаётся тем же процессом (`MapFallbackToFile("index.html")`), сборка копируется в `wwwroot` на этапе Docker-сборки.

Единственный HTTP-слой — `web/src/api/client.ts`: экземпляр axios с `withCredentials`, интерсептор запроса подтягивает `XSRF-TOKEN` из cookie и добавляет `X-XSRF-TOKEN` для небезопасных методов, интерсептор ответа на `401` сбрасывает состояние XSRF и уводит на `/login?returnUrl=...`, на `403` — сбрасывает токен, чтобы следующий запрос перезапросил его. Типы ответов — `web/src/api/types.ts`.

## Компоненты

```mermaid
flowchart LR
    Browser["React SPA (web/)"]
    Api["VENUS.Api: controllers + cookie auth + health"]
    Sched["Quartz scheduler (qrtz_ tables)"]
    Jobs["DiscoveryJob / PublishingJob / RecoveryJob"]
    App["VENUS.Application: ports and DTOs"]
    Infra["VENUS.Infrastructure: ConfigService, PublicationService"]
    Db[("PostgreSQL 17")]
    Matoi["Matoi service"]
    Booru["Booru providers"]
    Telegram["Telegram Bot API"]

    Browser -->|"/api/v1/*"| Api
    Api --> App
    Sched --> Jobs
    Jobs --> Infra
    Infra --> App
    Infra --> Db
    Infra -->|"search, media"| Matoi
    Matoi --> Booru
    Infra -->|"sendPhoto"| Telegram
    Api --> Db
```

## Тесты

В `tests/VENUS.UnitTests` и `tests/VENUS.IntegrationTests` сейчас нет ни одного тестового файла, поэтому `dotnet test` завершается успешно, ничего не проверив. Что и как покрывать — в [.qa/test-plan.md](../.qa/test-plan.md).

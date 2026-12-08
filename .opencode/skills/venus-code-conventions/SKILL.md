---
name: venus-code-conventions
description: How code is actually written inside VENUS — C# style, async and CancellationToken, Result-based errors, configuration and validation, EF Core, Quartz jobs, xunit tests and the React/Vite frontend. Use when implementing or changing code in an existing project (boundaries are in venus-project-structure).
---

# VENUS code conventions

Правила реализации внутри проектов; границы и «куда положить тип» — в skill `venus-project-structure`.

## C#

- File-scoped namespaces в рукописном коде (`namespace VENUS.Domain.Enums;`); EF-генерируемые `*.Designer.cs` не трогаем.
- `.cs` — **CRLF**, остальное — LF: `.editorconfig` требует `end_of_line = crlf` для `*.cs,csproj,slnx,props,targets`, `.gitattributes` фиксирует `*.cs text eol=crlf`.
- Отступ 4 пробела, скобки на новой строке (`csharp_new_line_before_open_brace = all`), `System`-директивы первыми.
- Nullable включён глобально (`Directory.Build.props`). `?` — на реально nullable поля, `!` — только после проверки, как `result.Value!.Id` в `ConfigsController.Create`.
- `TreatWarningsAsErrors=true`: предупреждение = упавшая сборка. Чинить код, а не глушить; `NoWarn` — узко и с причиной. `NU1902;NU1903` — задокументированное исключение, не расширять.
- `IDE0005` (лишние using) — warning, `CS1591` (XML-доки) выключен.
- Форматирование — `./scripts/lint.sh --fix` / `.\scripts\lint.ps1 -Fix` (`dotnet format VENUS.slnx`). В `verify` шаг не блокирует без `--strict`: есть унаследованный долг (порядок using, whitespace). Не говори «формат ок», если проверка красная.

## Асинхронность

- `async`/`await` без `.Result` и `.Wait()` — в `src/` их нет.
- `CancellationToken` — последний параметр с `ct = default` в контрактах Application (`IConfigService`, `IPublicationService`, `IMatoiClient`, `ITelegramClient`) и прокидывается в EF/HTTP: `ToListAsync(ct)`, `SaveChangesAsync(ct)`, `GetAsync(url, ct)`.
- `ConfigureAwait(false)` не используется и в ASP.NET Core не нужен.
- Отмену не глотать: `catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)` отличает таймаут от отмены (`MatoiClient`, `TelegramClient`).

## Ошибки и Result

- Ожидаемый бизнес-отказ — не исключение: `Result`/`Result<T>`/`Error` из `VENUS.Common`, коды `not_found`, `conflict`, `invalid_state`, `validation_error`.
- Контроллер переводит код в HTTP: `Problem(result.Error?.Message, statusCode: code == "conflict" ? 409 : 400, title: code)`. Новый код — новый маппинг там же, а не `throw` в сервисе.
- Системная ошибка — исключение: на старте `Program.cs` логирует и пробрасывает; job'ы логируют и не роняют планировщик.
- Логи структурированные, через `ILogger<T>`: `_logger.LogWarning("Matoi search failed. provider={Provider} ...", ...)`. Serilog пишет JSON в консоль (`Program.cs`) + `UseSerilogRequestLogging()`.
- `catch { }` допустим только для best-effort: пауза/удаление Quartz-триггера (`ConfigService.PauseSchedulerForConfig`, `DeleteSchedulerForConfig`), разбор необязательных форм Matoi (`MatoiClient.CompleteTagsAsync`). Пустой catch без причины — дефект.

## Конфигурация

- Options pattern: `services.Configure<MatoiOptions>(configuration.GetSection("MATOI"))`, то же для `TelegramOptions`; в реализацию приходит `IOptions<T>`. Классы — `Infrastructure/Matoi/MatoiOptions.cs`, `Infrastructure/Telegram/TelegramOptions.cs`.
- Ключи — плоские имена окружения: `DATABASE__CONNECTIONSTRING`, `TELEGRAM__BOTTOKEN`, `MATOI__BASEURL`, `QUARTZ__ISCLUSTERED`, `APP__INSTANCE_ID`; в `IConfiguration` — `DATABASE:CONNECTIONSTRING`.
- **Валидации настроек на старте нет**: `ValidateOnStart`/`IValidateOptions<T>` в `src/` не встречаются. Проверки ручные: `BootstrapAdminAsync` бросает в Production без `ADMIN_BOOTSTRAP_*`; `TelegramClient` при пустом токене возвращает `InvalidToken`, а не падает. Добавляя обязательную настройку, проверяй её там, где используешь, — и не утверждай, что «валидация есть».
- Часть значений читается напрямую (`_config.GetValue<int?>("TELEGRAM:MINSENDINTERVALSECONDS")` в `PublicationService`); для нового кода предпочтительнее `IOptions<T>`.

## Валидация входа

- DTO — `sealed record` в `src/VENUS.Application/DTOs/ConfigDtos.cs`; API-специфичные (`LoginRequest`, `UserInfo`) — в `src/VENUS.Api/Auth/AuthDtos.cs`.
- Фактическая валидация ручная: `ConfigService.ValidateRequest` проверяет имя, chat id, длину тегов, cron (`CronHelper.IsValid`), таймзону (`TZConvert.GetTimeZoneInfo`), провайдера и рейтинг → `Result.Fail("validation_error", ...)`.
- FluentValidation подключён только пакетами, но **ни одного валидатора и `AddFluentValidationAutoValidation()` нет**. `AbstractValidator` сам не сработает: регистрируй осознанно или валидируй вручную.
- Контроллер тонкий: модель → сервис → `Result` → HTTP. Исключение — `MediaController` (см. `venus-project-structure`).

## EF Core

- Конфигурации — классы в `Data/Configurations/` с `IEntityTypeConfiguration<T>`, подключаются `ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly)` в `AppDbContext.OnModelCreating`.
- Таблицы/колонки snake_case (`UseSnakeCaseNamingConvention()` в `Infrastructure/DependencyInjection.cs` и `DesignTimeDbContextFactory`).
- Npgsql + NodaTime: `npgsql.UseNodaTime()`, домен хранит `Instant`, колонки `HasColumnType("timestamptz")`; без NodaTime-провайдера маппинг не регистрируется.
- Postgres-специфика осознанно: `AllowedRatings` → `text[]`, enum'ы → `HasConversion<string>()`, частичный уникальный индекс по активному `telegram_chat_id` (`AutopostConfigConfiguration`).
- Чтение списков — `AsNoTracking()`, пагинация ограничена: `Math.Clamp(take, 1, 200)`.
- Атомарный захват публикации — raw SQL `FOR UPDATE SKIP LOCKED` + `NpgsqlParameter` (`PublicationService.PublishDueAsync`); параметры не склеивать в строку.
- Применённые миграции не редактируются; новая — `./scripts/migrate.sh --action add --name X`, путь `Data/Migrations`.

## Quartz

- Job'ы — `src/VENUS.Infrastructure/Jobs/PublishingJob.cs`: `PublishingJob`, `DiscoveryJob`, `RecoveryJob`, все `[DisallowConcurrentExecution]`.
- `Execute` ловит и логирует, наружу не бросает; цикл по конфигам оборачивает каждый конфиг отдельно.
- `JobDataMap` строковый (`UseProperties = true`): `configId` передаётся `Guid.ToString()`, читается `context.MergedJobDataMap.GetString("configId")`; объекты не кладутся.
- Глобальные job'ы регистрируются в `Infrastructure/DependencyInjection.cs` (`discovery-global` — 30 минут, `recovery-global` — 30 секунд); пер-конфиговые триггеры создаёт/пересоздаёт `ConfigService.SyncSchedulerForConfig` (`publish-{configId}`, группа `autoposter`).
- Джоба не держит состояние между запусками: истина в БД, захват — статус/lease.

## Тесты

- xunit **v2** 2.9.3 + VSTest (`Microsoft.NET.Test.Sdk` 17.14.1, `xunit.runner.visualstudio`) + `coverlet.collector`; версии — в `Directory.Packages.props`.
- Тестов сейчас ноль, стиль имён не зафиксирован. Договорённость: `Метод_Состояние_Ожидание` (`PublishDueAsync_LeaseExpired_Reschedules`).
- EF InMemory и SQLite не подключены: интеграционные тесты — на реальном PostgreSQL (CI: `postgres:17-alpine`, `autoposter_test`).
- `CancellationToken` в тестируемых async-API передаётся явно.
- Фикстуры, заглушки `IMatoiClient`/`ITelegramClient`, запрет сети и TestKit — в skill `backend-test-helpers`.

## Frontend (`web/`)

- React 19 + TypeScript, только функциональные компоненты; маршруты — `react-router-dom` в `web/src/App.tsx`, экраны — `web/src/features/<area>/`.
- Данные — `@tanstack/react-query` (`QueryClientProvider` в `web/src/main.tsx`, `useQuery`/`useMutation` в экранах).
- HTTP — только через `web/src/api/client.ts`: axios с `withCredentials: true`, XSRF через `GET /api/v1/auth/xsrf`, заголовок `X-XSRF-TOKEN` из cookie, редирект на `/login` при 401. Прямой `axios`/`fetch` в компонентах не используется.
- Стили — Tailwind v4 через `@tailwindcss/vite` (`vite.config.ts`) и `web/src/index.css`; CSS-модулей нет.
- Формы: `react-hook-form`/`zod`/`@hookform/resolvers` есть в `web/package.json`, но `ConfigFormPage` собран на `useState` + `useMutation`; берёшь RHF+zod — подключай resolver сам.
- Линтер — oxlint (`.oxlintrc.json`, `npm run lint`); сборка — `npm run build` (`tsc -b && vite build`) с `noUnusedLocals`/`noUnusedParameters`. Тестового скрипта нет: `npm test` — ожидаемая ошибка.
- Проверки фронтенда — skill `frontend-type-check`.

## Антипаттерны, запрещённые в VENUS

- `new HttpClient()` в обход `AddHttpClient` (типизированные клиенты зарегистрированы в `Infrastructure/DependencyInjection.cs`).
- Секреты в репозитории, `.env`, логах, URL: `TELEGRAM__BOTTOKEN` и `MATOI__APIKEY` приходят из окружения; тело ответа логируется обрезанным (`Truncate(body, 300)`), токен не логируется.
- `|| true`, `NoWarn`, `[Skip]`, `--no-restore` вместо починки: это обход гейта, а не исправление.
- Бизнес-логика в контроллере, EF-запросы в контроллере (кроме `MediaController`), ручное редактирование применённой миграции.
- Молчаливое проглатывание исключения там, где отказ важен (публикация, миграции, bootstrap).

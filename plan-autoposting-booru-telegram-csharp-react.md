# План разработки сервиса автопостинга Booru → Telegram (C# + React)

> **Тип документа:** технический план реализации / расширенное ТЗ
> **Стек:** .NET 10 (LTS), ASP.NET Core Web API, EF Core 10 + Npgsql + NodaTime, PostgreSQL 17, Quartz.NET (ADO JobStore, clustering), Redis (StackExchange.Redis), ASP.NET Core Identity, React 19 + TypeScript + Vite, TanStack Query, shadcn/ui + Tailwind, Swashbuckle OpenAPI, xUnit + WireMock.Net + Testcontainers for .NET, Docker Compose.
> **Цель:** надёжный сервис, который получает изображения из нескольких Booru-источников через Matoi, фильтрует их по тегам и рейтингу, ставит в очередь и публикует в Telegram-каналы по CRON-расписанию.
> **Происхождение:** переработка Java-плана `plan-autoposting-booru-telegram.md` на стек C# + React. Предметная логика (очередь, дедупликация, статусы, обработка ошибок) сохранена; архитектура фронтенда, авторизация и инфраструктура переработаны под SPA.

---

## 1. Описание проекта

Веб-сервис автоматического поиска и публикации изображений из Booru-площадок в Telegram-каналы. Пользователь создаёт конфигурацию автопостинга: канал, источники Booru, теги, допустимые рейтинги, CRON-расписание. Сервис получает изображения через [Matoi](https://github.com/sinkaroid/matoi), фильтрует, ставит в очередь и публикует по слотам расписания.

### 1.1. Основной пользовательский сценарий

1. Пользователь входит в веб-интерфейс (React SPA).
2. Создаёт конфигурацию: Telegram-канал, Booru-провайдеры с приоритетом, теги, рейтинги, CRON, часовой пояс.
3. Проверяет канал и права бота прямо из формы.
4. Сохраняет и активирует конфигурацию.
5. Сервис опрашивает Matoi (discovery job), кандидаты проходят фильтры и дедупликацию.
6. Подходящие попадают в очередь публикаций в PostgreSQL с рассчитанным `scheduled_at`.
7. В очередной CRON-слот приложение атомарно резервирует одну публикацию, скачивает файл через Matoi и отправляет в Telegram.
8. Результат, `message_id`, время и ошибки сохраняются в PostgreSQL.
9. Пользователь управляет конфигурациями, очередью и ошибками через Web UI или REST API.

### 1.2. Базовые архитектурные принципы (без изменений относительно исходного плана)

- **PostgreSQL — источник истины:** конфигурации, кандидаты, публикации, попытки, лимиты отправки — только в БД.
- **Matoi — отдельный HTTP-сервис:** приложение не зависит от внутренних форматов Booru.
- **Quartz.NET — механизм запуска, а не бизнес-очередь:** очередь живёт в PostgreSQL.
- **Атомарное резервирование обязательно:** `FOR UPDATE SKIP LOCKED` в короткой транзакции.
- **Повтор отправки осознанный:** timeout не означает, что Telegram не получил сообщение; для этого существует `DELIVERY_UNKNOWN`.
- **Критичные ограничения перепроверяются на бэкенде** (рейтинг — особенно).
- **Секреты только в environment/secret manager**, никогда в Git и логах.

### 1.3. Отличия от исходного Java-плана

| Было (Java) | Стало (C# + React) | Следствие |
|---|---|---|
| Spring Boot модульный монолит | ASP.NET Core модульный монолит (solution с 4–5 проектами) | Без изменений в сути |
| Spring Data JPA / Hibernate | EF Core 10 + Npgsql + NodaTime | Миграции EF; `Instant` для timestamptz |
| Flyway/Liquibase | EF Core Migrations + SQL-скрипты Quartz | Один путь миграций через migration bundle |
| Quartz (Java) JDBC JobStore | Quartz.NET ADO JobStore (PostgreSQL) | Та же модель: clustering, misfire, 7-полный CRON |
| Thymeleaf + HTMX (server HTML) | **React 19 SPA** (Vite, TS, TanStack Query) | Появилась авторизация SPA (cookie + antiforgery), кодогенерация клиента по OpenAPI, **медиа-proxy для превью** (браузер не видит внутренний Matoi) |
| Spring Security | ASP.NET Core Identity + cookie auth + antiforgery | Логин-страница в React, lockout, rate limit на логин |
| Springdoc OpenAPI | Swashbuckle + orval (генерация TS-клиента) | Контракт API = источник клиента фронтенда |
| WebClient/RestClient | `IHttpClientFactory` typed clients + `Microsoft.Extensions.Http.Resilience` (Polly v8) | Resilience-политики конфигурируются per-client |
| Spring Boot Actuator + Micrometer | Health Checks + Serilog + OpenTelemetry (`System.Diagnostics.Metrics`) | OTLP/Prometheus на выбор |
| JUnit + Mockito + WireMock | xUnit + NSubstitute + WireMock.Net + FluentAssertions | — |
| Testcontainers (Java) | Testcontainers for .NET | Те же сценарии, включая multi-instance |

### 1.4. Что добавлено относительно исходного плана (недостающие части)

1. **Медиа-proxy превью** — браузер не имеет доступа к `http://matoi:3000`; все превью/миниатюры отдаются через авторизованный endpoint бэкенда.
2. **Авторизация SPA** — cookie + antiforgery (`X-XSRF-TOKEN`), lockout, rate limit на `/auth/login`, flow 401/403 на клиенте.
3. **Bootstrap администратора** — первый пользователь создаётся из env-переменных при пустой таблице пользователей.
4. **Кодогенерация API-клиента** — Swashbuckle → `openapi.json` → orval → типизированный клиент с TanStack Query хуками; CI проверяет drift.
5. **Graceful shutdown** — поведение при SIGTERM: остановка claim, завершение in-flight отправок, пометка незавершённых.
6. **CI/CD** — GitHub Actions: формат, lint, тесты с Testcontainers, npm audit / dotnet vulnerability audit, сборка образа, миграции через migration bundle при деплое.
7. **Таблица лимитов отправки** `send_window` (per-chat и per-bot-token `next_allowed_at`) — переживает рестарт и синхронизирует экземпляры.
8. **Безопасность входящего трафика** — rate limiting middleware на логине, HSTS/ForwardedHeaders, CSP.
9. **Архивация вместо удаления** конфигурации (MVP), чтобы не ломать историю и очередь.
10. **Дефолт рейтинга** — новая конфигурация разрешает только `GENERAL`; остальные рейтинги включаются явно.

---

## 2. Стек и назначение компонентов

### 2.1. Backend

| Компонент | Назначение |
|---|---|
| .NET 10 (LTS), C# 14 | Основное backend-приложение |
| ASP.NET Core Web API | REST API, DI, middleware, статическая раздача SPA |
| EF Core 10 + Npgsql.EntityFrameworkCore.PostgreSQL | Доступ к PostgreSQL; миграции |
| Npgsql.NodaTime + NodaTime | `Instant`/`DateTimeZone` вместо локальных дат; IANA-таймзоны на любой ОС |
| EFCore.NamingConventions | snake_case имена таблиц/колонок (чистая схема PostgreSQL) |
| Quartz.NET + ADO JobStore (PostgreSQL) | CRON-триггеры, фоновые задачи, кластерный режим |
| ASP.NET Core Identity (EF stores) | Пользователи, роли, хеширование (PBKDF2), lockout |
| IHttpClientFactory + Microsoft.Extensions.Http.Resilience | Типизированные HTTP-клиенты, retry/circuit breaker/timeout (Polly v8) |
| StackExchange.Redis | Кэш тегов/превью, распределённые advisory-локи discovery |
| Serilog (JSON console) | Структурированные логи |
| OpenTelemetry (`System.Diagnostics.Metrics` + tracing) | Метрики и трейсинг; экспорт OTLP, опционально Prometheus |
| FluentValidation | Валидация DTO и конфигураций |
| Swashbuckle (Swagger UI) | OpenAPI-схема + Swagger UI в dev-профиле |
| xUnit, NSubstitute, FluentAssertions | Unit-тесты |
| WireMock.Net | Mock Matoi/Telegram в тестах |
| Testcontainers for .NET | Реальные PostgreSQL/Redis в интеграционных тестах |
| TimeZoneConverter | IANA ↔ TimeZoneInfo для Quartz (одинаковая работа на Windows/Linux) |

### 2.2. Frontend

| Компонент | Назначение |
|---|---|
| React 19 + TypeScript + Vite | SPA |
| TanStack Query v5 | Серверное состояние, polling (очередь, дашборд), мутации |
| React Router 7 (library mode) | Маршрутизация, protected routes |
| react-hook-form + zod | Формы и их клиентская валидация (схемы согласованы с бэкендом) |
| TanStack Table | Таблицы (очередь, история) с сортировкой/фильтрами/пагинацией |
| shadcn/ui + Tailwind CSS 4 | UI-кит и стили |
| react-js-cron (режим Quartz) или собственный builder | Визуальный конструктор CRON |
| dayjs (+utc/timezone) | Отображение времени в локали/таймзоне конфигурации |
| orval | Генерация типизированного клиента + TanStack Query хуков из OpenAPI |
| Vitest + React Testing Library | Unit-тесты фронтенда |
| Playwright | E2E-тесты (опционально, P2) |

Версии библиотек фиксируются в `package.json`/`.csproj` на этапе 0; обновление осознанное, без автоматического `latest`.

---

## 3. Архитектура решения

### 3.1. Backend: структура solution (модульный монолит)

```text
repo/
├── src/
│   ├── BooruAutoposter.Api/            # ASP.NET Core host: контроллеры, middleware,
│   │                                   # DI-композиция, wwwroot (build SPA), Program.cs
│   ├── BooruAutoposter.Application/     # сервисы и интерфейсы: конфигурации, публикация,
│   │                                   # discovery, слоты CRON, fallback, rate limit
│   ├── BooruAutoposter.Domain/         # сущности, enum'ы, переходы статусов, инварианты
│   ├── BooruAutoposter.Infrastructure/ # EF Core DbContext и миграции, MatoiClient,
│   │                                   # TelegramClient, media downloader, Quartz setup,
│   │                                   # Redis, Identity stores
│   └── BooruAutoposter.Common/         # Result-типы, коды ошибок, IClock, утилиты
├── web/                                # React SPA (см. 3.2)
├── tests/
│   ├── BooruAutoposter.UnitTests/
│   ├── BooruAutoposter.IntegrationTests/   # Testcontainers PG/Redis + WebApplicationFactory
│   └── BooruAutoposter.E2E/               # опционально, Playwright
├── deploy/                             # compose-файлы, backup-скрипты, runbooks
├── docs/                               # ADR, инструкции
└── .github/workflows/                  # CI
```

Правила те же, что в исходном плане: контроллеры не ходят в репозитории напрямую; HTTP-клиенты отделены от предметных сервисов; сущности не покидают `Domain`; наружу отдаются только DTO.

### 3.2. Frontend: структура

```text
web/
├── src/
│   ├── api/            # сгенерированный orval клиент + fetch-wrapper
│   │                   # (X-XSRF-TOKEN, обработка 401/403, retry antiforgery)
│   ├── app/            # router, QueryClientProvider, layout, guards
│   ├── features/
│   │   ├── auth/       # страница логина, useSession
│   │   ├── dashboard/  # сводка и здоровье компонентов
│   │   ├── configs/    # список, форма (cron builder, провайдеры, теги, рейтинги,
│   │   │               # проверка канала, тестовый поиск), детали (очередь+история)
│   │   ├── queue/      # очередь с превью и действиями
│   │   ├── history/    # история публикаций
│   │   ├── errors/     # активные ошибки + DELIVERY_UNKNOWN
│   │   └── system/     # несекретная диагностика
│   ├── shared/         # UI-примитивы, бейджи статусов, форматирование времени
│   └── lib/            # dayjs tz setup, utils
```

### 3.3. Топология развёртывания

- **MVP:** один контейнер `api`, который раздаёт и REST API, и статический build SPA из `wwwroot`. Нет CORS, нет отдельного nginx, antiforgery работает same-origin.
- Мульти-stage Dockerfile: `node:22-alpine` (build SPA) → `mcr.microsoft.com/dotnet/sdk:10.0` (publish) → `dotnet/aspnet:10.0` (runtime).
- Dev: SPA запускается через `vite dev` (порт 5173) с proxy `/api` → `localhost:8080`; работает hot-reload без CORS.
- Разделение на отдельный контейнер фронтенда + reverse proxy (Caddy/nginx) — опция для продакшена с несколькими репликами API (потребует CORS/cookie-домен). Фиксируется отдельным ADR, если понадобится.

---

## 4. Интеграция с Matoi

### 4.1. Общая схема

Matoi — отдельный HTTP-gateway над Booru-API. В Docker-сети доступен как `http://matoi:3000`. Нормализованный пост (поля проверить на живом экземпляре по каждому провайдеру): `id`, `file_url`, `preview_url`, `sample_url`, `matoi_file_url`, `matoi_preview_url`, `matoi_sample_url`, `rating`, `score`, `source`, `image`, `tags`, `link`.

REST endpoints:

```http
GET /api/{provider}/posts?tags={tags}&limit={limit}&page={page}&shuffle={shuffle}
GET /api/{provider}/query_completion?tags={partial_tag}
GET /api/{provider}/media?url={encoded_url}
```

Тег-строка — через пробелы; `shuffle` — если поддерживается версией. HTTP 404 может означать **пустую выдачу**, а не сбой.

### 4.2. DTO

Отдельные DTO с явными `[JsonPropertyName]` (поля опциональны, внешний ID — `string`):

```text
MatoiPostsResponse { success, provider, count, posts[] }
MatoiPostDto { id, fileUrl, previewUrl, sampleUrl, matoiFileUrl, matoiPreviewUrl,
               rating, score, source, image, tags[], link }
```

Десериализация через `System.Text.Json`; `null`-поля допустимы; не мапить JSON в EF-сущности напрямую.

### 4.3. Классификация результатов

`MatoiSearchResult` — явный тип-результат (никаких `null` как признака пустой выдачи):

| Состояние | Признак |
|---|---|
| `SUCCESS` | посты получены |
| `EMPTY` | 404 или пустой список |
| `UNAUTHORIZED` | 401 — ошибка конфигурации, не ретраить |
| `RATE_LIMITED` | 429 / `Retry-After` → cooldown провайдера |
| `UPSTREAM_ERROR` | 5xx от источника (Matoi передал ошибку upstream) |
| `GATEWAY_UNAVAILABLE` | Matoi сам недоступен |
| `TIMEOUT` | истек connect/attempt timeout |
| `INVALID_RESPONSE` | битый JSON / несовместимая схема |

### 4.4. MatoiClient (typed HttpClient)

```csharp
public interface IMatoiClient
{
    MatoiSearchResult SearchPosts(string provider, string tags, int limit, int page, bool shuffle, CancellationToken ct);
    List<string> CompleteTags(string provider, string partialTag, CancellationToken ct);
    MediaStreamResult OpenMedia(Uri matoiMediaUrl, long maxBytes, CancellationToken ct); // стриминг, см. §12
}
```

Требования:

- базовый URL и API key — из конфигурации (`Matoi:BaseUrl`, `Matoi:ApiKey`);
- корректное URL-кодирование тегов;
- connect timeout ~5 c, attempt timeout ~15 c, total timeout ~30 c;
- `AddStandardResilienceHandler` (Polly v8): retry на 5xx/408/429 с учётом `Retry-After`, circuit breaker, timeouts — **только для read-only поиска**; лимиты: max 3 retry;
- ограничение размера ответа (лимит страниц/постов — на уровне сервиса);
- в логах не светить API key и полные URL с параметрами — логировать только provider/page/limit и request id.

### 4.5. Провайдеры и fallback

Стратегии: MVP — `SINGLE` и `PRIORITY_FAILOVER` (Round-robin/Random — P2).

Правила fallback:

| Ситуация | Поведение |
|---|---|
| Есть посты | обработать, fallback не нужен |
| Пустая выдача | следующий провайдер (пока очередь не заполнена) |
| Matoi недоступен / 5xx | ограниченный retry → следующий провайдер |
| 429 | cooldown провайдера, следующий провайдер |
| 401 (неверный API key) | ошибка конфигурации, без бесконечных повторов |
| Неподдерживаемый тег | зафиксировать ошибку, fallback только по политике |

Ограничения на один discovery-цикл: не более всех включённых провайдеров (≤5), `max_pages_per_search = 3`, `max_candidates_per_search = 20`, runtime ≤ 60 c (значения по умолчанию — в appsettings). Бесконечный обход запрещён.

Состояние провайдера — **глобальная** таблица `provider_health` (одна строка на `provider_key`, т.к. провайдеры шарятся между конфигурациями): `enabled`, `last_success_at`, `last_failure_at`, `consecutive_failures`, `cooldown_until`, `last_error_code`, `last_error_message`. Простой circuit breaker: после 5 подряд ошибок — cooldown 10 минут.

Особенности провайдеров: `(provider_key, external_post_id)` уникален только в пределах источника; один и тот же тег на разных площадках означает разное; форматы `rating` различаются (см. §6.6); у каждого fallback'а сохранять фактический `provider_key`.

### 4.6. Кэш

Кэш Matoi — его собственный Redis. Со стороны приложения: не запрашивать одни и те же страницы слишком часто (курсор страницы хранится в `autopost_config.search_page_cursor`), кэшировать `query_completion` в Redis с TTL 5–15 мин, не повторять discovery чаще, чем требует политика. Redis — вспомогательный слой: его потеря не влияет на корректность публикаций.

---

## 5. Интеграция с Telegram

### 5.1. Границы первой версии

Только одиночные изображения через `sendPhoto`. Альбомы/видео/GIF — P2. Бот добавлен в канал и является администратором с правом публикации.

### 5.2. TelegramClient (typed HttpClient)

```csharp
public interface ITelegramClient
{
    Task<TelegramChatInfo> GetChatAsync(string chatId, CancellationToken ct);
    Task<TelegramMemberInfo> GetMyChatMemberAsync(string chatId, CancellationToken ct);
    Task<TelegramSendResult> SendPhotoAsync(string chatId, StreamContent photo, string fileName,
                                            string? caption, CancellationToken ct);
}
```

**Критично:** на клиенте Telegram **не** включать automatic resilience retry. Повтор только на уровне сервиса по классификации ошибок (§5.4). Причина: blanket-retry на read timeout создаёт риск двойной публикации — исход отправки после старта передачи неизвестен.

### 5.3. Проверка канала

При создании/активации конфигурации:

1. Токен присутствует (env).
2. `getChat(chat_id)` — канал существует и доступен боту.
3. `getMyChatMember(chat_id)` — статус `administrator`, `can_post_messages = true`.
4. Сохранить стабильный численный ID (username/title — как отображаемые поля).
5. Вернуть человекочитаемый результат проверки в UI/API.

Telegram принимает численный ID или `@username`; сохраняем численный как канонический.

### 5.4. Классификация ошибок

| Категория | Пример | Действие |
|---|---|---|
| Rate limit | HTTP 429 + `parameters.retry_after` | Обновить `send_window.next_allowed_at`, отложить |
| Временная | 5xx | Ограниченный retry с exponential backoff + jitter |
| Сетевая до отправки | connect timeout, DNS | Повтор разрешён (запрос не дошёл) |
| Неизвестный исход | read timeout после начала передачи | `DELIVERY_UNKNOWN`, без автоматического повтора |
| Неверный токен | 401 `Unauthorized` | Остановить все отправки токеном, показать ошибку |
| Нет прав | `not enough rights` | Постоянная до исправления, без auto-retry |
| Неверный chat | `chat not found` | Требует исправления конфигурации |
| Плохое медиа | `wrong type of file` / размер | Сохранить ошибку, не ретраить файл |

Не считать `SCHEDULE_TOO_MUCH` стандартным кодом Bot API; если встретится в реальных логах — зафиксировать исходный ответ и добавить отдельное правило (основной механизм flood control — 429/`retry_after`).

### 5.5. Rate limiting

Ориентиры Telegram: ~1 сообщение/сек на чат, группы ~20/мин. Для канала стартуем консервативно: **минимальный интервал между сообщениями в одном канале 3 c** (настраивается) + глобальный лимит на bot token.

Механизм — таблица `send_window` (переживает рестарты, видна всем экземплярам):

| key | next_allowed_at |
|---|---|
| `chat:{telegram_chat_id}` | … |
| `bot:default` | … |

- Проверка и резервирование `next_allowed_at` — в той же короткой транзакции, что claim публикации.
- При 429 — обновить `next_allowed_at = now + retry_after (+ небольшой запас)`.
- Redis для лимитов не использовать как источник истины; допускается только вспомогательный локальный throttle.
- Никаких `Thread.Sleep` в job'ах: если лимит не истёк — публикация остаётся в очереди до следующего слота.

### 5.6. Retry policy и `DELIVERY_UNKNOWN`

- max 3 автоматических повторов для временных ошибок; backoff 30 c → 2 мин → 10 мин + jitter; после — `RETRY_WAIT` ждёт `next_attempt_at` (тоже с лимитом попыток, затем `FAILED_PERMANENT`).
- `retry_after` от Telegram имеет приоритет над backoff.
- Ошибки токена/прав/чата/медиа не ретраиваются автоматически.
- **Неопределённый исход:** перед HTTP-вызовом создаётся `PublicationAttempt(status=SENDING)`; при timeout после начала передачи — `DELIVERY_UNKNOWN`. Автоматический повтор запрещён; оператор в UI выбирает: «отметить опубликованным» (с ручным вводом `message_id`), «отменить» или «повторить один раз» с подтверждением.

---

## 6. Модель данных

### 6.1. Требования

- PostgreSQL — авторитетное хранилище. Все моменты времени — `timestamptz` (`Instant` из NodaTime в C#), никаких локальных дат без зоны.
- Бизнес-инварианты — unique constraints/partial indexes в БД, не только проверки кода.
- Enum'ы хранятся строками (`HasConversion<string>()`) + CHECK-ограничения; читаемо в БД, безопасно для миграций.
- Большие бинарные файлы не хранятся в БД.
- Изменения схемы — только через EF Core Migrations (Quartz DDL — embedded SQL в первой миграции, таблицы `QRTZ_`).

### 6.2. Сущности

#### `AspNetUsers` (ASP.NET Core Identity)
Стандартные таблицы Identity + роль `ADMIN`. Bootstrap: при старте, если пользователей нет, создаётся админ из `ADMIN_BOOTSTRAP_USERNAME`/`ADMIN_BOOTSTRAP_PASSWORD` (в prod-профиле значения по умолчанию запрещены).

#### `autopost_config`
`id`, `name`, `enabled`, `archived_at`, `telegram_chat_id` (численный, канонический), `telegram_chat_title`, `telegram_chat_username`, `cron_expression`, `time_zone_id` (IANA), `tags_query`, `allowed_ratings` (`text[]`), `unknown_rating_policy` (`REJECT|ALLOW`, default `REJECT`), `provider_strategy` (`SINGLE|PRIORITY_FAILOVER`), `posts_per_tick` (default 1), `max_queue_size` (default 50), `search_page_cursor`, `last_search_at`, `last_publish_at`, `last_error_code`, `last_error_message`, `created_at`, `updated_at`.

**Partial unique index:** `UNIQUE (telegram_chat_id) WHERE enabled = true` — одна активная конфигурация на канал; выключенных — сколько угодно.

#### `autopost_config_provider`
`id`, `config_id`, `provider_key`, `priority`, `enabled`, `created_at`. `UNIQUE (config_id, provider_key)`.

#### `post_candidate`
`id`, `provider_key`, `external_post_id` (строка), `file_url`, `preview_url`, `sample_url`, `matoi_file_url`, `source_url`, `file_name`, `rating_raw`, `rating_normalized`, `score`, `tags` (`text[]`), `status`, `first_seen_at`, `last_seen_at`, `metadata_json` (`jsonb`).

`UNIQUE (provider_key, external_post_id)`. ID `12345` на Danbooru и Gelbooru — разные записи.

#### `publication`
`id`, `config_id`, `candidate_id`, `status`, `scheduled_at`, `claimed_at`, `claimed_by`, `lease_until`, `published_at`, `telegram_chat_id`, `telegram_message_id`, `attempt_count`, `next_attempt_at`, `last_error_code`, `last_error_message`, `created_at`, `updated_at`.

`UNIQUE (config_id, candidate_id)` — один кандидат не встаёт в очередь одной конфигурации дважды.
Индексы: `(status, scheduled_at)`, `(status, next_attempt_at)`, `(config_id, status)`, `(claimed_by, lease_until)` — для recovery.

#### `publication_attempt`
`id`, `publication_id`, `attempt_number`, `started_at`, `finished_at`, `status`, `telegram_error_code`, `http_status`, `retry_after_seconds`, `error_message`, `telegram_message_id`, `request_id`. История попыток не перезаписывается.

#### `provider_health`
`provider_key` (PK), `last_success_at`, `last_failure_at`, `consecutive_failures`, `cooldown_until`, `last_error_code`, `last_error_message`.

#### `send_window`
`key` (PK: `chat:{id}` | `bot:{token_id}`), `next_allowed_at`. См. §5.5.

#### `audit_event`
`id`, `user_id`, `action` (enum), `entity_type`, `entity_id`, `details_json`, `created_at`. Пишется на: create/update/archive/enable/disable config, retry/cancel/resolve, test-send.

### 6.3. Статусы кандидата

`DISCOVERED → VALIDATING → {REJECTED | DUPLICATE | READY} → PUBLISHED | UNAVAILABLE | FAILED`

Статус кандидата не заменяет статус публикации: один кандидат может использоваться разными конфигурациями.

### 6.4. Статусы публикации и переходы

```text
QUEUED -> SCHEDULED -> CLAIMED -> SENDING
                                 ├-> PUBLISHED
                                 ├-> RETRY_WAIT -> CLAIMED
                                 ├-> FAILED_PERMANENT
                                 └-> DELIVERY_UNKNOWN

QUEUED/SCHEDULED -> CANCELLED
```

Все переходы — централизованно в `PublicationService` (методы с guard-проверками допустимого перехода). Никаких «сырых» `Update` статусов из других мест.

### 6.5. Рейтинги

```csharp
public enum ImageRating { General, Sensitive, Questionable, Explicit, Unknown }
```

- Сохраняется исходное значение `rating_raw`; нормализуется в `rating_normalized` маппингом по провайдеру (сверить на живых ответах каждого источника; danbooru-стиль `g/s/q/e`, gelbooru-стиль и т.п.).
- Разрешённый набор — в конфигурации. **Default для новой конфигурации — только `General`.**
- `Unknown`/отсутствующий рейтинг — по политике `unknown_rating_policy`, default `REJECT`.
- Нормализация покрыта unit-тестами для каждого провайдера.

### 6.6. Теги

Строка тегов хранится как есть; провайдер-специфичный синтаксис (`1girl solo`, `rating:safe`, `-gore`) не парсится полностью на стороне приложения в MVP; критичные ограничения (рейтинг) всегда перепроверяются на бэкенде независимо от upstream-фильтрации. Валидация: непустая, ограничение длины, запрет управляющих символов. `query_completion` — для подсказок в UI.

---

## 7. Аутентификация и безопасность

### 7.1. Модель

- ASP.NET Core Identity (EF stores, PBKDF2-хеширование по умолчанию), роль `ADMIN` для MVP (роли/мультиюзер — P2).
- **Cookie-аутентификация**: `Secure`, `HttpOnly`, `SameSite=Lax`, sliding expiration 12 ч. SPA работает same-origin — нет CORS и токенов в JS.
- **Antiforgery**: cookie `XSRF-TOKEN` (readable, not HttpOnly) выдаётся endpoint'ом `GET /api/v1/auth/xsrf`; SPA читает её и шлёт заголовок `X-XSRF-TOKEN` на все mutating запросы; бэкенд валидирует `[AutoValidateAntiforgeryToken]` глобально для unsafe methods. Обработчик на клиенте: при 403-antiforgery — обновить токен и повторить один раз.
- **Lockout**: встроенный Identity lockout (5 неудач → 10 мин).
- **Rate limit на вход**: ASP.NET Core RateLimiter middleware, fixed window 5 запросов/мин на IP на `/api/v1/auth/login`.
- Программный доступ (CLI/скрипты) — API key (P1, optional; cookie-флоу для этого неудобен).

### 7.2. Auth-флоу SPA

```text
GET  /api/v1/auth/me        → 200 {user} | 401 (редирект на /login)
POST /api/v1/auth/login     → cookie сессии
GET  /api/v1/auth/xsrf      → XSRF-TOKEN cookie
POST /api/v1/auth/logout
```

Protected routes на React Router; при 401 в любой момент — редирект на `/login?returnUrl=…`.

### 7.3. Секреты

- Dev: `dotnet user-secrets`; сервер/local: `.env` (в `.gitignore`, кроме `.env.example`); опционально Vault/облачный secret manager.
- Не логировать: bot token, `Authorization`, API keys, полные URL с чувствительными query. Для диагностики — request id, config id, publication id, provider key.
- CI-проверки: `dotnet list package --vulnerable --include-transitive`, `npm audit`.

### 7.4. Прочее

- Входящие HTTP: HSTS в prod, `UseForwardedHeaders` (за reverse proxy), `X-Content-Type-Options: nosniff` (обязательно на медиа-proxy), CSP `default-src 'self'; img-src 'self' data:; frame-ancestors 'none'`.
- Media fetch защищён от SSRF (§12.4).
- Swagger UI только в dev-профиле; в prod не публиковать без решения.
- Stack traces наружу не отдаются (ProblemDetails без деталей).

---

## 8. Планирование: Quartz.NET

### 8.1. Конфигурация

- ADO JobStore на PostgreSQL (`JobStoreTX`, `PostgreSQLDelegate`, `tablePrefix=QRTZ_`), `useProperties=true` (только строки в JobDataMap).
- `isClustered=true`, `instanceId=AUTO`, у узлов общая БД и одинаковая версия Quartz.NET, синхронные часы (NTP).
- DDL `tables_postgres.sql` из дистрибутива Quartz.NET — embedded-ресурсом в первую EF-миграцию.
- DI: `services.AddQuartz(...)` + `AddQuartzHostedService`; job'ы через `IJobFactory` из DI-скопа.

### 8.2. CRON и часовой пояс

- Формат Quartz (7 полей: сек мин час DOM MON DOW [год]). Примеры: `0 */15 * ? * *`, `0 0 12 ? * MON-FRI`.
- Валидация: `CronExpression.IsValidExpression` до сохранения.
- `time_zone_id` — IANA; конвертация через `TimeZoneConverter` (`TZConvert.GetTimeZoneInfo`), чтобы одинаково работало на Windows-деве и Linux-контейнерах.
- Все абсолютные моменты — UTC (`Instant`); зона нужна только при вычислении срабатываний.
- Endpoint `POST /api/v1/cron/preview` возвращает следующие N срабатываний (`CronExpression.GetNextValidTimeAfter`); UI показывает их рядом с билдером.

### 8.3. Job'ы

- **DiscoveryJob** (per config, интервал — свой cron или фиксированный период, например каждые 30 мин; MVP: фиксированный период из appsettings): наполняет очередь (§10).
- **PublishingJob** (per config, CRON конфигурации): в слот проверяет лимиты, атомарно резервирует ≤ `posts_per_tick` публикаций и отправляет.
- `key = config-{configId}` для job и trigger; JobDataMap содержит только `configId`.
- `[DisallowConcurrentExecution]` на обоих job'ах.
- Изменение CRON/зоны → `IScheduler.RescheduleJob`; выключение конфигурации → `PauseTrigger`; архивация → `DeleteJob`.

### 8.4. Misfire

`WithMisfireHandlingInstructionDoNothing` для CronTrigger: пропущенные слоты пропускаются, работа продолжается со следующего. Проверить поведение интеграционным тестом. Догонять залежавшуюся очередь одним всплеском запрещено (см. §10.4).

### 8.5. Синхронизация расписания

- Триггеры синхронизируются с БД при: create/update/enable/disable/archive конфигурации и при старте приложения (полная ресинхронизация `config → trigger`, чтобы пережить потерю QRTZ_-данных: QRTZ_ можно пересоздать, бизнес-очередь в своих таблицах не теряется).
- Clustering гарантирует один firing на узел, но **не заменяет** атомарный claim бизнес-записи (§9).

---

## 9. Очередь и атомарный claim

### 9.1. Проблема

Схема «SELECT pending → отправить → UPDATE» на двух экземплярах даёт двойную отправку. Решение — атомарное резервирование строкой БД.

### 9.2. Claim

Короткая транзакция, HTTP-вызов **вне** её:

```sql
BEGIN;
SELECT id
FROM publication
WHERE status IN ('SCHEDULED','RETRY_WAIT')
  AND scheduled_at <= now()
  AND (next_attempt_at IS NULL OR next_attempt_at <= now())
  AND config_id = ANY (:enabled_config_ids)
ORDER BY scheduled_at, id
FOR UPDATE SKIP LOCKED
LIMIT 1;
-- в той же транзакции:
UPDATE publication
SET status='CLAIMED', claimed_at=now(), claimed_by=:instance_id,
    lease_until=now() + interval '2 minutes', updated_at=now()
WHERE id = :publication_id;
-- плюс резервирование send_window (chat + bot): next_allowed_at = now() + :min_interval
COMMIT;
```

Реализация: `Database.SqlQuery<T>()` (или Dapper для hot-path) + `ExecuteUpdate` внутри явной транзакции. Затем — HTTP к Telegram, затем отдельная короткая транзакция с результатом.

### 9.3. Lease и recovery

- `lease_until = 2 мин` (публикация одной картинки укладывается с запасом; при download больших файлов продлевается).
- **Recovery BackgroundService** (`PeriodicTimer` 30 с):
  - `CLAIMED` с истёкшим lease и отправка не начиналась → вернуть в `SCHEDULED`;
  - `SENDING` с истёкшим lease → `DELIVERY_UNKNOWN` (повтор небезопасен);
  - orphaned temp-файлы → удалить;
  - `PUBLISHED` не трогать; `RETRY_WAIT` ждёт `next_attempt_at`.

### 9.4. Graceful shutdown

- SIGTERM: `IHostApplicationLifetime.ApplicationStopping` → остановка Recovery/claim, `IScheduler.Shutdown(waitForJobsToComplete: false)`;
- in-flight отправки получают cancellation token с таймаутом 30 c: успели — фиксируем результат; не успели — `SENDING` с истёкшим lease уйдёт в `DELIVERY_UNKNOWN` при следующем старте (транзакция результата пишется даже во время shutdown, если успела).
- Kestrel завершает приём новых запросов немедленно.

### 9.5. Redis

Вспомогательно: advisory-локи против параллельного discovery одной конфигурации, кэш тегов и превью. Потеря Redis никогда не приводит к повторной публикации или потере состояния.

---

## 10. Дедупликация и построение очереди

### 10.1. Ключи

- Факт «видели пост»: `UNIQUE (provider_key, external_post_id)` в `post_candidate`.
- Факт «поставили в очередь»: `UNIQUE (config_id, candidate_id)` в `publication`.
- Конкурентная вставка: `ON CONFLICT DO NOTHING` / перехват `DbUpdateException` с unique violation — конфликт трактуется как «уже существует», без ошибок.
- Межпровайдерские дубли (perceptual hash) — P2.

### 10.2. Discovery flow

```text
Активная конфигурация → лимит очереди (max_queue_size)?
  → выбор провайдера по стратегии → запрос Matoi (limit/page/cursor)
  → fallback по §4.5 → обязательные поля (file_url, rating, tags)
  → нормализация rating + tags → фильтры (allowed_ratings, unknown policy)
  → дедуп §10.1 → создать PostCandidate (если новый) + Publication
  → рассчитать scheduled_at по свободному CRON-слоту
  → сохранить; курсор страницы обновить
```

Стоп-условия: достигнут лимит очереди / `max_pages_per_search` / `max_candidates_per_search` / пустая выдача всех провайдеров / невосстановимая ошибка / runtime cap.

### 10.3. Слоты `scheduled_at`

- Слоты задаются CRON конфигурации; свободный слот = ближайший после `max(now, max(scheduled_at) существующих QUEUED/SCHEDULED записей этой конфигурации)`.
- При `posts_per_tick = 1` — не более одной публикации на слот; при изменении CRON — пересчитать слоты **только** для `QUEUED/SCHEDULED` (не трогать `CLAIMED/SENDING`), транзакционно.
- Не назначать время в прошлом; не «догонять» накопившееся после простоя.
- Порядок отправки: FIFO по `scheduled_at`, затем `id`.

---

## 11. Медиа: загрузка, проверка, отправка

### 11.1. Стратегия (решение зафиксировано)

**MVP: скачивание через Matoi + multipart upload в Telegram.** Причины: внутренний URL Matoi недоступен Telegram'у; приложение контролирует размер/MIME; нет hotlink-проблем. Опция «передать URL» остаётся в конфигурации на будущее (для внешних источников).

### 11.2. Проверки перед отправкой

- URL из доверенного источника (allowlist: внутренний host Matoi + разрешённые схемы `http/https`);
- Content-Type — ожидаемый (image/jpeg|png|webp|gif);
- размер ≤ лимита Telegram photo (10 MB) и собственного cap (default 10 MB);
- файл не пуст; формат поддерживается `sendPhoto` (соотношение сторон: w+h ≤ 10000).

### 11.3. Стриминг

Загрузка: `HttpCompletionOption.ResponseHeadersRead`, поток пишется в temp-файл (не в память) с счётчиком байт — при превышении cap соединение закрывается. Отправка: `MultipartFormDataContent` + `StreamContent` от temp-файла. Temp-каталог конфигурируется (`Media:TempDir`), файлы удаляются после отправки + стартовая чистка orphan'ов Recovery-сервисом.

### 11.4. Защита от SSRF

Кастомный `SocketsHttpHandler` для медиа-клиента:

- `AllowAutoRedirect=false`; редиректы обрабатываются вручную, ≤3 переходов, каждый hop проходит те же проверки;
- `ConnectCallback`: DNS-резолв вручную → IP фильтр (запрет loopback/link-local/private, **кроме явного allowlist-хоста Matoi**) → подключение к проверенному IP;
- лимит размера, timeouts, streaming;
- валидация URL после всех редиректов.

### 11.5. Медиа-proxy для UI (новое относительно исходного плана)

Браузер не видит `http://matoi:3000`. Превью отдаются через бэкенд:

```http
GET /api/v1/media/preview/{candidateId}   # авторизовано; стримит preview_url через Matoi
```

- Заголовки: `Cache-Control: private, max-age=86400`, `X-Content-Type-Options: nosniff`, ETag по `candidate_id + last_seen_at`.
- Кэш в Redis (по `candidateId`) или `IMemoryCache` LRU, чтобы не дёргать Matoi на каждое обновление очереди.
- Тот же путь используется в тестовом поиске (превью кандидатов до сохранения — по временному токену ответа search-test).

---

## 12. Frontend: страницы и поведение

### 12.1. Страницы

| Маршрут | Содержимое |
|---|---|
| `/login` | форма логина, ошибка, lockout-подсказка |
| `/` (Dashboard) | активные конфигурации, очередь, успехи/ошибки за 24 ч, `DELIVERY_UNKNOWN` счётчик, время последней публикации, статус компонентов (PostgreSQL/Redis/Matoi/Telegram/Quartz). Poll 15 c |
| `/configs` | таблица: имя, канал, провайдеры, CRON (+чел.-понятная подпись), очередь, последний поиск/пост, enabled, последняя ошибка. Действия: создать/изменить/включить/выключить/архивировать/проверить |
| `/configs/new`, `/configs/:id` (detail + edit) | форма + вкладки «Очередь», «История» |
| `/queue` | глобальная очередь с фильтром по конфигурации: превью (через proxy), провайдер, внешний ID, рейтинг, `scheduled_at` (в TZ конфигурации), статус. Действия: отменить, retry (для ошибок), открыть источник. Poll 10 c |
| `/history` | пагинированная история: превью, канал, время, ссылка на сообщение `t.me/c/{chat_id}/{message_id}`, попытки, статус |
| `/errors` | активные ошибки по категориям + подсказки; блок `DELIVERY_UNKNOWN` с кнопками «опубликовано (ввести message_id)», «отменить», «повторить раз» с подтверждением |
| `/system` | несекретная диагностика: версии, uptime, здоровье, лимиты (значения без секретов) |

### 12.2. Форма конфигурации

Поля: название; канал + кнопка «Проверить» (показывает title/username и результат проверки прав); провайдеры — multiselect с порядком (кнопки ↑/↓, dnd-kit опционально); стратегия (`SINGLE`/`PRIORITY_FAILOVER`); теги — input с debounced-автокомплитом по `query_completion` выбранного провайдера + raw-режим; рейтинги — чекбоксы (`General` включён по умолчанию, остальные явно); политика unknown rating; CRON — builder (react-js-cron, Quartz-режим; при несовпадении формата — собственный builder) + сырой ввод + «следующие срабатывания» из `POST /api/v1/cron/preview`; timezone — select из `GET /api/v1/timezones`; `max_queue_size`; кнопка «Тестовый поиск» — превью кандидатов через медиа-proxy до сохранения.

Клиентская валидация — zod-схемы, согласованные с сервером; серверная валидация — источник истины, клиент только UX.

### 12.3. Поведение данных

- TanStack Query: `refetchInterval` для polling; мутации инвалидируют related-квери; глобальный error-handler (toast) на 5xx/сеть.
- Все mutating запросы идут через wrapper, добавляющий `X-XSRF-TOKEN`; на 403-antiforgery — обновление токена и один повтор; на 401 — редирект на логин.
- Время отображается в TZ конфигурации (dayjs), с ISO-текстом рядом.

### 12.4. Тесты фронтенда

Vitest + RTL: утилиты времени, cron-builder, форма (валидация, дефолты рейтинга), очередь (бейджи статусов, действия). Playwright E2E — опционально P2 (логин → создать конфиг → увидеть очередь).

---

## 13. REST API и OpenAPI

### 13.1. Endpoints (контракт v1)

```http
POST   /api/v1/auth/login | logout; GET /api/v1/auth/me; GET /api/v1/auth/xsrf

GET    /api/v1/cron/preview            # {expression, timeZone, count} → следующие срабатывания
GET    /api/v1/timezones
GET    /api/v1/providers               # каталог + health
GET    /api/v1/providers/{key}/tags?query=

GET    /api/v1/configs
POST   /api/v1/configs
GET    /api/v1/configs/{configId}
PUT    /api/v1/configs/{configId}
DELETE /api/v1/configs/{configId}      # = архивация (enabled=false, archived_at)
POST   /api/v1/configs/{configId}/enable
POST   /api/v1/configs/{configId}/disable
POST   /api/v1/configs/{configId}/validate          # dry-run без сохранения
POST   /api/v1/configs/search-test                  # без configId: тестовый поиск по параметрам
GET    /api/v1/configs/{configId}/queue
GET    /api/v1/configs/{configId}/publications

GET    /api/v1/publications/{publicationId}
POST   /api/v1/publications/{publicationId}/retry
POST   /api/v1/publications/{publicationId}/cancel
POST   /api/v1/publications/{publicationId}/resolve-unknown   # {action: mark_published|cancel|retry_once, messageId?}

GET    /api/v1/media/preview/{candidateId}
GET    /api/v1/dashboard/stats
GET    /api/v1/audit                    # P1

GET    /health/live
GET    /health/ready                   # PG + Redis + Quartz + Matoi(degraded-допустим)
```

### 13.2. DTO и ошибки

- Request/response DTO отдельные от сущностей: `CreateAutoPostConfigRequest`, `AutoPostConfigResponse`, `PublicationResponse`, `TelegramChannelCheckResponse`, `SearchTestResponse`, `DashboardStatsResponse` и т.д.
- Ошибки — **RFC 7807 ProblemDetails** (стандарт ASP.NET Core): `type` — машиночитаемый код (`https://…/errors/channel-conflict`), `title`, `detail`, `errors` — поле → сообщения. Единый обработчик исключений (`IExceptionHandler`) + ProblemDetails для валидации от FluentValidation.
- Валидация FluentValidation; кастомные валидаторы CRON и IANA-зоны.

### 13.3. OpenAPI и кодогенерация

- Swashbuckle генерирует `openapi.json`; Swagger UI — только в dev.
- Экспорт схемы в CI (`Swashbuckle.AspNetCore.Cli`); файл `openapi.json` коммитится как контракт; orval генерирует `web/src/api/generated` (клиент + TanStack Query хуки); CI падает при drift (сгенерировали — `git diff --exit-code`).
- Security scheme: cookie-схема с пометкой antiforgery-заголовка; примеры запросов/ответов на основных endpoints.

---

## 14. Логирование, мониторинг, диагностика

### 14.1. Логи

Serilog, JSON в stdout. Обязательные поля: `timestamp`, `level`, `instance_id`, `operation`, `config_id`, `publication_id`, `provider_key`, `request_id` (W3C traceparent), `duration_ms`, `result`, `error_code`. Никаких секретов/полных URL с параметрами.

Ключевые события: enable/disable конфигурации; старт/финиш discovery; fallback провайдера; дубликат; создание публикации; claim; старт/финиш отправки; retry; permanent failure; `DELIVERY_UNKNOWN`; recovery lease.

### 14.2. Метрики (`System.Diagnostics.Metrics`, экспорт OTLP; Prometheus-скрейпер опционален)

- `autoposter.candidates.{discovered|rejected|duplicate}` — counters;
- `autoposter.publications.by_status` — gauge по статусам;
- `autoposter.matoi.search.duration`, `autoposter.telegram.send.duration` — histograms;
- `autoposter.telegram.errors` — counter по категориям, отдельно 429;
- `autoposter.provider.fallback` — counter;
- `autoposter.queue.oldest_age_seconds` — gauge;
- `autoposter.leases.expired`, `autoposter.delivery_unknown.total` — counters.

Matoi имеет собственные метрики — не дублировать их, наблюдать со своей стороны.

### 14.3. Health

- `/health/live` — процесс жив.
- `/health/ready` — PostgreSQL (Npgsql health check), Redis, Quartz (`IsStarted`), Matoi (custom check, допустим статус `Degraded`: discovery невозможен, но публикация накопленного продолжается).
- Compose healthchecks: postgres `pg_isready`, redis `PING`, matoi — HTTP-проба порта, api — `/health/ready`.

---

## 15. Конфигурация и секреты

`.env.example` (env-переменные ASP.NET Core через `__`-разделители):

```dotenv
# Application
ASPNETCORE_URLS=http://+:8080
APP__INSTANCE_ID=            # пусто = авто (GUID)
APP__DEFAULTTIMEZONE=Asia/Almaty
MEDIA__TEMPDIR=/tmp/autoposter
MEDIA__MAXBYTES=10485760

# PostgreSQL
POSTGRES_DB=autoposter
POSTGRES_USER=autoposter
POSTGRES_PASSWORD=change_me
DATABASE__CONNECTIONSTRING=Host=postgres;Database=autoposter;Username=autoposter;Password=change_me

# Redis
REDIS__CONNECTION=redis:6379

# Matoi
MATOI__BASEURL=http://matoi:3000
MATOI__APIKEY=

# Telegram
TELEGRAM__BOTTOKEN=change_me
TELEGRAM__MINSENDINTERVALSECONDS=3

# Quartz
QUARTZ__ISCLUSTERED=true
QUARTZ__INSTANCENAME=AutoPosterScheduler
QUARTZ__INSTANCEID=AUTO

# Bootstrap admin (используется только при пустой таблице пользователей)
ADMIN_BOOTSTRAP_USERNAME=admin
ADMIN_BOOTSTRAP_PASSWORD=change_me_first_run
```

Credentials самих Booru-источников передаются **в контейнер Matoi** (`MATOI_REDIS_URL`, `MATOI_PORT`, `MATOI_API_KEY`, `MATOI_USER_AGENT`, `MATOI_RESOLVER_URL` и ключи конкретных провайдеров — сверять с README развёрнутой версии). `.gitignore`: `.env`, `.env.*`, `!.env.example`; попавший в Git секрет отзывается и перегенерируется.

---

## 16. Docker Compose и окружение

### 16.1. Сервисы

```text
services:
  migrate   # one-shot: dotnet ef migrations bundle (создаёт/обновляет схему, включая QRTZ_)
  api       # ASP.NET Core (API + SPA), зависит от migrate/postgres/redis (service_healthy)
  postgres  # postgres:17 (pinned), volume, healthcheck, не публикуется наружу
  redis     # redis:7-alpine (pinned), volume (кэш Matoi), healthcheck, не публикуется
  matoi     # закреплённый тег/версия; env Booru-credentials; healthcheck
```

Наружу — только порт `api`. Сеть private. Никаких контейнеров под root (при возможности `USER` в Dockerfile). Опционально dev-only: Adminer, RedisInsight.

### 16.2. Порядок старта

1. postgres healthy → 2. `migrate` выполняет bundle (advisory-lock на миграцию) → 3. api стартует, проверяет Identity/seed, ресинхронизирует Quartz-триггеры с конфигурациями → 4. readiness: PG/Redis/Matoi(degraded-ok)/Quartz.

`depends_on` не гарантия готовности: приложение само делает retry-подключения с backoff.

### 16.3. Backup

Ночной `pg_dump` (cron-контейнер или хост) в volume → офлайн-копия; регулярная **проверка восстановления** (restore в scratch-БД, smoke); документированная процедура восстановления очереди (бизнес-таблицы независимы от QRTZ_/Redis: QRTZ_ пересоздаётся ресинхронизацией, Redis можно потерять целиком).

---

## 17. CI/CD

GitHub Actions:

- **PR:** `dotnet format --verify-no-changes`; `dotnet build -c Release /warnaserror`; `dotnet test` (Testcontainers: PostgreSQL/Redis; runner ubuntu с Docker); `npm ci` + `eslint` + `tsc --noEmit` + `vitest run` + `openapi drift check` (orval regen + git diff); `dotnet list package --vulnerable`, `npm audit`; docker build (без push).
- **main:** build & push образа (GHCR, тег = git SHA + semver по тегам); деплой по потребности (compose pull && migrate && up -d) — ручной или по тегу.
- Миграции на деплое: миграция выполняется **до** старта новых экземпляров (bundle-контейнер), один runner, advisory-lock.

---

## 18. Тестирование

### 18.1. Уровни

Unit (xUnit + NSubstitute) → Integration (Testcontainers PG/Redis + WebApplicationFactory) → API-тесты → scheduler-тесты → multi-instance/concurrency → frontend (Vitest) → compose smoke. Не вызывать реальные Booru/Telegram в тестах — WireMock.Net.

### 18.2. Unit: Matoi-клиент

Построение URL и encoding; десериализация; 404=EMPTY; 401/429+Retry-After/5xx/timeout/invalid JSON; отсутствующие опциональные поля; отсутствие секретов в логах.

### 18.3. Unit: provider resolver

Приоритет; fallback при пустой выдаче и временной ошибке; стоп при ошибке credentials; cooldown после серии сбоев; отсутствие бесконечного цикла; сохранение фактического provider_key.

### 18.4. Unit: фильтры, дедуп, статусы

Нормализация рейтингов по каждому провайдеру; unknown rating по политике; теги; `(provider_key, external_post_id)` — дубли, одинаковый ID разных провайдеров не конфликтует; `(config_id, candidate_id)`; конкурентная вставка → unique violation обрабатывается; переходы статусов (запрещённые переходы отвергаются).

### 18.5. Unit: Telegram-клиент

Успех с `message_id`; 429 + retry_after; 5xx; неверный токен; нет прав; неверный chat; connect timeout (retry разрешён) vs read timeout (→ `DELIVERY_UNKNOWN`, retry запрещён); multipart формируется корректно; никакой автомат retry.

### 18.6. Unit: CRON и слоты

Валидные/невалидные выражения; следующие срабатывания; timezone; DST edge cases; misfire DoNothing; пересчёт слотов при изменении CRON (только QUEUED/SCHEDULED).

### 18.7. Integration (Testcontainers PostgreSQL)

Миграции с нуля и с предыдущей версии; partial unique активного канала; уникальности кандидатов/публикаций; выборка очереди по статусам/времени; **`FOR UPDATE SKIP LOCKED`** под конкурентным доступом; lease и его восстановление; `send_window` резервирование; Quartz-триггеры per-config; migration bundle идемпотентен.

### 18.8. Multi-instance

Два экземпляра (WebApplicationFactory ×2 или два контейнера) на одном Testcontainers-PG:

1. Одна готовая публикация → одновременный claim двух экземпляров → резервирована ровно один раз.
2. N публикаций → распределение без дублей и потерь.
3. Падение после `CLAIMED` (имитация: kill/close контекста) → recovery вернул/помечал корректно.
4. Падение после начала `SENDING` → `DELIVERY_UNKNOWN`, без авто-retry.
5. Два Quartz-узла → один firing не исполняется дважды.
6. Рестарт с очередью → очередь цела, «догоняющего» всплеска нет.

### 18.9. E2E smoke (test channel + real Matoi, вручную/CI-nightly)

Создать конфигурацию → проверить канал → тестовый поиск с превью → активировать → дождаться слота → пост в канале → `message_id` сохранён → симуляция 429 (мок/низкий лимит) → отложенная повторная отправка → выключить конфигурацию → новых постов нет.

### 18.10. Гигиена

Без `Thread.Sleep` — `FakeTimeProvider`/управляемые часы и bounded waits; проверять итоговое состояние БД, а не только вызовы моков.

---

## 19. Этапы реализации

Каждый этап заканчивается запускаемым и проверяемым результатом.

### Этап 0. Каркас решения
Repo, `.editorconfig`, solution (Api/Application/Domain/Infrastructure/Common), Vite+React scaffold, Serilog, appsettings+env-биндинги, health endpoints, EF Core + миграции (включая DDL Quartz) **+ Identity + bootstrap-админ**, Dockerfile (SPA+API) и compose (postgres/redis), CI-скелет.
**Результат:** приложение стартует, БД мигрируется, логин через React работает.

### Этап 1. Matoi: развёртывание и исследование
Compose `matoi`+redis; закрепить версию; env-credentials; список провайдеров; живые запросы `/posts`, `query_completion`, `media`; сохранить JSON-фикстуры по каждому провайдеру; сверить rating-формат.
**Результат:** Matoi доступен из контейнера api; форматы источников задокументированы.

### Этап 2. Интеграционный слой Matoi
DTO, typed `MatoiClient`, resilience-handler (только для поиска), классификация результатов, timeouts, лимиты; WireMock.Net-тесты.
**Результат:** безопасный поиск с корректной классификацией EMPTY/ошибок.

### Этап 3. Provider resolver и fallback
Каталог провайдеров; `SINGLE`/`PRIORITY_FAILOVER`; `provider_health` + cooldown; лимиты поиска; тесты каждой ветки.
**Результат:** поиск переключается на следующий Booru по политике.

### Этап 4. Модель данных и CRUD конфигураций
Все сущности §6.2, индексы, partial unique; CRUD + FluentValidation (CRON, зона, провайдеры, рейтинги); audit; API + ProblemDetails; Testcontainers-интеграционные тесты.
**Результат:** конфигурации устойчиво хранятся и валидируются.

### Этап 5. Фильтрация и кандидаты
Нормализация rating + unknown policy; фильтры тегов; обязательные поля; дедуп с `ON CONFLICT`; статусы кандидатов; unit-тесты по каждому провайдеру.
**Результат:** приложение отличает подходящее/запрещённое/дубликат/ошибочное.

### Этап 6. Telegram Bot API
`TelegramClient`; `getChat` + `getMyChatMember`; `sendPhoto` multipart-стриминг; проверка файла; классификация ошибок; 429/`retry_after`; `DELIVERY_UNKNOWN`; сохранение `message_id`; тесты.
**Результат:** канал проверяется, тестовое изображение отправляется вручную.

### Этап 7. Quartz.NET
Persistent store + DDL; DiscoveryJob и PublishingJob per-config; ресинхронизация триггеров; reschedule при изменении CRON; misfire DoNothing; timezone; cluster-конфиг; endpoint `cron/preview`.
**Результат:** поиск и публикация запускаются по CRON конфигураций.

### Этап 8. Очередь и атомарный claim
Слоты `scheduled_at`; claim SQL (SKIP LOCKED) в короткой транзакции; lease + `[DisallowConcurrentExecution]`; `send_window` резервирование; Recovery BackgroundService; graceful shutdown; multi-instance-тесты.
**Результат:** одну запись не резервируют два экземпляра; рестарт не теряет очередь.

### Этап 9. Rate limiting и retry
Per-chat + per-token лимиты; backoff+jitter; retryable/permanent-разделение; ручной retry/cancel; разрешение `DELIVERY_UNKNOWN` (API + будущий UI); durability-тесты.
**Результат:** лимиты Telegram соблюдаются, сбои не теряют очередь.

### Этап 10. Медиа-pipeline
SSRF-safe медиа-клиент (ConnectCallback IP-фильтр, редиректы, cap, стриминг в temp); MIME/размер; cleanup; **медиа-proxy превью**; тесты (в т.ч. редиректы на приватные IP отклоняются).
**Результат:** файлы гоняются безопасно, превью видны в браузере.

### Этап 11. REST API + OpenAPI + кодогенерация
Все endpoints §13.1; DTO; ProblemDetails; Swashbuckle + swagger.json + security scheme; экспорт контракта; orval → TS-клиент; CI drift-check.
**Результат:** документированный API и типизированный клиент для UI.

### Этап 12. React UI
Auth-флоу (login/xsrf/401), dashboard, configs (список, форма с cron-builder, провайдерами, тегами, рейтингами, проверкой канала, тестовым поиском), queue, history, errors (+`DELIVERY_UNKNOWN`-разрешение), system; polling; Vitest-тесты.
**Результат:** все функции доступны через браузер.

### Этап 13. Compose, диагностика, CI/CD, стабилизация
Полный compose (migrate/api/postgres/redis/matoi) с healthchecks; backup+restore-проверка; метрики OTLP; двухинстансовая проверка; E2E smoke; инструкции запуска/обновления/восстановления; security-аудиты.
**Результат:** сервис разворачивается, обновляется и диагностируется.

---

## 20. Нефункциональные требования

### 20.1. Надёжность
Сбой Matoi не теряет найденных кандидатов; сбой Telegram не удаляет публикацию из очереди; рестарт не теряет конфигурации/расписания/очередь; повторная обработка не создаёт дубли (unique-инварианты); просроченные `CLAIMED` восстанавливаются; `DELIVERY_UNKNOWN` видим оператору.

### 20.2. Производительность
Никаких внешних HTTP внутри DB-транзакций; пагинация Matoi ограничена; индексы очереди (§6.2); медиа — стримингом в temp, не в память; пул соединений Npgsql дефолтный + health-based readiness.

### 20.3. Безопасность
Секреты вне Git/логов; authn/authz на всём; antiforgery; lockout + rate limit логина; SSRF-защита медиа; валидация всех входов; без stack traces наружу; CSP/nosniff; проверка прав бота перед активацией.

### 20.4. Сопровождаемость
Контроллеры тонкие; типизированные статусы/ошибки; схема версионируется миграциями; OpenAPI-контракт = источник клиента; логи начала/финиша фоновых задач; ADR на ключевые решения; runbooks.

---

## 21. Критерии готовности MVP

1. Compose поднимает: api (API+SPA), postgres, redis, matoi, migrate.
2. Логин в React работает (cookie + antiforgery), есть bootstrap-админ.
3. Посты получаются минимум от одного Booru-провайдера.
4. Конфигурация создаётся/активируется, канал и права бота проверяются.
5. Теги и whitelist рейтингов работают; новая конфигурация по умолчанию — только `General`; unknown rating отклоняется.
6. Дубли `(provider_key, external_post_id)` не публикуются повторно одной конфигурацией.
7. Публикации получают `scheduled_at` по CRON-слотам; backlog после простоя не выплескивается всплеском.
8. Изображения отправляются в слоты; `message_id` сохраняется.
9. 429/`retry_after` и per-chat/per-token лимиты обрабатываются; `DELIVERY_UNKNOWN` виден и разрешается вручную.
10. Два экземпляра не резервируют одну запись одновременно; рестарт не теряет очередь.
11. Очередь, история, ошибки, dashboard доступны в UI (превью — через медиа-proxy).
12. REST API покрыт OpenAPI; TS-клиент генерируется; CI ловит drift.
13. Секреты только в env; Swagger UI не публичен в prod.
14. Основные сценарии (§18) покрыты автоматическими тестами.

---

## 22. Приоритеты

**P0 (MVP):** один Matoi-провайдер + PRIORITY_FAILOVER; Telegram Bot API; одна активная конфигурация на канал; теги и whitelist рейтингов; очередь + дедуп; CRON-публикация; PostgreSQL; атомарный claim; 429; медиа-proxy превью; React UI (auth, configs, queue, history, errors); Docker Compose; CI; основные тесты.

**P1 (эксплуатация):** lease/recovery edge-cases; Quartz clustering в бою; история попыток в UI; ручной retry; audit-view; метрики/алерты; API-key для программного доступа; tag-autocomplete polish; backup-автоматизация.

**P2 (развитие):** Round-robin/Random; perceptual-hash межпровайдерная дедупликация; альбомы/видео; несколько ботов (bot token per config); роли пользователей; статистика; SignalR live-updates вместо polling; Playwright E2E; i18n UI.

---

## 23. Принятые решения (бывшие открытые вопросы §22 исходного плана)

| Вопрос | Решение | Обоснование |
|---|---|---|
| Несколько провайдеров на конфигурацию? | Да: упорядоченный список + `SINGLE`/`PRIORITY_FAILOVER` | Гибкость без усложнения модели |
| Fallback при пустой выдаче или только при ошибке? | И при пустой, и при временной ошибке — пока очередь не заполнена или провайдеры не исчерпаны | Иначе очередь пустеет на «скучных» тегах |
| Unknown rating? | `REJECT` (политика в конфигурации, default отклонять) | Безопасное поведение по умолчанию |
| Несколько выключенных конфигураций на канал? | Разрешены; active — одна (partial unique index `WHERE enabled`) | Чёткий инвариант + свобода архивов |
| Один пост за CRON tick? | `posts_per_tick = 1` (колонка есть, UI скрыт) | Консервативно к лимитам; расширяемо |
| Пересчёт публикаций при изменении CRON? | Пересчитывать только `QUEUED/SCHEDULED`, транзакционно; `CLAIMED/SENDING` не трогать | Не мешать текущей отправке |
| URL или multipart? | Скачать через Matoi + multipart (стриминг) | Внутренний Matoi недоступен Telegram'у; контроль MIME/размера |
| Как оператор решает `DELIVERY_UNKNOWN`? | UI: mark published (ввод message_id) / cancel / retry once с подтверждением | Bot API не умеет list-сообщений канала |
| Один bot token или несколько? | Один глобальный в MVP (схема готова к per-config токенам: `send_window` уже keyed по токену) | Просто; путь к мультиботам не заблокирован |
| Альбомы в MVP? | Нет, одиночные фото | `sendPhoto`-путь надёжен; медиагруппы — P2 |
| Удаление конфигурации? | DELETE = архивация (enabled=false, archived_at) | Сохраняет историю и не ломает очередь |

---

## 24. Внешняя документация

- [Matoi — GitHub](https://github.com/sinkaroid/matoi), [Matoi — API docs](https://sinkaroid.github.io/matoi/)
- [Telegram Bot API](https://core.telegram.org/bots/api), [Bots FAQ (rate limits)](https://core.telegram.org/bots/faq)
- [ASP.NET Core](https://learn.microsoft.com/aspnet/core/), [EF Core + Npgsql](https://www.npgsql.org/efcore/), [NodaTime plugin](https://www.npgsql.org/doc/types/nodatime.html)
- [Quartz.NET — configuration / clustering](https://quartznet.sourceforge.io/documentation/), [ADO JobStore](https://www.quartz-scheduler.net/documentation/quartz-3.x/configuration/index.html)
- [Microsoft.Extensions.Http.Resilience (Polly v8)](https://learn.microsoft.com/dotnet/core/resilience/http-resilience)
- [Antiforgery в SPA / ASP.NET Core](https://learn.microsoft.com/aspnet/core/security/anti-request-forgery)
- [Swashbuckle](https://github.com/domaindrivendev/Swashbuckle.AspNetCore), [orval](https://orval.dev/)
- [Testcontainers for .NET](https://dotnet.testcontainers.org/), [WireMock.Net](https://github.com/WireMock-Net/WireMock.Net)
- [TanStack Query](https://tanstack.com/query/latest), [react-js-cron](https://github.com/xrutayisire/react-js-cron)

---

## 25. TODO — чек-лист самопроверки реализации

## Каркас
- [ ] Git-репозиторий, `.editorconfig`, `.gitignore`, `.env.example`.
- [ ] Solution: Api/Application/Domain/Infrastructure/Common; Vite+React+TS.
- [ ] .NET 10 и версии всех пакетов зафиксированы.
- [ ] Serilog JSON; OpenTelemetry подключён.
- [ ] Dockerfile (node→sdk→runtime) и compose собираются.
- [ ] Миграции работают с нуля и на обновлении; DDL Quartz включён.
- [ ] Bootstrap-админ работает один раз на пустой БД.
- [ ] CI зелёный (format/build/test/lint/drift).

## Matoi
- [ ] Matoi запущен, версия закреплена, Redis подключён, env-credentials настроены.
- [ ] Форматы всех используемых провайдеров зафиксированы фикстурами.
- [ ] `MatoiClient`: timeouts, encoding, классификация (EMPTY/401/429/5xx/timeout/invalid), resilience только на поиск.
- [ ] WireMock.Net-тесты клиента пройдены.

## Провайдеры и fallback
- [ ] Каталог провайдеров; приоритет; SINGLE/PRIORITY_FAILOVER; cooldown; лимиты поиска.
- [ ] Фактический `provider_key` сохраняется у кандидата.
- [ ] Тесты fallback-веток пройдены.

## Данные
- [ ] Все сущности §6.2 + индексы + partial unique на активный канал.
- [ ] `Instant`/timestamptz везде; зоны IANA + TimeZoneConverter.
- [ ] Уникальности `(provider_key, external_post_id)` и `(config_id, candidate_id)` ловят гонки.
- [ ] `send_window` резервируется в claim-транзакции.

## Фильтры и кандидаты
- [ ] Нормализация rating по каждому провайдеру + unknown policy (default REJECT).
- [ ] Дефолт новой конфигурации — только `General`.
- [ ] Дедуп через `ON CONFLICT`; статусы кандидатов; тесты.

## Telegram
- [ ] Токен из env; `getChat` + `getMyChatMember` проверка прав.
- [ ] `sendPhoto` multipart-стриминг; MIME/размер/лимиты проверяются.
- [ ] 429/`retry_after`; классификация; retryable/permanent разделены.
- [ ] Никакого auto-retry на read timeout; `DELIVERY_UNKNOWN` реализован.
- [ ] `message_id` сохраняется; сбои не удаляют запись очереди.

## Quartz.NET
- [ ] ADO JobStore, `useProperties`, clustering, instanceId=AUTO.
- [ ] Триггеры per-config; reschedule при изменении CRON; pause при disable; delete при archive.
- [ ] Misfire DoNothing протестирован; ресинхронизация при старте работает.

## Очередь и конкурентность
- [ ] Claim через `FOR UPDATE SKIP LOCKED` в короткой транзакции; HTTP вне её.
- [ ] Lease + Recovery BackgroundService; graceful shutdown.
- [ ] Два экземпляра: claim без дублей; рестарт не теряет очередь; SENDING-креш → `DELIVERY_UNKNOWN`.

## Медиа и SSRF
- [ ] ConnectCallback IP-фильтр (запрет private/loopback, allowlist Matoi).
- [ ] Редиректы ≤3 и перепроверяются; cap размера; стриминг в temp; cleanup.
- [ ] Медиа-proxy превью авторизован, nosniff, кэшируется.

## Frontend
- [ ] Auth-флоу: login/xsrf/401-редирект/lockout-подсказка.
- [ ] Dashboard/configs/queue/history/errors/system реализованы; polling настроен.
- [ ] Cron-builder + предпросмотр срабатываний; tag-autocomplete; проверка канала; тестовый поиск с превью.
- [ ] `DELIVERY_UNKNOWN`-разрешение в UI; zod-валидация согласована с сервером.
- [ ] Vitest-тесты; `tsc --noEmit` и eslint чисты.

## API и OpenAPI
- [ ] Все endpoints §13.1; DTO; ProblemDetails (RFC 7807) единообразно.
- [ ] openapi.json экспортируется и коммитится; orval-клиент регенерируется; CI ловит drift.
- [ ] Swagger UI только в dev; security scheme описан.

## Эксплуатация
- [ ] Compose: migrate/api/postgres/redis/matoi + healthchecks + volumes + restart policies.
- [ ] Backup PostgreSQL + проверенное восстановление; QRTZ_/Redis — невозмутимая потеря.
- [ ] Метрики/health доступны; алерты опционально.
- [ ] Инструкции: запуск, обновление, восстановление.
- [ ] Все пункты §21 подтверждены вручную или тестами.

---

**Конец документа.**

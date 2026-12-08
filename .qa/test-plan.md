# Test plan

Честное состояние на 2026-12-08: тестов нет. Ниже — что фактически лежит в репозитории, что предстоит покрыть и по каким правилам.

## Текущее состояние

- `tests/VENUS.UnitTests` и `tests/VENUS.IntegrationTests` содержат только `.csproj`. Ни одного `.cs` файла нет, и ни один из этих проектов не ссылается на проекты решения — `ProjectReference` на `VENUS.*` придётся добавлять вместе с первым тестом.
- `dotnet test tests/VENUS.UnitTests/VENUS.UnitTests.csproj -c Release` завершается с кодом 0 и сообщением «нет доступных тестов». `./scripts/test.sh` по той же причине зелёный. Зелёный прогон сейчас ничего не доказывает и не является подтверждением работоспособности.
- В `web/package.json` нет скрипта `test`, поэтому `scripts/test.sh` печатает «No frontend test script found; skipping». Проверка фронтенда сейчас — это `npm run build` (`tsc -b && vite build`), то есть только типы и сборка.
- Бэкендовый шаг тестов в CI (`dotnet test -c Release --no-build`) блокирующий: `|| true` у него нет. Но тестов ноль, поэтому шаг проходит вхолостую и ничего не доказывает. Неблокирующий только фронтовый `npm test -- --run || true` (скрипта `test` в `web/package.json` нет).

Ниже нет ни одного пункта «уже покрыто»: покрывать нечего, всё перечисленное — план.

## Поверхность для покрытия

| Область | Код | Тип | Что проверять |
|---|---|---|---|
| Валидация cron | `src/VENUS.Application/Services/CronHelper.cs` | unit | `IsValid`: пустая строка и мусор → `false`, валидное Quartz-выражение → `true`. `GetNextOccurrences`: возвращает ровно `count` значений в возрастающем порядке, невалидное выражение → пустой список, неизвестная таймзона → расчёт в UTC (в коде `catch` подставляет `TimeZoneInfo.Utc`) |
| Нормализация рейтинга | `src/VENUS.Infrastructure/Services/ConfigService.cs` (`NormalizeRating`, `internal static`) | unit | `g`/`general`/`safe` → `General`; `s` у gelbooru → `Sensitive`, у остальных → `General`; `q`/`questionable` → `Questionable`; `e`/`explicit` → `Explicit`; пусто и неизвестное → `Unknown`. Метод `internal`, поэтому нужен `InternalsVisibleTo` на тестовый проект либо тест через публичный путь |
| Валидация конфигурации | `ConfigService.ValidateRequest` (private, вызывается из `CreateAsync`/`UpdateAsync`) | unit или integration | Пустое имя, пустой chat id, пустые теги, теги > 2000, невалидный cron, невалидная таймзона, ноль включённых провайдеров, пустой список рейтингов, `MaxQueueSize` вне 1..1000 — каждое даёт `validation_error` с текстом. Метод приватный: либо тест идёт через `CreateAsync` на реальной БД, либо валидация выносится в отдельный тип |
| Синхронизация расписаний | `ConfigService.SyncSchedulersAsync` / `SyncSchedulerForConfig` / `PauseSchedulerForConfig` / `DeleteSchedulerForConfig` | integration | Enable создаёт `publish-{configId}` и `publish-trigger-{configId}` в группе `autoposter` с cron из конфигурации; повторный enable идемпотентен; изменение cron пересоздаёт триггер с новым расписанием; disable ставит триггер на паузу; archive удаляет джобу; `SyncSchedulersAsync` при старте восстанавливает триггеры для всех неархивных конфигураций и не падает на архивных |
| Планировщик и джобы | `src/VENUS.Infrastructure/Jobs/PublishingJob.cs`, `src/VENUS.Infrastructure/DependencyInjection.cs` | integration | `DiscoveryJob` проходит только по `Enabled` конфигурациям и изолирует ошибку одной конфигурации от остальных; `RecoveryJob` возвращает `Claimed` в `Scheduled` и переводит `Sending` в `DeliveryUnknown` при истёкшем lease; `PublishingJob` не пробрасывает исключение наружу, а логирует; `[DisallowConcurrentExecution]` не даёт двум тикам одной джобы работать одновременно |
| Claim и отправка | `PublicationService.PublishDueAsync`, `SendClaimedAsync`, `FinalizeAttempt` | integration | Два параллельных вызова не получают одну и ту же публикацию (`FOR UPDATE SKIP LOCKED`); публикация не берётся у выключенной/архивной конфигурации; `SendWindows.NextAllowedAt` в будущем откладывает отправку и не тратит попытку; успешная отправка ставит `Published`, `CandidateStatus.Published` и `Config.LastPublishAt`; 429 → `RetryWait` с `retry_after`; retryable-ошибка → до 5 попыток с ростом задержки и джиттером, затем `FailedPermanent`; таймаут после начала отправки → `DeliveryUnknown` без авторетрая |
| Подбор и приоритезация кандидатов | `PublicationService.RunDiscoveryAsync`, `ComputeNextSlotAsync`, `UpsertProviderHealth` (приоритезация фактически живёт в `Infrastructure`, а не в `Application`) | integration | Провайдеры вызываются в порядке `Priority`; после провайдера, давшего результаты, цикл прерывается (priority failover); `RateLimited` пишет cooldown в `ProviderHealth`; 5 подряд ошибок дают cooldown 10 минут; рейтинг вне `AllowedRatings` и `Unknown` при `UnknownRatingPolicy.Reject` отбрасываются; дубликат `(ProviderKey, ExternalPostId)` не создаёт вторую публикацию; при достижении `MaxQueueSize` набор прекращается; `SearchPageCursor` инкрементируется, `LastSearchAt`/`LastErrorCode` обновляются |
| Клиент Matoi | `src/VENUS.Infrastructure/Matoi/MatoiClient.cs` | unit (fake `HttpMessageHandler`) | 404 → `Empty`; 401/403 → `Unauthorized`; 429 с `Retry-After` → `RateLimited` и распарсенные секунды; 5xx → `UpstreamError`; битый JSON → `InvalidResponse`; `TaskCanceledException` при неотменённом `ct` → `Timeout`; поддержка обоих форм ответа (`posts` и `data`); `OpenMediaAsync` отклоняет тело больше `maxBytes` с кодом `too_large`; `CompleteTagsAsync` понимает `[...]`, `{tags}`, `{data}`, `{suggestions}` |
| Клиент Telegram | `src/VENUS.Infrastructure/Telegram/TelegramClient.cs` | unit (fake `HttpMessageHandler`) | Пустой токен → `InvalidToken` без сетевого вызова; 429 с `retry_after` в `parameters` → `RateLimit` + retryable; 401 → `InvalidToken`; 5xx → `Temporary`; тексты `not enough rights`, `chat not found`, `wrong file`/`too big` маппятся в `NoRights`, `InvalidChat`, `BadMedia`; таймаут после старта запроса → `UnknownDelivery`; `HttpRequestException` до отправки → `NetworkBeforeSend`; multipart содержит `chat_id`, `caption` и файл |
| Контроллеры и auth | `src/VENUS.Api/Controllers/*`, `src/VENUS.Api/Program.cs` | integration (`WebApplicationFactory<Program>`) | Анонимный запрос к защищённым эндпоинтам → 401 JSON, а не редирект; `/api/v1/auth/xsrf` без аутентификации → 401, с аутентификацией выставляет cookie `XSRF-TOKEN`; мутирующий запрос без заголовка `X-XSRF-TOKEN` → 400 от antiforgery; `POST /api/v1/auth/login` ограничен 5 запросами в минуту (6-й → 429); невалидный конфиг → 400 с кодом `validation_error`; `/health/live` отдаёт 200 при недоступной БД, `/health/ready` — нет |
| Read-модели и статусы | `PublicationsController`, `GetQueueAsync`/`GetHistoryAsync`/`GetDashboardStatsAsync`, `CancelAsync`/`RetryAsync`/`ResolveUnknownAsync` | integration | `queue` не содержит `Published`/`Cancelled`/`FailedPermanent`; `history` содержит только их; `take` клампится в 1..200; отмена запрещена для `Published`/`Sending`/`Claimed`; retry разрешён только из `FailedPermanent`/`DeliveryUnknown`/`RetryWait`; `resolve-unknown` меняет статус только из `DeliveryUnknown` и пишет `AuditEvent` |
| Фронтенд | `web/src/api/client.ts`, маршруты в `web/src/App.tsx` | — | Тест-инфраструктуры нет. Как минимум — `npm run build` в гейте; при добавлении тестов: XSRF-интерсептор (заголовок только для небезопасных методов, сброс на 403, редирект на `/login` при 401) и guard `Protected` |

## Как запускать

```bash
./scripts/test.sh --unit-only                     # tests/VENUS.UnitTests
./scripts/test.sh --integration-only --start-infra # поднимает postgres+redis и создаёт autoposter_test
./scripts/test.sh --filter "FullyQualifiedName~CronHelper"
./scripts/test.sh --coverage                      # --collect "XPlat Code Coverage"
```

Одиночный тест: `dotnet test tests/VENUS.UnitTests/VENUS.UnitTests.csproj --filter "FullyQualifiedName~CronHelper"`.

`--start-infra` поднимает compose-инфраструктуру и идемпотентно создаёт базу `autoposter_test`, если её ещё нет. `deploy/docker-compose.yml` намеренно не публикует порты postgres/redis (опубликован только `api`), поэтому `DATABASE__CONNECTIONSTRING` выставляется только если опубликован порт postgres, а `REDIS__CONNECTION` — только если опубликован порт redis (в строки идёт фактический host-порт из `docker compose port`; например, через локальный dev-оверрайд). Без этого скрипт печатает WARN: тесты с хоста к базе не подключатся, нужен запуск внутри сети compose или Testcontainers. Без `--start-infra` подготовка БД не выполняется, и интеграционный тест должен сам решать, откуда брать БД, и явно падать, а не тихо пропускаться.

## Правила

- Интеграционные тесты — только против настоящего PostgreSQL (Testcontainers либо compose-инстанс). EF InMemory и SQLite не подходят: код опирается на `FOR UPDATE SKIP LOCKED`, snake_case-именование, Npgsql-параметры и NodaTime, которых там нет. Тест на InMemory создаст ложную уверенность.
- Классы с сырым SQL (`PublishDueAsync`) и Quartz JobStore проверяются только интеграционно: без Postgres они не работают в принципе.
- В async API везде `CancellationToken`: тест передаёт `ct` и, где это имеет смысл, проверяет отмену (`OperationCanceledException` при уже отменённом токене, а не «проглотили и вернули успех»).
- Каждый тест на ошибку проверяет конкретный код/статус, а не только `Success == false`.
- Время в тестах — через `IClock`/подмену, без `Thread.Sleep`; ожидание фоновых эффектов — по состоянию в БД с таймаутом.
- Тест, который ничего не утверждает, не считается покрытием; зелёный прогон пустого проекта — тоже.

---
name: venus-project-structure
description: Hard rules for VENUS project boundaries — the real dependency direction between the five backend projects, where each kind of type belongs, and everything that must change when a .csproj is added, moved, renamed, split or merged. Use before touching any .csproj or layer folder.
---

# VENUS project structure

Пять проектов в `src/`, два тестовых в `tests/`. Направление ссылок задано в
`.csproj` — читай его, а не память. Меняешь состав проектов или добавляешь
папку-слой — сначала эта таблица.

## Фактические зависимости (из .csproj)

| Проект | `ProjectReference` | Пакеты, определяющие слой |
|---|---|---|
| `src/VENUS.Domain` | нет | `NodaTime` |
| `src/VENUS.Common` | нет | `NodaTime` |
| `src/VENUS.Application` | Domain, Common | `FluentValidation`, `Microsoft.Extensions.Logging.Abstractions`, `Quartz`, `TimeZoneConverter` |
| `src/VENUS.Infrastructure` | Application, Domain, Common | EF Core, `Npgsql.EntityFrameworkCore.PostgreSQL` (+`.NodaTime`), `EFCore.NamingConventions`, `Microsoft.AspNetCore.Identity.EntityFrameworkCore`, Quartz (+`Extensions.Hosting`, `Serialization.Json`), `Microsoft.Extensions.Http.Resilience`, `StackExchange.Redis`; `FrameworkReference Microsoft.AspNetCore.App` |
| `src/VENUS.Api` | Application, Infrastructure, Common | `FluentValidation.AspNetCore`, EF Design (`PrivateAssets=all`), `HealthChecks.EntityFrameworkCore`, `Serilog.AspNetCore`, `Swashbuckle.AspNetCore`, `Microsoft.OpenApi` |

Два факта, которые легко перепутать:

- `VENUS.Api` **не** ссылается на `VENUS.Domain` напрямую — домен приходит
  транзитивно через Application/Infrastructure.
- `VENUS.Domain` и `VENUS.Common` не ссылаются друг на друга; оба берут только
  `NodaTime`. `IClock`/`SystemClock` живут в Common именно поэтому: Application
  и Infrastructure пользуются временем, не зная друг о друге.

Разрешённое направление: `Api → {Application, Infrastructure, Common}`,
`Infrastructure → {Application, Domain, Common}`, `Application → {Domain, Common}`.
Обратных ссылок быть не может.

## Что куда кладётся

| Слой | Пути и примеры |
|---|---|
| Domain | `Entities/` (`AutopostConfig`, `PostCandidate`, `Publication`, `PublicationAttempt`, `SendWindow`, `ProviderHealth`, `AuditEvent`), `Enums/` (`PublicationStatus`, `ImageRating`, `ProviderStrategy`, `UnknownRatingPolicy`, `MatoiSearchState`, ...). EF-атрибутов и `DbContext` здесь нет. |
| Common | `IClock.cs` (`IClock` + `SystemClock`), `Result.cs` (`Result`, `Result<T>`, `Error`). Примитивы без знания о домене и инфраструктуре. |
| Application | `DTOs/ConfigDtos.cs` (sealed records запросов/ответов), `Matoi/IMatoiClient.cs` + `MatoiDtos.cs`, `Telegram/ITelegramClient.cs` + `TelegramDtos.cs`, `Services/IConfigService.cs` (`IConfigService`, `IPublicationService`), `Services/CronHelper.cs`, `DependencyInjection.cs` (`AddApplication`, пока пустой). |
| Infrastructure | `Data/AppDbContext.cs`, `Data/Configurations/`, `Data/Migrations/`, `Data/DesignTimeDbContextFactory.cs`, `Identity/ApplicationUser.cs`, `Jobs/PublishingJob.cs` (там же `DiscoveryJob`, `RecoveryJob`), `Matoi/MatoiClient.cs` + `MatoiOptions.cs`, `Telegram/TelegramClient.cs` + `TelegramOptions.cs`, `Services/ConfigService.cs`, `Services/PublicationService.cs`, `Quartz/tables_postgres.sql` (EmbeddedResource), `DependencyInjection.cs` (`AddInfrastructure`). |
| Api | `Program.cs` (композиция, cookie-auth, antiforgery, rate limiter `login`, health, SPA fallback, миграции и bootstrap admin на старте), `Controllers/` (`Auth`, `Configs`, `Media`, `Publications`, `System`), `Auth/AuthDtos.cs` (`LoginRequest`, `UserInfo`). |

## Жёсткие запреты

- Infrastructure не течёт вверх: `VENUS.Application` и `VENUS.Domain` не
  упоминают `VENUS.Infrastructure`, `AppDbContext`, `DbContext`, `HttpClient`
  реализации, Quartz job'ы.
- Domain не знает про EF Core, HTTP, Telegram, Quartz. Единственный внешний
  пакет — `NodaTime`.
- Контроллер не содержит бизнес-логики: он принимает DTO, зовёт сервис из
  Application, переводит `Result.Error.Code` в HTTP-статус. Существующее
  исключение — `src/VENUS.Api/Controllers/MediaController.cs` (сам читает
  `AppDbContext` и проксирует поток через `IMatoiClient`); новые контроллеры
  так не делают.
- Пакет, нужный только слою, ставится этому слою, а не Api. У Api напрямую
  только EF Design (для `dotnet ef`) и HealthChecks; EF Core приходит
  транзитивно через Infrastructure.

Проверка нарушения — три команды из корня:

```bash
git grep -n "VENUS.Infrastructure" -- src/VENUS.Application src/VENUS.Domain
git grep -n "Microsoft.EntityFrameworkCore\|System.Net.Http\|Quartz" -- src/VENUS.Domain
git grep -n "ProjectReference" -- "src/**/*.csproj" "tests/**/*.csproj"
```

## Тестовые проекты

Схема плоская: `tests/VENUS.UnitTests`, `tests/VENUS.IntegrationTests`. Оба
сейчас **без единого теста и без `ProjectReference`** — только xunit-пакеты.
Per-layer тестовых проектов в VENUS нет и заводить их не нужно.

Новый тестовый проект обязан:

1. получить запись в `VENUS.slnx` (папка `/tests/`);
2. получить строку `COPY tests/<Project>/<Project>.csproj tests/<Project>/` в
   `Dockerfile` до `dotnet restore VENUS.slnx` — иначе restore в образе упадёт,
   хотя локально всё собирается;
3. версии пакетов брать из `Directory.Packages.props`, а не из шаблона.

## CPM и общие свойства

- Версия пакета — только в `Directory.Packages.props`. `Version` в
  `PackageReference` даёт ошибку restore **NU1008**, это не предупреждение.
  Новый пакет: `PackageVersion` в props, затем `PackageReference` без версии.
- Общие свойства (`TargetFramework net10.0`, `ImplicitUsings`, `Nullable`,
  `IsPackable=false`, дефолтный `Version`, `TreatWarningsAsErrors`, `NoWarn
  NU1902;NU1903`) — в `Directory.Build.props`. Новый `.csproj` их **не
  повторяет**: только `Sdk`, `PackageReference`, `ProjectReference` и то, что
  реально отличается.
- Новый `.csproj` добавляется в `VENUS.slnx` **и** в `Dockerfile` (список
  `COPY ... .csproj` перед restore). Одна из двух правок без второй проходит
  локально и падает в CI/образе.
- `Directory.Build.targets` трогать не нужно: он чинит разделители путей для
  `dotnet watch` на Unix.

## Когда новый проект НЕ нужен

Монолит из пяти слоёв — сознательное решение VENUS, а не недоделка. Новый
проект оправдан только доказанной границей: отдельный деплой, другой набор
зависимостей (как `Microsoft.NET.Sdk.Web` у Api), независимая версия/пакет.
«Чтобы было чище», «по одному классу на папку», «тесты на каждый слой» —
не причина. Сначала папка внутри существующего слоя.

## Миграции

Живут в `src/VENUS.Infrastructure/Data/Migrations` (сейчас
`20261120182155_InitialCreate` + `AppDbContextModelSnapshot.cs`). Добавляются
только через скрипт, а не руками:

```bash
./scripts/migrate.sh --action add --name AddSomething      # .\scripts\migrate.ps1 -Action add -Name AddSomething
```

`--action` также `update`, `bundle`, `remove`, `script`; проект и startup
заданы по умолчанию (`src/VENUS.Infrastructure`, `src/VENUS.Api`), output-dir —
`Data/Migrations`. Скрипт делает `dotnet tool restore` (локальный `dotnet-ef`
из `.config/dotnet-tools.json`).

## Чек-лист перед коммитом структурной правки

- [ ] `dotnet build VENUS.slnx` зелёный, `git grep` из раздела запретов пуст.
- [ ] Новый `.csproj` есть в `VENUS.slnx` и в `Dockerfile`.
- [ ] Новый пакет — `PackageVersion` в `Directory.Packages.props`, без `Version` в проекте.
- [ ] Тестовые изменения не добавили per-layer проектов и не сломали плоскую схему.
- [ ] Миграция создана скриптом и лежит в `Data/Migrations`.

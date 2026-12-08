---
name: backend-test-helpers
description: Conventions for writing .NET tests in VENUS — xunit v2 fixtures, real PostgreSQL for integration tests, CancellationToken in async APIs, and no network. Use when adding or fixing any test under tests/.
---

# Backend Test Helpers (VENUS)

Используй этот навык при написании **любых** тестов в `tests/VENUS.UnitTests` и
`tests/VENUS.IntegrationTests` — для сервисной логики, EF-запросов, контроллеров
и клиентов Matoi/Telegram.

Сейчас в обоих проектах **ноль тестов и ноль `ProjectReference`**. Всё, что ниже
про фикстуры, — инструкция, как заводить их с нуля, а не описание существующего
`TestKit`. Никакого общего тестового пакета в репозитории нет; если он понадобится,
это будет новый проект `tests/VENUS.TestKit` (будет создано) + запись в
`VENUS.slnx`, и решение о его появлении принимает человек, а не агент по ходу
задачи.

## Стек

| Пакет | Версия | Роль |
|---|---|---|
| `Microsoft.NET.Test.Sdk` | 17.14.1 | VSTest-хост |
| `xunit` | 2.9.3 | xunit **v2**: `[Fact]`, `[Theory]`, `IAsyncLifetime` из `Xunit` |
| `xunit.runner.visualstudio` | 3.1.4 | адаптер `dotnet test` |
| `coverlet.collector` | 6.0.4 | покрытие |

Версии — только в `Directory.Packages.props`. Пакета, которого там нет, в тестах
тоже нет: `Moq`, `NSubstitute`, `FluentAssertions`, `AutoFixture`, `Testcontainers`
сейчас **не подключены**, и добавлять их «по привычке» нельзя. Нужен пакет —
сначала строка `PackageVersion` в `Directory.Packages.props`, потом
`PackageReference` без `Version`.

## Главное правило: тест не ходит наружу

Ни сети, ни реального Matoi, ни реального Telegram Bot API. Всё, что наружу,
заменяется заглушкой в самом тест-проекте: `IMatoiClient`, `ITelegramClient`,
`IConfigService` — обычные интерфейсы в `src/VENUS.Application`, их реализует
несколько десятков строк в тесте.

```csharp
internal sealed class RecordingTelegramClient : ITelegramClient
{
    public List<(string ChatId, string? Caption)> Sent { get; } = [];

    public Task<TelegramChatInfo?> GetChatAsync(string chatId, CancellationToken ct = default) =>
        Task.FromResult<TelegramChatInfo?>(null);

    public Task<TelegramMemberInfo?> GetMyChatMemberAsync(string chatId, CancellationToken ct = default) =>
        Task.FromResult<TelegramMemberInfo?>(null);

    public Task<TelegramSendResult> SendPhotoAsync(
        string chatId, Stream photo, string fileName, string? caption, CancellationToken ct = default)
    {
        Sent.Add((chatId, caption));
        return Task.FromResult(new TelegramSendResult(true, MessageId: "test-1"));
    }
}
```

Заглушка реализует интерфейс **полностью** и считает вызовы; она не «делает вид»,
что сходила в сеть.

**Исключение одно, и оно обязательное**: база. Любая проверка работы с БД идёт
против настоящего PostgreSQL.

## Провайдер EF: только PostgreSQL

`UseInMemoryDatabase`, `UseSqlite` и `SqliteConnection` в `tests/` не
используются, и пакеты `Microsoft.EntityFrameworkCore.InMemory` / `.Sqlite`
отсутствуют в `Directory.Packages.props`. Причина не в строгости: обходные
провайдеры проверяют собранную модель, а не работу с базой. Расхождения, которые
они скрывают, — `DateTime` с `Kind=Local` в `timestamptz`, смешение UTC и
локального времени, `SaveChangesAsync`, вернувший счётчик вместо числа
затронутых строк. В VENUS время в домене — NodaTime (`Instant`, `LocalDate`),
маппинг идёт через `Npgsql.EntityFrameworkCore.PostgreSQL.NodaTime`; InMemory
этот маппинг не воспроизводит вообще.

## Где взять PostgreSQL

Репозиторий уже даёт настоящую базу двумя путями, и в обоих фикстура читает
один и тот же connection string из окружения (`DATABASE__CONNECTIONSTRING`):

- локально — `./scripts/infra-up.sh` поднимает compose (`postgres`, `redis`), а
  `./scripts/test.sh --integration-only --start-infra` дополнительно
  идемпотентно создаёт базу `autoposter_test` и экспортирует
  `DATABASE__CONNECTIONSTRING`, если порт postgres опубликован.
  `deploy/docker-compose.yml` намеренно публикует только `api`, поэтому для
  подключения с хоста нужен локальный dev-оверрайд, либо тесты запускаются
  внутри сети compose / через Testcontainers; иначе скрипт печатает WARN и
  строку не выставляет;
- в CI — сервис-контейнер `postgres:17-alpine` в `.github/workflows/ci.yml`,
  который выставляет ту же переменную.

Поэтому фикстура интеграционных тестов должна **читать**
`DATABASE__CONNECTIONSTRING`, а не хардкодить хост: в CI и локально значения
разные.

```csharp
internal static class TestDatabase
{
    public static string ConnectionString =>
        Environment.GetEnvironmentVariable("DATABASE__CONNECTIONSTRING")
        ?? throw new InvalidOperationException(
            "DATABASE__CONNECTIONSTRING is not set. Run ./scripts/test.sh with a published " +
            "postgres port, or provide a Testcontainers database.");
}
```

Если в будущем понадобится база, которую тест поднимает сам (без compose и без
сервиса CI), — это Testcontainers. **Добавлять при появлении интеграционных
тестов**, не раньше: `Testcontainers.PostgreSql` в `Directory.Packages.props`
(строка `PackageVersion`), затем `PackageReference` в
`tests/VENUS.IntegrationTests`. Тогда контейнер живёт в `ICollectionFixture`,
чтобы подниматься один раз на прогон, а не на класс.

## Схема: настоящие миграции

Схема в тестах строится **миграциями**, а не `EnsureCreated`. В репозитории одна
миграция — `src/VENUS.Infrastructure/Data/Migrations/20261120182155_InitialCreate.cs`,
и именно она источник правды для схемы.

```csharp
await using var db = new AppDbContext(options);
await db.Database.MigrateAsync(cancellationToken);
```

`EnsureCreated` строит схему из модели, а не из миграций: расхождение с
production всплывёт только на развёртывании. `APP__AutoMigrate=true` включает
`EnsureCreated` как fallback — в тестах этот флаг не выставляй.

## Фикстуры с нуля: xunit v2

Что важно знать про xunit **v2**:

- `IAsyncLifetime` лежит в `Xunit`, методы — `Task InitializeAsync()` и
  `Task DisposeAsync()` (именно `Task`, не `ValueTask`).
- Встроенного «токена теста» нет. `CancellationToken` в тест передаёшь сам
  (см. ниже) — брать его неоткуда.
- `[Fact]`, `[Theory]` + `[InlineData]` / `[MemberData]` / `[ClassData]`,
  `[Trait("Category", "Integration")]`.
- Один экземпляр класса теста на **каждый** тест-метод. Дорогую базу выноси в
  `IClassFixture<T>` — она создаётся один раз на класс.

Контекст на тест (изоляция, когда тестов немного):

```csharp
internal sealed class AppDbContextFixture : IAsyncLifetime
{
    public AppDbContext Db { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(TestDatabase.ConnectionString,
                npgsql => npgsql.UseNodaTime())
            .Options;

        Db = new AppDbContext(options);
        await Db.Database.MigrateAsync();
    }

    public async Task DisposeAsync() => await Db.DisposeAsync();
}

public sealed class PublicationServiceTests : IClassFixture<AppDbContextFixture>
{
    private readonly AppDbContextFixture _fixture;

    public PublicationServiceTests(AppDbContextFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Database_is_migrated_and_queryable()
    {
        var count = await _fixture.Db.Publications.CountAsync();
        Assert.Equal(0, count);
    }
}
```

xunit вызывает `InitializeAsync` фикстуры перед первым тестом класса и
`DisposeAsync` — после последнего. Фикстура без `IAsyncLifetime` и без
`IDisposable`/`IAsyncDisposable` не освободит ресурсы вообще.

### Классы идут параллельно — база должна это пережить

xunit запускает **классы** параллельно. Одна и та же база `autoposter_test` у
двух параллельных классов = плавающие падения на общих таблицах. Варианты, в
порядке предпочтения:

1. Своя база на класс: в фикстуре `CREATE DATABASE venus_test_<guid>` на общем
   сервере и `DROP DATABASE` в `DisposeAsync`. Так сохраняется параллельность и
   изоляция.
2. Одна база на весь прогон + `[Collection("Database")]` на всех классах,
   которым нужна база: сериализует их, но требует ручной уборки данных между
   тестами.
3. `[assembly: CollectionBehavior(DisableTestParallelization = true)]` — последнее
   средство, прогон становится медленным.

## CancellationToken — обязателен в сигнатурах

Каждый асинхронный метод в `src/` принимает `CancellationToken` последним
параметром. В тестах передавай его явно — `CancellationToken.None` для коротких
проверок или токен с таймаутом там, где тест может зависнуть (фоновой цикл,
ожидание события):

```csharp
using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
await service.PublishDueAsync(cts.Token);   // service: IPublicationService
```

Имя параметра смотри в сигнатуре: в интерфейсах VENUS токен называется `ct` и
имеет `= default`, поэтому при необходимости передавай его именованно —
`ct: cts.Token`. Тест, который вызывает `SomeAsync()` без токена, либо не
компилируется, либо (при `= default`) не отменится по таймауту и заблокирует
прогон.

## Время — через IClock

`src/VENUS.Common/IClock.cs` — `Instant Now { get; }` и `SystemClock`. В тестах
подставляй реализацию с управляемым `Now`, а не `DateTime.UtcNow` и не
`SystemClock`:

```csharp
internal sealed class FakeClock(Instant now) : IClock
{
    public Instant Now { get; set; } = now;
}
```

Домен хранит время в NodaTime-типах; `Instant` всегда UTC, локальное время для
показа зовёт `ToLocalTime()` на границе. Тест, сравнивающий `Instant` с
`DateTime.Now`, фиксирует баг, а не поведение.

## Smoke-тест в каждом проекте

В обоих проектах сейчас ноль тестов, поэтому `dotnet test` печатает «нет
доступных тестов» и завершается кодом 0 — зелёный прогон ничего не проверяет.
Первый тест, который стоит написать, — smoke: он грузит сборку сервиса и падает,
если `ProjectReference` потерялся.

```csharp
public sealed class SmokeTests
{
    [Fact]
    public void Infrastructure_assembly_loads()
    {
        Assert.NotNull(typeof(AppDbContext).Assembly);
    }
}
```

Для этого в `.csproj` теста нужен `ProjectReference` — сейчас его нет ни в одном
из двух проектов:

```xml
<ItemGroup>
  <ProjectReference Include="..\..\src\VENUS.Infrastructure\VENUS.Infrastructure.csproj" />
</ItemGroup>
```

## Комментарии в тестах — почему, а не что

Комментарий оправдан там, где тест фиксирует **решение**, а не механику: почему
база своя на класс, почему время берётся из `IClock`, а не из системных часов.
Пересказ кода — мусор, который устаревает первым.

## Пути на разных ОС

CI гоняет тесты на `ubuntu-latest`, локальная разработка — на Windows. Виндовые
пути в тестовых данных недопустимы: собирай их через `Path.Combine`, а не
константой вида `C:\Alerts\_converted\...`. То же с набором запрещённых символов
имени файла: `Path.GetInvalidFileNameChars()` на Linux знает только про NUL и
`/`, поэтому ожидаемый набор задавай явно в тесте, а не выводи из платформы.

## Перед сдачей

```bash
dotnet test tests/VENUS.UnitTests/VENUS.UnitTests.csproj -c Release
dotnet test tests/VENUS.IntegrationTests/VENUS.IntegrationTests.csproj -c Release
./scripts/test.sh --integration-only --start-infra   # если тесту нужна база
./scripts/lint.sh --fix                              # dotnet format + oxlint --fix
```

Фильтры, `--no-build` и разбор вывода — в skill `dotnet-test-run`.

Интеграционному тесту нужен Docker (локально Docker Desktop, в CI — сервис
`postgres` из workflow). Новый тестовый проект ⇒ добавить в `VENUS.slnx`;
отдельной матрицы тестов в CI нет — workflow вызывает один
`dotnet test -c Release --no-build` по решению.

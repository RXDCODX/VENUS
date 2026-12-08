---
name: dotnet-test-run
description: Run .NET tests in the VENUS solution with VSTest filtering, build verification, and localized result parsing. Use when the user asks to run tests, run a single test or class, check coverage, or verify a change before committing.
---

# .NET Test Run (VENUS, xunit v2 + VSTest)

Тестовые проекты — `tests/VENUS.UnitTests` и `tests/VENUS.IntegrationTests`. Оба
на **xunit v2** и запускаются через **VSTest** (`Microsoft.NET.Test.Sdk` +
`xunit.runner.visualstudio`):

| Пакет | Роль |
|---|---|
| `Microsoft.NET.Test.Sdk` (17.14.1) | VSTest-хост |
| `xunit` (2.9.3) | фреймворк, `[Fact]` / `[Theory]`, `IAsyncLifetime` из `Xunit` |
| `xunit.runner.visualstudio` (3.1.4) | адаптер для `dotnet test` |
| `coverlet.collector` (6.0.4) | датаколлектор покрытия для VSTest |

Версии живут только в `Directory.Packages.props` (CPM). `Version` в
`PackageReference` даёт ошибку restore NU1008.

## Главная ловушка: зелёный прогон ничего не доказывает

Сейчас в обоих проектах **ноль тестов**. `dotnet test` на пустом проекте
печатает «нет доступных тестов» / «no test is available» и возвращает
**код выхода 0**. То есть успешный `dotnet test` в этом репозитории не означает,
что что-то проверено. Всегда смотри на число выполненных тестов в выводе, а не на
код возврата.

## Workflow

```bash
# собрать проект тестов (ошибки компиляции — до анализа результатов)
dotnet build tests/VENUS.UnitTests/VENUS.UnitTests.csproj -c Release

# все тесты проекта
dotnet test tests/VENUS.UnitTests/VENUS.UnitTests.csproj -c Release

# один тест по полному имени
dotnet test tests/VENUS.UnitTests/VENUS.UnitTests.csproj -c Release \
  --filter "FullyQualifiedName~MyNamespace.MyClass.MyTest"

# один класс (суффикс совпадает с любым FQN)
dotnet test tests/VENUS.UnitTests/VENUS.UnitTests.csproj -c Release \
  --filter "FullyQualifiedName~MyClass"

# без повторной сборки, если только что собирали
dotnet test tests/VENUS.UnitTests/VENUS.UnitTests.csproj -c Release --no-build

# подробный вывод
dotnet test tests/VENUS.UnitTests/VENUS.UnitTests.csproj -c Release \
  --logger "console;verbosity=detailed"
```

Фильтр — обычное VSTest-выражение: `FullyQualifiedName~X` (подстрока),
`FullyQualifiedName=X` (точное совпадение), `|` (или), `&` (и),
`Category=Name` для `[Trait("Category","Name")]`. Других форм фильтра в репозитории
нет.

Ошибки компиляции исправляй до анализа тестов. В `Directory.Build.props` включён
`TreatWarningsAsErrors`: предупреждение компилятора ломает сборку, и `dotnet
test` упадёт на шаге сборки, не дойдя до тестов.

## Скрипты репозитория

```bash
./scripts/test.sh                                  # unit + integration
./scripts/test.sh --unit-only                      # только unit
./scripts/test.sh --filter "FullyQualifiedName~X"  # фильтр для обоих проектов
./scripts/test.sh --coverage                       # + XPlat Code Coverage
./scripts/test.sh --integration-only --start-infra # поднять postgres+redis и прогнать integration
```

PowerShell-эквивалент — `.\scripts\test.ps1`: `-Unit`, `-Integration`,
`-Frontend`, `-All`, `-StartInfra`, `-Filter "…"`, `-Coverage`,
`-Configuration Release`. Обрати внимание: в PowerShell это отдельные switch'и
`-Unit`/`-Integration`, а не `-UnitOnly`/`-IntegrationOnly` из bash-версии.
Скрипт не реализует `-h`/`--help`; параметры видны в его начале.

## Разбор результата

Вывод `dotnet test` **локализован** под язык ОС: на русской Windows это
«Общее количество тестов», «Пройден!», «Сбой», «Пропущено», на английской —
`Total tests`, `Passed!`, `Failed`, `Skipped`. Ориентируйся на смысл, не на
конкретную строку.

| Что искать | Значит |
|---|---|
| `Passed!` / `Пройден!` | всё зелёное |
| `Failed!` / `Сбой!` | есть упавшие тесты |
| `Total tests` / `Общее количество тестов` | сколько реально выполнилось |
| `Passed` / `Пройдено` | число прошедших |
| `Failed` / `Сбой` | число упавших |
| `Skipped` / `Пропущено` | число пропущенных |
| `No test is available` / `нет доступных тестов` | тестов не найдено: пустой проект или неверный фильтр |
| `No test matches the given testcase filter` | фильтр не совпал ни с одним тестом |
| `error CS…` / `error NU…` | упала сборка или restore, а не тесты |

Код выхода 0 — успех прогона (включая случай «ноль тестов»), ненулевой — упавшие
тесты, ошибка сборки или инфраструктуры. Код 1 при валидной сборке почти всегда
означает либо упавший тест, либо фильтр, не нашедший совпадений.

## Интеграционные тесты

`tests/VENUS.IntegrationTests` требует живой Postgres и Redis. База готовится
скриптом:

```bash
./scripts/test.sh --integration-only --start-infra
```

Скрипт вызывает `./scripts/infra-up.sh` (docker compose: `postgres`, `redis`) и
идемпотентно создаёт базу `autoposter_test` в контейнере postgres, если её ещё
нет. `DATABASE__CONNECTIONSTRING` он экспортирует только если опубликован порт
postgres, `REDIS__CONNECTION` — только если опубликован порт redis; в строки
идёт фактический host-порт из `docker compose port`. `deploy/docker-compose.yml`
намеренно публикует порт только у `api`. Без опубликованного порта (локальный
dev-оверрайд не задан) скрипт печатает WARN, и тесты с хоста базу не увидят —
запускай их внутри сети compose или через Testcontainers. Строка собирается из
`POSTGRES_HOST`, `POSTGRES_USER`, `POSTGRES_PASSWORD` и `TEST_DATABASE_NAME`
(дефолты совпадают с compose и `.env.example`); host-порт берётся из
`docker compose port`, а `POSTGRES_PORT` — запасной вариант. Если запускаешь
`dotnet test` напрямую, выставь переменные сам — иначе интеграционный тест не
найдёт базу.

## Покрытие

```bash
dotnet test tests/VENUS.UnitTests/VENUS.UnitTests.csproj -c Release \
  --collect "XPlat Code Coverage"
```

Собирает `coverlet.collector`; результат — `coverage.cobertura.xml` внутри
`TestResults/<guid>/`. Отдельного скрипта слияния отчётов и порога покрытия в
репозитории нет — не выдумывай CI-пайплайны покрытия, их здесь не существует.
`./scripts/test.sh --coverage` добавляет тот же `--collect` к обоим проектам.

## Форматирование перед сдачей

```bash
./scripts/lint.sh --fix     # dotnet format + oxlint --fix
./scripts/verify.sh         # гейт: restore -> формат -> Release build -> тесты -> фронтенд
```

`dotnet format VENUS.slnx --verify-no-changes` в этом репозитории **красный**
(унаследованный долг: порядок using, IDE0005, whitespace), поэтому `verify.sh`
по умолчанию только предупреждает об этом шаге. `--strict` делает его
блокирующим. Для правки одного файла хватает
`dotnet format VENUS.slnx --include path/to/File.cs`.

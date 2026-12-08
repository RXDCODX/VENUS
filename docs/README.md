# Документация VENUS

Документы разделены по назначению: описание текущей реализации, операционные руководства, планы и правила разработки. Всё, что описывает поведение, должно подтверждаться кодом в `src/` и `web/`; планы описывают намерения и требованиями не являются.

## Обзор и архитектура

| Документ | Назначение |
|---|---|
| [Архитектура](architecture.md) | Состав решения и направление зависимостей, рантайм ASP.NET Core, поток публикации (Matoi → Telegram), планировщик Quartz, данные и миграции, фронтенд |
| [README репозитория](../README.md) | Быстрый старт, состав стека, ссылки на деплой |

## Развёртывание и эксплуатация

| Документ | Назначение |
|---|---|
| [Развёртывание](deployment.md) | Docker Compose, ручная установка, миграции, reverse proxy/HTTPS, бэкапы |
| [Runbook](runbook.md) | Локальная разработка, миграции, compose, backup/restore, диагностика |
| [deploy/README.md](../deploy/README.md) | Самодостаточный deployment kit: образы, install/update/status, HTTPS |

## Планы

| Документ | Назначение |
|---|---|
| [Каталог планов](plans/README.md) | Что лежит в `plans/` и в каком статусе |
| [Автопостинг Booru → Telegram (C# + React)](plans/autoposting-booru-telegram-csharp-react.md) | Основной технический план реализации под текущий стек |
| [Автопостинг Booru → Telegram (Java)](plans/autoposting-booru-telegram.md) | Исходный Java-план, из которого вырос C#/React-план |

Планы — это проектные заметки и предложения, а не реализованные требования. Пункт плана считается выполненным только когда соответствующее изменение появилось в коде (`src/`, `web/`) и его можно проверить по файлам и тестам. Ни один план не является контрактом API, схемы БД или поведения.

## Правила разработки

| Документ | Назначение |
|---|---|
| [AGENTS.md](../AGENTS.md) | Команды, layout, конвенции и подводные камни репозитория |
| [venus-project-structure](../.opencode/skills/venus-project-structure/SKILL.md) | Слои решения, куда класть новый код |
| [venus-code-conventions](../.opencode/skills/venus-code-conventions/SKILL.md) | Соглашения по C#/TS, Result, CancellationToken, форматирование |
| [venus-repo-maintenance](../.opencode/skills/venus-repo-maintenance/SKILL.md) | Обслуживание репозитория: скрипты, CI, зависимости |
| [dotnet-test-run](../.opencode/skills/dotnet-test-run/SKILL.md) | Как запускать тесты и читать их вывод |
| [backend-test-helpers](../.opencode/skills/backend-test-helpers/SKILL.md) | Заготовки для бэкенд-тестов |
| [frontend-type-check](../.opencode/skills/frontend-type-check/SKILL.md) | Проверка типов и сборка фронтенда |
| [code-review](../.opencode/skills/code-review/SKILL.md) | Ревью изменений |
| [code-review-and-quality](../.opencode/skills/code-review-and-quality/SKILL.md) | Чеклисты качества, security и performance |
| [make-no-mistake](../.opencode/skills/make-no-mistake/SKILL.md) | Дисциплина правок: минимальный diff, проверка перед выводом |
| [build-for-good-ux](../.opencode/skills/build-for-good-ux/SKILL.md) | Требования к UX и доступности интерфейса |

## Тесты

| Документ | Назначение |
|---|---|
| [.qa/test-plan.md](../.qa/test-plan.md) | Честный тест-план: текущее состояние, что покрывать, как запускать, правила |

---
name: frontend-type-check
description: Validate the VENUS React/Vite frontend in web/ — install, lint with oxlint, typecheck and build with tsc -b && vite build. Use when changing anything under web/ or when checking that a frontend change compiles and lints.
---

# Frontend checks (web/)

Фронтенд — React 19 + Vite 8 + TypeScript, отдельное приложение в `web/` с
собственным `package.json`. Бэкенд к нему отношения не имеет: сборка `web/`
проверяется своими командами, а не `dotnet build`.

## Команды

Все — из каталога `web/`:

```bash
npm ci            # установка строго по package-lock.json (в CI то же самое)
npm run lint      # oxlint, конфиг .oxlintrc.json
npm run build     # tsc -b && vite build -> web/dist
npm run dev       # vite, порт 5173
npm run preview   # локальный предпросмотр собранного dist
```

`npm install` допустим локально, но `npm ci` — то, что делает CI, и то, что
гарантирует совпадение с lock-файлом.

**Тестового скрипта нет.** В `package.json` ровно четыре скрипта: `dev`,
`build`, `lint`, `preview`. `npm test` упадёт с «Missing script: test» — это
ожидаемо, а не поломка. CI вызывает `npm test -- --run || true` и молча
пропускает шаг; не считай это признаком наличия тестов.

Либо через скрипты репозитория из корня:

```bash
./scripts/lint.sh --no-backend            # только oxlint
./scripts/lint.sh --fix --no-backend      # oxlint --fix
./scripts/build.sh --no-backend           # только Vite-сборка
./scripts/verify.sh                       # гейт целиком, включая фронтенд
```

PowerShell: `.\scripts\lint.ps1 -Backend:$false`, `.\scripts\build.ps1
-Backend:$false`. В `.sh` флаги обратные (`--no-backend`), в `.ps1` —
выключение switch'а через `:$false`.

`verify.sh` собирает фронтенд **только если существует `web/node_modules`**;
иначе шаг помечается `[skip]` с подсказкой про `./scripts/setup.sh`. Пропущенный
шаг — не пройденный шаг.

## Что именно проверяет сборка

- `tsc -b` — это **build mode** по `tsconfig.json`, который ссылается на
  `tsconfig.app.json` и `tsconfig.node.json`. `noEmit` в обоих уже настроен, так
  что отдельный `tsc --noEmit` не нужен: `npm run build` уже включает проверку
  типов.
- В `tsconfig.app.json` включены `noUnusedLocals`, `noUnusedParameters`,
  `noFallthroughCasesInSwitch`, `verbatimModuleSyntax` и `erasableSyntaxOnly`
  (значит, `enum`, `namespace` и параметры-свойства конструктора не пройдут).
  При этом `"strict"` **не** включён — не считай, что строгий режим уже стоит.
- `vite build` — бандл в `web/dist` (каталог в `.gitignore`, в коммит не идёт).
- `oxlint` — правила из `.oxlintrc.json`: `react`, `typescript`, `oxc`;
  `react/rules-of-hooks` = error, `react/only-export-components` = warn.
  oxlint не проверяет типы, поэтому `lint` и `build` не заменяют друг друга.

Сборка строгая только в том смысле, что `tsc -b` падает на ошибках типов;
`TreatWarningsAsErrors` из `Directory.Build.props` к фронтенду не применяется.

## Dev-окружение

`npm run dev` поднимает Vite на `http://localhost:5173` и проксирует на бэкенд
(`web/vite.config.ts`):

| Префикс | Куда |
|---|---|
| `/api` | `http://localhost:8080` |
| `/health` | `http://localhost:8080` |

Значит, для живого дев-режима бэкенд должен слушать `:8080`
(`./scripts/run-api.sh` или `./scripts/run.sh` для API + Vite вместе). Если
бэкенд в Docker, порт должен быть проброшен — иначе прокси отдаст 502, и это
проблема окружения, а не фронтенда.

## Аутентификация

Cookie-аутентификация + antiforgery: перед не-GET запросом фронтенд обязан
получить токен с `/api/v1/auth/xsrf` и отправить его заголовком `X-XSRF-TOKEN`.
Это уже реализовано в `web/src/api/client.ts` (`ensureXsrf`, `withCredentials`,
`baseURL: '/'`); новый код должен ходить через этот клиент, а не через голый
`fetch`, иначе получит 400 от antiforgery.

## Ловушки

- `web/src/api/generated/` — каталог сгенерированного API-клиента, в git не
  попадает и **в чистом клоне отсутствует** (появится после генерации). Если он
  ещё не создан, импорт из него не соберётся: сначала генерация, потом сборка.
  Правки в сгенерированном коде не делай — их съест следующая генерация.
- `web/dist` и `web/node_modules` коммитить нельзя (есть в `.gitignore`).
- `package-lock.json` коммитится и руками не правится.
- Смена версии пакета в `web/package.json` без обновления lock-файла ломает
  `npm ci` в CI.

## Перед сдачей

```bash
cd web
npm run lint
npm run build
```

Оба должны быть зелёными, и оба должны быть запущены — `lint` без `build` не
проверяет типы, `build` без `lint` не проверяет правила oxlint. Для изменений в
UI пройди ещё чек-лист skill `build-for-good-ux`: загрузка, успех, ошибка и
пустое состояние на каждом экране.

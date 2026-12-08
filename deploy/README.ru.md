# Разворачивание VENUS — русская версия

Адаптация [`deploy/README.md`](README.md) (первоисточник, английский). Здесь то же самое,
но с акцентом на «поднять стенд и начать тестировать». Если что-то расходится — верен
английский файл.

Набор для развёртывания самодостаточный: один compose-файл, один шаблон `.env` и пары
скриптов.

- `deploy/docker-compose.yml` — стек: `api`, `migrate`, `postgres`, `redis`, `matoi`
- `.env.example` — шаблон конфигурации, копируется в `.env` в корне репозитория
- `deploy/install.sh` / `install.ps1` — первая установка: скачать образ (или собрать из
  исходников), запустить, дождаться здоровья
- `deploy/update.sh` / `update.ps1` — обновление на другой тег: бэкап, pull, пересоздание,
  проверка
- `deploy/status.sh` / `status.ps1` — состояние контейнеров и оба health-эндпоинта;
  ненулевой код возврата, если что-то не так
- `deploy/backup.sh` / `backup.ps1` — `pg_dump` для случая, когда PostgreSQL доступен напрямую

Все команды в этом файле выполняются **из корня репозитория**.

## Тестировщику: быстрый старт

```bash
git clone https://github.com/RXDCODX/VENUS.git
cd VENUS

cp .env.example .env
# в .env заполнить помеченные [REQUIRED]:
#   TELEGRAM__BOTTOKEN, POSTGRES_PASSWORD,
#   DATABASE__CONNECTIONSTRING (тот же пароль, что в POSTGRES_PASSWORD),
#   ADMIN_BOOTSTRAP_PASSWORD
# ADMIN_BOOTSTRAP_PASSWORD: минимум 8 символов и хотя бы одна цифра,
# иначе первый старт упадёт (пример: Your_own_passw0rd)
${EDITOR:-vi} .env

chmod +x deploy/*.sh          # нужно, только если при скачивании zip потерялись права

./deploy/install.sh --tag pr-1        # сборка из PR (см. «Теги образов»)
# ./deploy/install.sh --tag latest    # последний стабильный релиз (когда он опубликован)
# ./deploy/install.sh --local         # собрать из исходников, если образов нет
```

`install.sh` проверяет Docker, создаёт `.env` из `.env.example`, если его нет, отказывается
стартовать, пока в `.env` остались заглушки `change_me`, скачивает образ
`ghcr.io/rxdcodx/venus:<tag>`, поднимает стек и ждёт до 180 с ответа
`http://localhost:<API_PORT>/health/live`. Завершается так:

```
OK: VENUS is running with image ghcr.io/rxdcodx/venus:pr-1
  Open:     http://localhost:8080
```

Повторный запуск `install.sh` безопасен (идемпотентен).

Windows (PowerShell):

```powershell
git clone https://github.com/RXDCODX/VENUS.git
cd VENUS
Copy-Item .env.example .env
notepad .env                       # заполнить значения [REQUIRED]
./deploy/install.ps1 -Tag pr-1
```

Откройте `http://localhost:8080` (если 8080 на машине занят — задайте `API_PORT=18080` в
`.env` до установки и открывайте `http://localhost:18080`), войдите логином и паролем из
`ADMIN_BOOTSTRAP_USERNAME` / `ADMIN_BOOTSTRAP_PASSWORD`. Дальше — раздел «Первый вход и
настройка приложения».

## Что разворачивается

```
                    :${API_PORT:-8080} -> 8080 (единственный опубликованный порт)
                            |
  браузер / прокси  -----> [ api ]  .NET 10 ASP.NET Core + React SPA в wwwroot
                            |  \__ /health/live, /health/ready
                            |
              +-------------+--------------+
              |                            |
        [ postgres:17 ]              [ redis:7 ]
              ^                            |
              |                            |
        [ migrate ]                  [ matoi:3000 ]
```

| Сервис | Образ | Роль | Порт наружу |
|---|---|---|---|
| `api` | `${VENUS_IMAGE}` (target `final`) | ASP.NET Core API + собранный SPA, планировщик Quartz, health-эндпоинты | `API_PORT` (по умолчанию `8080`) |
| `migrate` | тот же образ | одноразовый: применяет миграции EF Core и создаёт админа, затем выходит с кодом 0 | нет |
| `postgres` | `postgres:17-alpine` | основная БД | нет |
| `redis` | `redis:7-alpine` | координация Quartz / кэш | нет |
| `matoi` | `ghcr.io/sinkaroid/matoi:${MATOI_TAG:-latest}` | шлюз к booru-провайдерам | нет |

### Как реально выполняются миграции

`api` стартует только после успешного завершения `migrate` (`depends_on: condition:
service_completed_successfully`), поэтому на чистой БД схема готова до того, как приложение
начнёт принимать запросы. Одноразовое поведение задаёт не build-target `migrate`, а
переопределение `entrypoint: ["/usr/local/bin/venus-migrate"]` в compose — этот скрипт есть
в образе. Он запускает обычный entrypoint, ждёт `/health/live` (инициализация — миграции,
схема Quartz, bootstrap админа — выполняется *до* старта Kestrel), затем останавливает
приложение и выходит с 0. Ненулевой код означает, что старт не удался, и `api` намеренно не
запускается.

- `MIGRATE_TIMEOUT_SECONDS` (по умолчанию `180`) ограничивает это ожидание — увеличьте на
  медленных дисках или при большом объёме миграций.
- `api` и сам умеет мигрировать (`appsettings.json`: `APP:AutoMigrate=true`), но порядок
  всё равно держат, чтобы одновременно мигрировал только один контейнер. И **не** задавайте
  `APP__AutoMigrate` в `.env` (см. «Переменные»).

Данные живут в именованных volume `venus_postgres_data` и `venus_redis_data` (имя проекта
compose — `venus`); удаление контейнеров данные не удаляет.

## Требования

- **Docker Engine 24+** с плагином **Compose v2** (`docker compose version`) или Docker
  Desktop. Rootless Docker подходит.
- **~2 ГБ RAM** и **~2 ГБ свободного диска** под образы (плюс рост базы).
- **Токен Telegram-бота** от [@BotFather](https://t.me/BotFather).
- **Учётные данные/ключ Matoi** для нужных провайдеров (встроенный `matoi` — обычный
  экземпляр без ключа; если нужны свои провайдеры — свой Matoi).
- **Домен**, если нужен HTTPS (для продакшена обязательно: вход на cookie).
- **`linux/amd64`** — опубликованные образы только под amd64. На arm64 (Apple silicon,
  Ampere) либо собирайте из исходников (`--local`), либо запускайте опубликованный образ в
  эмуляции.

## Переменные `.env`

Все переменные — в `.env` в корне репозитория (шаблон: `.env.example`). Значения
**[REQUIRED]** обязаны быть изменены; `install.sh` откажется стартовать, пока
`TELEGRAM__BOTTOKEN`, `POSTGRES_PASSWORD`, `ADMIN_BOOTSTRAP_PASSWORD` или
`DATABASE__CONNECTIONSTRING` содержат `change_me`.

| Переменная | Что это и где взять | По умолчанию |
|---|---|---|
| `VENUS_IMAGE` | образ для `api` и `migrate`. `venus:local` — сборка из исходников, `ghcr.io/rxdcodx/venus:<тег>` — опубликованный. Ставится скриптами `--tag` / `--image` / `--local` | `venus:local` |
| `API_PORT` | порт хоста, на котором публикуется SPA/API (контейнер всегда слушает 8080). Меняйте, если 8080 занят: скрипты, их health-пробы и печатаемые ссылки следуют за этим значением | `8080` |
| `POSTGRES_DB` | имя базы | `autoposter` |
| `POSTGRES_USER` | пользователь базы | `autoposter` |
| `POSTGRES_PASSWORD` | **[REQUIRED]** пароль базы. Придумайте свой: он «запекается» в volume при первом старте, позже меняется только через volume или `ALTER ROLE` | `change_me` |
| `DATABASE__CONNECTIONSTRING` | **[REQUIRED]** строка Npgsql. В compose хост `postgres`; пароль должен совпадать с `POSTGRES_PASSWORD` | `Host=postgres;Database=autoposter;Username=autoposter;Password=change_me` |
| `REDIS__CONNECTION` | Redis `host:port` | `redis:6379` (ставит compose) |
| `ASPNETCORE_URLS` | адрес, на котором слушает Kestrel внутри контейнера | `http://+:8080` |
| `TELEGRAM__BOTTOKEN` | **[REQUIRED]** токен бота от @BotFather (`123456789:AAH...`). Один бот на инстанс | `change_me` |
| `TELEGRAM__MINSENDINTERVALSECONDS` | минимальная пауза между отправками в Telegram | `3` |
| `MATOI__BASEURL` | адрес Matoi | `http://matoi:3000` (ставит compose) |
| `MATOI__APIKEY` | ключ Matoi. Встроенному контейнеру ключ не задан — можно оставить пустым (`install.sh` выдаст предупреждение). Заполняйте, если ваш экземпляр Matoi требует ключ (`MATOI_API_KEY` в его окружении) | пусто |
| `MATOI_TAG` | тег контейнера Matoi; в продакшене фиксировать | `latest` |
| `ADMIN_BOOTSTRAP_USERNAME` | логин первого администратора (используется, только когда таблица пользователей пуста) | `admin` |
| `ADMIN_BOOTSTRAP_PASSWORD` | **[REQUIRED]** пароль первого администратора. Политика: **≥ 8 символов и хотя бы одна цифра** (регистр и спецсимволы не требуются). Неподходящее значение ломает первый старт — см. «Если что-то не работает» | `Change_me_first_run1` |
| `MIGRATE_TIMEOUT_SECONDS` | сколько `migrate` ждёт инициализации, прежде чем упасть | `180` |
| `APP__INSTANCE_ID` | стабильный id экземпляра для кластерных конфигураций | пусто |
| `APP__DEFAULTTIMEZONE` | таймзона для расчёта расписаний | `Asia/Almaty` |
| `MEDIA__TEMPDIR` | временная папка для скачанных медиа | `/tmp/autoposter` |
| `MEDIA__MAXBYTES` | максимальный размер медиа в байтах | `10485760` |
| `QUARTZ__ISCLUSTERED` | `true`, когда несколько экземпляров API делят одну базу | `true` |
| `QUARTZ__INSTANCENAME` / `QUARTZ__INSTANCEID` | идентичность планировщика Quartz | `AutoPosterScheduler` / `AUTO` |

`ASPNETCORE_ENVIRONMENT` не задан, поэтому контейнеры работают как **Production** — именно
поэтому пароль bootstrap-админа обязателен.

Чего в `.env` нет:

- **Ключи booru-провайдеров** (`DANBOORU_API_KEY`, `GELBOORU_API_KEY`, `RULE34_API_KEY`,
  `E621_API_KEY` и т.д.) задаются в окружении контейнера `matoi`, а не в VENUS. Danbooru —
  https://danbooru.donmai.us/profile, Gelbooru — Options → API Access. Для `safebooru`,
  `yandere`, `konachan`, `rule34` ключи не нужны.
- **Telegram chat id канала** — задаётся в UI при создании конфига.

Не добавляйте в `.env` `APP__AutoMigrate`: compose задаёт его только для `migrate`, а
значение из `.env` через `env_file: ../.env` попадёт и в `api`, и тогда каждая реплика будет
сама лезть в миграции при старте.

### Почему `--env-file .env`

Каталог проекта compose — `deploy/`, поэтому compose подставляет `${POSTGRES_PASSWORD}`,
`${VENUS_IMAGE}`, `${API_PORT}` из значений по умолчанию, а не из вашего `.env` в корне.
Ключ `--env-file` это исправляет. Скрипты `deploy/*.sh|*.ps1` всегда передают его; при ручном
запуске тоже передавайте:

```bash
docker compose --env-file .env -f deploy/docker-compose.yml config   # проверить, что подставилось
```

## Установка

### Из опубликованного образа

```bash
./deploy/install.sh --tag 1.2.3                       # релиз
./deploy/install.sh --tag pr-42-abc1234                # сборка PR
./deploy/install.sh --image 'ghcr.io/rxdcodx/venus@sha256:<digest>'   # по дайджесту
```

`--tag` принимает только имя тега (`[A-Za-z0-9._-]+`), `--image` пишет ссылку в
`VENUS_IMAGE` дословно. `--no-pull` запрещает скачивание — используется то, что уже локально.

### Из исходников

Нужно для разработки, форка или архитектур без опубликованных образов.

```bash
./deploy/install.sh --local
```

`--local` пишет `VENUS_IMAGE=venus:local` в `.env`, собирает target `final` и `migrate`
через `docker compose build` (первая сборка скачивает npm и NuGet — несколько минут) и
запускает стек. Обычный `docker build .` тоже работает: `final` — последняя стадия
`Dockerfile`, поэтому она собирается по умолчанию.

Вручную то же самое:

```bash
docker compose --env-file .env -f deploy/docker-compose.yml build
docker compose --env-file .env -f deploy/docker-compose.yml up -d --no-build
```

## Теги образов

Публикуются в `ghcr.io/rxdcodx/venus` (анонимный pull, `linux/amd64`). Образы собирает CI.

| Источник | Какие теги | Для чего |
|---|---|---|
| релиз `vX.Y.Z` | `X.Y.Z`, `X.Y`, `X`, `sha-<sha7>`, `latest` | прод — фиксировать `X.Y.Z` |
| пре-релиз `vX.Y.Z-rc.1` | `X.Y.Z-rc.1`, `sha-<sha7>` | стейджинг; `latest` и `X`/`X.Y` не двигаются |
| pull request #N | `pr-N`, `pr-N-<sha7>` | тестирование PR — нестабильно, перезаписывается на каждом push |

- `latest` двигают только стабильные релизы: удобно, но не воспроизводимо — в продакшене
  фиксируйте версию или дайджест.
- `pr-*` — то, что нужно тестировщику: `./deploy/install.sh --tag pr-7` поднимает последнюю
  сборку PR #7, `--tag pr-7-abc1234` — конкретный коммит. Теги не удаляются автоматически и
  перезаписываются при новом push в PR, поэтому на прод их не ставят и для теста используют
  отдельную машину или отдельный проект compose.
- Публикация под гейтом: `pr-*` пушит workflow `ci.yml` только после зелёных джоб
  `backend` и `frontend`. PR, который ещё собирается (или упал), образа не имеет — сверьтесь
  со summary прогона workflow, там перечислены опубликованные теги и дайджест.
- Дайджест (для аудируемого деплоя):

  ```bash
  docker pull ghcr.io/rxdcodx/venus:1.2.3
  docker inspect --format '{{index .RepoDigests 0}}' ghcr.io/rxdcodx/venus:1.2.3
  # ghcr.io/rxdcodx/venus@sha256:...
  ```

Пока не опубликован ни один релиз, `--tag latest` даст `manifest unknown` — ставьте
`--local` или тег `pr-*`.

## Обновление и откат

```bash
./deploy/update.sh --tag 1.2.4                              # обновление (по умолчанию tag: latest)
./deploy/update.sh --image 'ghcr.io/rxdcodx/venus@sha256:<digest>'   # фиксация дайджеста
./deploy/update.sh --tag 1.2.3                              # откат на предыдущий тег
./deploy/update.sh --tag 1.2.4 --no-backup                  # без дампа перед обновлением
```

`update.sh`:

1. печатает заменяемый образ и делает дамп PostgreSQL в `backups/venus-<timestamp>.dump`
   (`pg_dump -Fc` внутри контейнера `postgres`, инструменты на хосте не нужны; если контейнер
   не поднят — откатывается на `scripts/backup.sh --local`);
2. записывает полную ссылку на образ в `VENUS_IMAGE` в `.env`;
3. `docker pull` + `docker compose up -d --no-build` (сначала отрабатывает `migrate`);
4. ждёт до 180 с `/health/live`;
5. при успехе дописывает `<время> <старый> -> <новый> OK` в `backups/deploy-history.log` и
   печатает команду отката; при ошибке печатает ту же команду отката и выходит с ненулевым
   кодом.

`--wait <секунды>` меняет таймаут ожидания здоровья.

> Миграции EF Core необратимы вниз. Откат образа **не** откатывает схему: если релиз
> применил разрушительную миграцию, нужен restore базы, а не откат образа. Перед обновлением
> делайте бэкап (скрипт делает это сам).

Проверка после обновления:

```bash
./deploy/status.sh
```

## Бэкап и восстановление

PostgreSQL наружу не опубликован, поэтому дамп делается внутри контейнера:

```bash
mkdir -p backups
docker compose --env-file .env -f deploy/docker-compose.yml exec -T postgres \
  sh -c 'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Fc' > "backups/venus-$(date +%F-%H%M).dump"
```

Восстановление (сначала остановить API, чтобы никто не писал):

```bash
docker compose --env-file .env -f deploy/docker-compose.yml stop api
docker compose --env-file .env -f deploy/docker-compose.yml exec -T postgres \
  sh -c 'pg_restore --clean --if-exists -U "$POSTGRES_USER" -d "$POSTGRES_DB"' \
  < backups/venus-2026-01-31-1200.dump
docker compose --env-file .env -f deploy/docker-compose.yml start api
```

PowerShell-вариант дампа:

```powershell
docker compose --env-file .env -f deploy/docker-compose.yml exec -T postgres `
  pg_dump -U autoposter -d autoposter -Fc -f /tmp/venus.dump
docker compose --env-file .env -f deploy/docker-compose.yml cp postgres:/tmp/venus.dump backups/
```

`deploy/backup.sh` / `backup.ps1` — для случая, когда PostgreSQL доступен напрямую
(bare-metal или опубликованный порт) и на хосте есть `pg_dump`:

```bash
PGPASSWORD='<POSTGRES_PASSWORD>' ./deploy/backup.sh localhost 5432 autoposter autoposter ./backups
```

```powershell
$env:PGPASSWORD = '<POSTGRES_PASSWORD>'; ./deploy/backup.ps1 -OutDir ./backups
```

Копируйте дампы с машины, регулярно проверяйте восстановление в отдельную базу, чистите
старые файлы. `backups/` держите вне репозитория или добавьте в `.gitignore` — в git он не
исключён.

## Проверки состояния

```bash
./deploy/status.sh                                    # ps, здоровье контейнеров, теги, оба health-эндпоинта
./deploy/status.sh --base-url https://venus.example.com
```

`status.sh` опрашивает `http://localhost:<API_PORT из .env>` (по умолчанию `8080`),
`--base-url` переопределяет адрес. Код 0 — только когда все контейнеры работают/здоровы,
`migrate` завершился с 0 и оба эндпоинта отвечают 200; годится для cron и мониторинга.
Голыми командами:

```bash
curl -f http://localhost:8080/health/live    # процесс жив (без проверок зависимостей)
curl -f http://localhost:8080/health/ready   # плюс проверка базы
docker compose --env-file .env -f deploy/docker-compose.yml ps
docker compose --env-file .env -f deploy/docker-compose.yml logs --tail 100 api
```

Если меняли `API_PORT`, подставьте его вместо `8080`.

## Первый вход и настройка приложения

1. Откройте `http://localhost:<API_PORT>` → страница логина.
2. Войдите логином/паролем из `ADMIN_BOOTSTRAP_USERNAME` / `ADMIN_BOOTSTRAP_PASSWORD`.
   Учтите: **смены пароля в UI нет**. Админ создаётся один раз на пустой таблице
   пользователей, поэтому пароль задаётся переменной до первого старта; чтобы сменить его
   позже, нужен доступ к базе (или пересоздание volume через `down -v` с потерей данных).
3. Подготовьте Telegram:
   - токен бота уже в `.env` (`TELEGRAM__BOTTOKEN`);
   - добавьте бота **администратором** в канал/группу, куда будут публикации;
   - chat id: публичный канал — `@channelusername`; приватный — числовой `-100...` (его
     показывает, например, пересылка сообщения в @userinfobot).
4. Раздел **Configs → New**: имя, `telegramChatId`, cron в формате Quartz (6 полей, с `?`,
   например `0 0 * ? * *` — раз в час), таймзона, теги, допустимые рейтинги, провайдеры.
   Проверка канала (`/api/v1/configs/{id}/validate`) работает для сохранённого конфига и
   ходит в Telegram от имени бота — если бота нет в канале, будет ошибка.
5. Включите конфиг (`enable`). Дальше публикации и очередь видны в **Dashboard / Queue /
   History**, ошибки — в **Errors**.

## Если что-то не работает

**`docker compose` не находит `../.env` / подставляются неверные значения.**
`api` и `migrate` используют `env_file: ../.env`, поэтому `.env` обязан лежать в корне
репозитория. Для подстановок (`VENUS_IMAGE`, `POSTGRES_*`, `API_PORT`) всегда передавайте
`--env-file .env`, как это делают скрипты:

```bash
docker compose --env-file .env -f deploy/docker-compose.yml config
```

**`install.sh` отказывается стартовать.** Он перечисляет ключи `.env`, которые пусты или
всё ещё `change_me`. Заполните и запустите снова. Это сделано намеренно: стенд с
шаблонными секретами — стенд, в который может войти кто угодно.

**`migrate` завершился с 134 и `InvalidOperationException: Failed to create bootstrap admin:
Passwords must have at least one digit ('0'-'9')`.** `ADMIN_BOOTSTRAP_PASSWORD` не проходит
политику Identity (минимум 8 символов, минимум одна цифра). Bootstrap выполняется на каждом
старте, пока таблица пользователей пуста, поэтому первый деплой падает сразу. Поставьте
подходящее значение (например `Your_own_passw0rd`) и поднимите стек:

```bash
docker compose --env-file .env -f deploy/docker-compose.yml up -d --no-build
```

`install.sh` предупреждает (но не блокирует) о негодном пароле — чтобы повторный запуск на
уже засеянной базе никогда не блокировался.

**`api` нездоров / перезапускается.** Сначала смотрите результат миграции:

```bash
docker compose --env-file .env -f deploy/docker-compose.yml ps -a
docker compose --env-file .env -f deploy/docker-compose.yml logs --tail 100 migrate
docker compose --env-file .env -f deploy/docker-compose.yml logs --tail 100 api
```

Типичные причины: неверный `DATABASE__CONNECTIONSTRING` (пароль не совпадает с
`POSTGRES_PASSWORD`), пароль админа не проходит политику, база ещё мигрирует (подождите и
запустите `./deploy/status.sh`).

**`migrate` завершился с ненулевым кодом.** Он падает на любой ошибке старта (плохая строка
подключения, нет креденшелов админа, недоступен postgres, таймаут 180 с — увеличьте
`MIGRATE_TIMEOUT_SECONDS`). `api` намеренно не стартует, пока `migrate` не завершится
успешно. Исправьте причину и повторите `up -d --no-build`.

**Изменили `POSTGRES_PASSWORD` после первого старта.** Volume хранит исходный пароль.
Либо верните прежнее значение в `.env` (и в `DATABASE__CONNECTIONSTRING`), либо смените пароль
в базе:

```bash
docker compose --env-file .env -f deploy/docker-compose.yml exec -T postgres \
  psql -U autoposter -d autoposter -c "ALTER ROLE autoposter WITH PASSWORD '<new>';"
```

Данные удаляются только осознанно: `docker compose ... down -v` стирает volume.

**Порт 8080 занят.** `up -d` сообщает `address already in use`. Поставьте в `.env`
`API_PORT=18080` и перезапустите `install.sh` — скрипты, их health-пробы и печатаемые ссылки
следуют за `API_PORT`. Не правьте `"${API_PORT:-8080}:8080"` в compose: правая часть
(порт контейнера) должна остаться `8080`.

**`docker pull ghcr.io/rxdcodx/venus:<tag>` → 403 / `denied`.** Анонимный pull работает,
только если пакет в GHCR публичный. Либо откройте пакет (GitHub → Packages → VENUS → Package
settings → Change visibility), либо авторизуйтесь (`docker login ghcr.io`) токеном с правом
`read:packages`. Если вместо 403 пришёл `manifest unknown` — тега не существует, проверьте
список релизов/PR.

**Образ не запускается на arm64.** Опубликованные образы `linux/amd64`. На arm64 собирайте из
исходников (`--local`) или запускайте с `DOCKER_DEFAULT_PLATFORM=linux/amd64` (эмуляция,
медленно).

**Windows: `exec /usr/local/bin/venus-migrate: no such file or directory` или
`bash: $'\r': command not found`.** Скрипты выкачались с CRLF. Защиты две: репозиторий
содержит `.gitattributes` (`* text=auto eol=lf`), и `Dockerfile` вырезает CR из
migrate-скрипта. В существующем клоне перевыкачайте файлы или переклонируйте с
`git config core.autocrlf input`. Проверить индекс: `git ls-files --eol deploy/*.sh`.

**Публикации в Telegram падают с ошибками Matoi.** Проверьте
`MATOI__BASEURL=http://matoi:3000` и что `MATOI__APIKEY` совпадает с ключом вашего Matoi;
смотрите `docker compose ... logs --tail 100 matoi` и `TELEGRAM__BOTTOKEN`. После правки
`.env` контейнер нужно пересоздать: `docker compose ... up -d --force-recreate api`.

**После входа в HTTPS-прокси сессия «не держится».** Cookie-аутентификация требует, чтобы
приложение видело HTTPS. Если за прокси не работает, попробуйте добавить в `.env`
`ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` и пересоздать `api` (по умолчанию не задано), и
проверьте, что прокси передаёт `X-Forwarded-Proto`.

## Прод и тест: чем отличаются

- Локальный стенд по умолчанию работает по **HTTP**: для тестирования этого достаточно, для
  продакшена нужен reverse proxy с TLS (пример nginx — в английском README, раздел
  «Reverse proxy and HTTPS»).
- Наружу публикуется только `API_PORT`; `postgres`, `redis`, `matoi` — внутренние.
- `matoi` по умолчанию на теге `latest`; в продакшене фиксируйте `MATOI_TAG`.

Чек-лист безопасности (кратко): смените все значения **[REQUIRED]**; фиксируйте
`VENUS_IMAGE`/`MATOI_TAG` (версия или дайджест, не `latest`/`pr-*`); не публикуйте
PostgreSQL/Redis/Matoi; поставьте HTTPS и фаервол (22/80/443), а `API_PORT` привязать к
`127.0.0.1`, если прокси на той же машине; `.env` — режим `600`, вне git и вне
незашифрованных бэкапов; делайте бэкапы перед обновлением и проверяйте восстановление.

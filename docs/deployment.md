# Deployment

This guide covers deploying Venera (ASP.NET Core API + React SPA) with Docker Compose, and notes for manual deployment.

## Architecture

- **api** — .NET 10 ASP.NET Core app. Serves the API (`/api/*`), health endpoints, and the built frontend from `wwwroot`.
- **postgres** — PostgreSQL 17, primary data store.
- **redis** — Redis 7, used by Quartz/distributed coordination and caching.
- **matoi** — [Matoi](https://github.com/sinkaroid/matoi) service for Booru provider access.
- **migrate** — helper service built from the Dockerfile `migrate` target (currently runs the API with `APP__AutoMigrate=true`). In production, prefer an explicit migration step/bundle and run a single API instance.

The Docker image builds the frontend (`web/`) and copies `dist` into the API `wwwroot`, so a single API container serves both UI and API.

## Prerequisites

- Docker Engine + Docker Compose v2
- A Telegram bot token (from [@BotFather](https://t.me/BotFather))
- Matoi reachable/configured for the Booru providers you need
- A public HTTPS endpoint/domain is recommended for production (cookies/auth)

## 1. Prepare configuration

```bash
cp .env.example .env
```

Edit `.env`. At minimum set:

| Variable | Required | Description |
|---|---:|---|
| `POSTGRES_PASSWORD` | yes | PostgreSQL password. Also update `DATABASE__CONNECTIONSTRING` if you change it. |
| `DATABASE__CONNECTIONSTRING` | yes | Npgsql connection string. In Docker Compose use `Host=postgres;...`. |
| `REDIS__CONNECTION` | yes | Redis connection. In Docker Compose: `redis:6379`. |
| `MATOI__BASEURL` | yes | Matoi base URL. In Docker Compose: `http://matoi:3000`. |
| `MATOI__APIKEY` | if needed | Matoi API key, if your Matoi instance requires it. |
| `TELEGRAM__BOTTOKEN` | yes | Telegram bot token. |
| `TELEGRAM__MINSENDINTERVALSECONDS` | recommended | Minimum interval between Telegram sends (default 3). |
| `APP__DEFAULTTIMEZONE` | recommended | Default timezone, e.g. `Asia/Almaty`. |
| `APP__INSTANCE_ID` | recommended | Stable instance id for clustered/multi-instance setups. |
| `ADMIN_BOOTSTRAP_USERNAME` | yes on first run | Bootstrap admin username. Used only when the user table is empty. |
| `ADMIN_BOOTSTRAP_PASSWORD` | yes on first run | Bootstrap admin password. Change after first login. |
| `QUARTZ__ISCLUSTERED` | depends | `true` for multi-instance/shared DB; `false` for single instance. |

> Do not commit `.env`. Keep secrets in a secret manager or host environment for production.

## 2. Deploy with Docker Compose

From the repository root:

```bash
docker compose -f deploy/docker-compose.yml up -d --build
```

This starts `postgres`, `redis`, `matoi`, `migrate`, and `api`.

> Note: the current `migrate` service uses the API image with `APP__AutoMigrate=true` and may keep running as a second API container. For a clean production setup, run migrations explicitly (see below) and start only the required services, e.g. `docker compose -f deploy/docker-compose.yml up -d --build postgres redis matoi api`.

Check status:

```bash
docker compose -f deploy/docker-compose.yml ps
docker compose -f deploy/docker-compose.yml logs -f api
```

Health checks:

```bash
curl -f http://localhost:8080/health/live
curl -f http://localhost:8080/health/ready
```

Open the UI at `http://localhost:8080`.

### Migrations

The compose stack includes a `migrate` service. The current Dockerfile `migrate` target runs the API with `APP__AutoMigrate=true`, which applies EF Core migrations on startup (and falls back to `EnsureCreated` only for quick dev startup when migrations are unavailable/fail as coded).

For production-stable releases, prefer an explicit migration step before rolling out new app instances:

```bash
# apply migrations from source
dotnet ef database update \
  --project src/Venera.Infrastructure \
  --startup-project src/Venera.Api

# or build a migration bundle
dotnet ef migrations bundle \
  --project src/Venera.Infrastructure \
  --startup-project src/Venera.Api \
  -o efbundle
./efbundle --connection "Host=...;Database=...;Username=...;Password=..."
```

If you use the built-in auto-migrate path, ensure only one instance performs migrations during rollout.

## 3. Reverse proxy / HTTPS

Put the API behind a reverse proxy (Nginx, Caddy, Traefik, Cloudflare Tunnel, etc.) and terminate TLS there.

Example Nginx location:

```nginx
server {
    listen 443 ssl http2;
    server_name venera.example.com;

    # ssl_certificate / ssl_certificate_key ...

    location / {
        proxy_pass http://127.0.0.1:8080;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header X-Forwarded-Host $host;
    }
}
```

Notes:
- The app uses cookie auth + antiforgery; serve it over HTTPS in production.
- If running behind a proxy, ensure forwarded headers are configured/trusted appropriately in your hosting environment.
- Keep `/health/live` and `/health/ready` available for probes.

## 4. Manual / bare-metal deployment

### Build

```bash
# Backend + frontend publish
dotnet publish src/Venera.Api/Venera.Api.csproj -c Release -o ./publish/api

cd web
npm ci
npm run build
# copy web/dist contents into publish/api/wwwroot if not using Dockerfile build
```

Or use the helper script:

```bash
./scripts/publish.sh
```

### Run

Provide environment variables (or `appsettings.Production.json` / host config), then run:

```bash
ASPNETCORE_URLS=http://+:8080 \
DATABASE__CONNECTIONSTRING="Host=...;Database=autoposter;Username=...;Password=..." \
REDIS__CONNECTION="..." \
MATOI__BASEURL="..." \
TELEGRAM__BOTTOKEN="..." \
dotnet Venera.Api.dll
```

Run under a process manager (systemd, Windows Service, IIS hosting model if adapted, etc.).

## 5. Updating

```bash
git pull
docker compose -f deploy/docker-compose.yml up -d --build
```

Before updating production:
- back up PostgreSQL;
- review migration changes;
- check release notes/commits for breaking config changes.

## 6. Backup and restore

### PostgreSQL backup

```bash
docker compose -f deploy/docker-compose.yml exec -T postgres \
  pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Fc > backup.dump
```

Or use `./scripts/backup.sh`.

### Restore

```bash
docker compose -f deploy/docker-compose.yml exec -T postgres \
  pg_restore -U "$POSTGRES_USER" -d "$POSTGRES_DB" --clean --if-exists < backup.dump
```

Validate restore on a scratch environment before relying on it. Redis data and Quartz `qrtz_` tables are generally recoverable/rebuildable depending on state; PostgreSQL is the source of truth for app data.

## 7. Operational checks

- Liveness: `GET /health/live`
- Readiness: `GET /health/ready`
- Logs: `docker compose -f deploy/docker-compose.yml logs -f api`
- Matoi connectivity: confirm `MATOI__BASEURL` and provider credentials.

Common issues:
- **`DELIVERY_UNKNOWN`** — requires manual resolution; no automatic retry.
- **Telegram 429** — bot respects `retry_after`; backoff may persist in `send_window`.
- **Matoi 404 on posts endpoint** — can mean empty results, not Matoi outage.
- **Auth/cookies behind proxy** — ensure HTTPS and forwarded headers are correct.

## 8. Security checklist

- Change `ADMIN_BOOTSTRAP_PASSWORD` immediately after first login.
- Use strong, unique `POSTGRES_PASSWORD`.
- Keep `.env` and tokens out of git.
- Expose only the reverse proxy publicly; keep Postgres/Redis internal.
- Pin image versions/tags for production (especially Matoi).
- Restrict Telegram bot/token access and rotate secrets if leaked.

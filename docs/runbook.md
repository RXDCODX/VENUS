# Runbook

## Local development

1. Copy `.env.example` to `.env` and set `TELEGRAM__BOTTOKEN`, `MATOI__*`, and bootstrap admin credentials.
2. Start infrastructure: `docker compose -f deploy/docker-compose.yml up -d postgres redis` (and `matoi` when configured).
3. Run API: `dotnet run --project src/BooruAutoposter.Api` (dev uses `EnsureCreated` until migrations are applied explicitly).
4. Run web: `cd web && npm install && npm run dev` (Vite proxies `/api` to API in dev config).

## Database migrations

- Add migration: `dotnet ef migrations add <Name> --project src/BooruAutoposter.Infrastructure --startup-project src/BooruAutoposter.Api --output-dir Data/Migrations`
- Apply: `dotnet ef database update --project src/BooruAutoposter.Infrastructure --startup-project src/BooruAutoposter.Api`
- Bundle: `dotnet ef migrations bundle --project src/BooruAutoposter.Infrastructure --startup-project src/BooruAutoposter.Api -o efbundle`

The initial migration includes Quartz.NET ADO JobStore PostgreSQL schema (v3.14).

## Docker compose

`docker compose -f deploy/docker-compose.yml up --build` brings up migrate/api/postgres/redis/matoi. Pin Matoi image and configure provider credentials for production.

## Backup / restore

- Backup: `pg_dump -h <host> -U <user> -d autoposter -Fc -f backup.dump`
- Restore test: restore to a scratch database and verify app starts and queue/history are readable.
- Redis and QRTZ_ tables are recoverable (QRTZ_ can be resynced from configs; Redis is cache/advisory).

## Troubleshooting

- Check `/health/live` and `/health/ready`.
- `DELIVERY_UNKNOWN` publications require manual resolution in UI/API (no automatic retry).
- Telegram 429: respect `retry_after`; `send_window` persists backoff across restarts.
- Matoi 404 from posts endpoint means empty results, not service failure.

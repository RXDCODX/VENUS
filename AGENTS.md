# AGENTS.md

## Project

Booru Autoposter: .NET 10 ASP.NET Core API + React 19/Vite SPA that posts Booru content to Telegram via Matoi. Backend projects live under `src/`; top-level `BooruAutoposter.*` dirs are stale `dotnet new webapi` scaffold (weatherforecast) and are NOT in the solution — ignore them.

## Layout

- `src/BooruAutoposter.{Domain,Common,Application,Infrastructure,Api}` — layered backend; `Api` is entrypoint.
- `tests/BooruAutoposter.{UnitTests,IntegrationTests}` — xunit; currently no test sources.
- `web/` — Vite/React frontend. `web/src/api/generated/` is gitignored.
- `deploy/docker-compose.yml` — postgres, redis, matoi, api, migrate.
- `scripts/` — dev/ops helpers (`.sh` + `.ps1`), run from repo root; paths resolve automatically.

## Commands

Backend:
- Restore: `dotnet restore BooruAutoposter.slnx`
- Build: `dotnet build BooruAutoposter.slnx` (or `./scripts/build.sh`)
- Run API: `./scripts/run-api.sh` (loads `.env`; Debug) or `dotnet run --project src/BooruAutoposter.Api`
- Format: `dotnet format BooruAutoposter.slnx` / `--verify-no-changes` (or `./scripts/lint.sh`)

Frontend (in `web/`):
- Install: `npm ci` (or `npm install`)
- Dev: `npm run dev` (port 5173; proxies `/api`, `/health` to `localhost:8080`)
- Lint: `npm run lint` (oxlint)
- Build/typecheck: `npm run build` (`tsc -b && vite build`)
- No `test` script in `package.json` (CI treats it as optional).

Tests:
- All: `./scripts/test.sh` (`--unit-only`, `--integration-only`, `--frontend-only`, `--filter <expr>`, `--start-infra`, `--coverage`)
- Single unit test: `dotnet test tests/BooruAutoposter.UnitTests/BooruAutoposter.UnitTests.csproj --filter "FullyQualifiedName~MyTest"`
- Integration tests need Postgres + Redis: `./scripts/test.sh --integration-only --start-infra`, or set `DATABASE__CONNECTIONSTRING=Host=localhost;Database=autoposter_test;Username=autoposter;Password=autoposter` and `REDIS__CONNECTION=localhost:6379`.

Migrations:
- Script: `./scripts/migrate.sh --action add --name X` (`update`/`bundle`/`remove`/`script`)
- Direct: `dotnet ef migrations add X --project src/BooruAutoposter.Infrastructure --startup-project src/BooruAutoposter.Api --output-dir Data/Migrations`; `dotnet ef database update ...`
- Requires the `dotnet-ef` global tool. `DesignTimeDbContextFactory` reads `DATABASE__CONNECTIONSTRING` or defaults to localhost.

Infra:
- `./scripts/infra-up.sh` (postgres + redis; `--all` adds matoi; `--build`)
- Compose directly: `docker compose -f deploy/docker-compose.yml up -d postgres redis`

## Conventions and gotchas

- `.cs` files must use CRLF line endings (`.editorconfig`); other files LF. `dotnet format` enforces this.
- `.env` is not auto-loaded by ASP.NET Core. Scripts source it; Docker uses `env_file`. Plain `dotnet run` uses `appsettings.json` defaults (localhost).
- `.env` defaults `DATABASE__CONNECTIONSTRING` to `Host=postgres` (Docker service name). For local runs via `run-api.sh`, override to `localhost` or run the API in Docker.
- `global.json` pins SDK 10.0.0 with `rollForward: latestMajor`; the installed 11 SDK builds fine. Install .NET 10 SDK if rollForward is disabled.
- Migrations run on startup in Development, or when `APP__AutoMigrate=true` (fallback `EnsureCreated`). Quartz `qrtz_` tables are created from an embedded SQL resource if missing.
- Bootstrap admin is created when the user table is empty: uses `ADMIN_BOOTSTRAP_USERNAME`/`PASSWORD`, or `admin`/`Admin123!` in non-production if unset. Production requires both.
- Cookie auth + antiforgery: frontend must call `/api/v1/auth/xsrf` and send `X-XSRF-TOKEN` (handled by `web/src/api/client.ts`).
- Health endpoints: `/health/live`, `/health/ready`.
- Quartz runs clustered when `QUARTZ__ISCLUSTERED=true` (`.env`) vs single-node in `appsettings.json`. Use clustered only for multi-instance.
- CI lint/test steps are non-blocking (`|| true`); a clean local `dotnet format --verify-no-changes` is NOT currently achieved (pre-existing line-ending/import issues).
- Frontend has no test script; do not expect `npm test` to exist.
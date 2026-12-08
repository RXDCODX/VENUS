# VENUS (Booru → Telegram)

Service for automated image posting from Booru sites to Telegram channels via [Matoi](https://github.com/sinkaroid/matoi).

- **Backend:** .NET 10, ASP.NET Core, EF Core, PostgreSQL, Quartz.NET, Redis
- **Frontend:** React 19, TypeScript, Vite, TanStack Query
- **Plan:** see [docs/plans/autoposting-booru-telegram-csharp-react.md](docs/plans/autoposting-booru-telegram-csharp-react.md)
- **Docs:** see [docs/README.md](docs/README.md) for the documentation index and [.qa/test-plan.md](.qa/test-plan.md) for the test plan
- **Agent rules:** see [AGENTS.md](AGENTS.md) for commands, layout, invariants and the pre-push gate

## Quick start (dev)

```bash
# 1. Infrastructure
docker compose -f deploy/docker-compose.yml up -d postgres redis

# 2. API (migrations run on startup in dev)
dotnet run --project src/VENUS.Api

# 3. Web
cd web
npm install
npm run dev
```

Copy `.env.example` to `.env` and fill required values (Telegram token, Matoi, admin bootstrap).

## Deployment

See [deploy/README.md](deploy/README.md) for the self-contained deployment kit (compose stack, published `ghcr.io/rxdcodx/venus` images, install/update/status scripts, HTTPS and backups).

See [docs/deployment.md](docs/deployment.md) for Docker Compose deployment, manual/bare-metal setup, migrations, reverse proxy/HTTPS, backups, and operational checks.

## Status

Implementation in progress following the staged plan.

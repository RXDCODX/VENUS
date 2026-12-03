# Booru Autoposter (Booru → Telegram)

Service for automated image posting from Booru sites to Telegram channels via [Matoi](https://github.com/sinkaroid/matoi).

- **Backend:** .NET 10, ASP.NET Core, EF Core, PostgreSQL, Quartz.NET, Redis
- **Frontend:** React 19, TypeScript, Vite, TanStack Query
- **Plan:** see `plan-autoposting-booru-telegram-csharp-react.md`

## Quick start (dev)

```bash
# 1. Infrastructure
docker compose -f deploy/docker-compose.yml up -d postgres redis

# 2. API (migrations run on startup in dev)
dotnet run --project src/BooruAutoposter.Api

# 3. Web
cd web
npm install
npm run dev
```

Copy `.env.example` to `.env` and fill required values (Telegram token, Matoi, admin bootstrap).

## Status

Implementation in progress following the staged plan.

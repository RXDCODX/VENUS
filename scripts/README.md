# Scripts

Helper scripts for development, testing, building, publishing and operations.

Both PowerShell (`.ps1`) and Bash (`.sh`) variants are provided.

## Quick start

```powershell
.\scripts\setup.ps1
.\scripts\infra-up.ps1
.\scripts\run.ps1
```

```bash
./scripts/setup.sh
./scripts/infra-up.sh
./scripts/run.sh
```

## Available scripts

- `setup` — check tools, create `.env`, restore deps.
- `infra-up` / `infra-down` — start/stop postgres, redis (and more).
- `run-api` / `run-web` / `run` — run API, Vite, or both.
- `build` — build backend and/or frontend.
- `test` — run unit/integration/frontend tests.
- `publish` — publish artifacts and optionally Docker image.
- `migrate` — EF Core migrations (add/update/bundle/remove/script).
- `lint` — format/lint backend and frontend.
- `clean` — remove build artifacts.
- `backup` — pg_dump backup.
- `health` — check API health endpoints.

Use `-h`/`--help` is not implemented; open the script to see parameters.
Run each script from the repository root or anywhere; paths are resolved automatically.

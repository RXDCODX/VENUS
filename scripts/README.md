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
- `lint` — format/lint backend and frontend (`--fix`/`-Fix` fixes).
- `verify` — pre-push gate: restore, format check (non-blocking), Release build, tests, frontend build.
- `pr` — check branch/worktree, push the branch and open a PR into `master` via `gh`.
- `clean` — remove build artifacts.
- `backup` — pg_dump backup.
- `health` — check API health endpoints.

Most scripts do not implement `-h`/`--help`; open the script (or its comment-based
help) to see parameters. `verify.sh` and `pr.sh` also accept `--help`.
Run each script from the repository root or anywhere; paths are resolved automatically.

## verify

Runs in order: `dotnet restore VENUS.slnx` → `dotnet format --verify-no-changes`
→ Release build → tests → frontend build. Blocking steps stop the gate at the
first failure; the summary lists every step as `ok` / `warn` / `skip` / `fail`.

- Format check **does not block** by default (inherited formatting debt:
  using order, IDE0005, whitespace). Fix with `./scripts/lint.sh --fix`
  (`.\scripts\lint.ps1 -Fix`); `--strict` / `-Strict` makes it blocking.
- Tests default to unit + integration. There is no frontend test script in
  `web/package.json`, so frontend tests are never run. `--unit-only` /
  `-UnitOnly` runs unit tests only; `--no-tests` / `-NoTests` skips them.
- Frontend build runs only if `web/node_modules` exists; otherwise the step is
  skipped with a hint to run `./scripts/setup.sh`. `--no-frontend` /
  `-NoFrontend` disables it entirely.

```bash
./scripts/verify.sh
./scripts/verify.sh --strict
./scripts/verify.sh --unit-only --no-frontend
```

```powershell
.\scripts\verify.ps1
.\scripts\verify.ps1 -Strict
.\scripts\verify.ps1 -UnitOnly -NoFrontend
```

## pr

Refuses to run on `master` or `orch/*/integration`, and refuses a dirty
worktree. Then pushes the current branch with `git push -u origin <branch>` and
opens a PR with `gh pr create --base master`.

The PR body uses the template **Что / Зачем / Как / Проверка / Миграция и
откат**; the «Проверка» section contains the line
`локально: ./scripts/verify.sh — <впишите результат>`, so the actual local result
must be filled in by hand (the script does not invent it).

- `--title` / `-Title` — required PR title (conventional-commit style).
- `--draft` / `-Draft` — create a draft PR.
- `--dry-run` / `-DryRun` — print the exact commands and body, push nothing.

```bash
./scripts/pr.sh --title "feat: validate uploads" --dry-run
./scripts/pr.sh --title "feat: validate uploads"
```

```powershell
.\scripts\pr.ps1 -Title "feat: validate uploads" -DryRun
.\scripts\pr.ps1 -Title "feat: validate uploads"
```

## Before pushing

```bash
./scripts/setup.sh          # once: tools, .env, dependencies
./scripts/lint.sh --fix     # fix formatting/lint locally
./scripts/verify.sh         # gate: restore, format, build, tests, frontend
./scripts/pr.sh --title "feat: ..."   # push branch + open PR into master
```

PowerShell equivalents (`setup.ps1`, `lint.ps1 -Fix`, `verify.ps1`, `pr.ps1
-Title ...`) do the same.

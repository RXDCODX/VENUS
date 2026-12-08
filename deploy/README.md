# Deploying VENUS

This directory is a self-contained deployment kit: one compose file, one env template, and
four pairs of helper scripts. It takes a fresh machine with Docker to a running VENUS
either from the published image (`ghcr.io/rxdcodx/venus`) or from source.

- `deploy/docker-compose.yml` — the stack (api, migrate, postgres, redis, matoi)
- `.env.example` — configuration template, copied to `.env` at the repository root
- `deploy/install.sh` / `install.ps1` — first install (pull or build, start, wait for health)
- `deploy/update.sh` / `update.ps1` — update to another tag (backup, pull, recreate, verify)
- `deploy/status.sh` / `status.ps1` — status + health probes, non-zero exit when unhealthy
- `deploy/backup.sh` / `backup.ps1` — `pg_dump` against a directly reachable PostgreSQL

All script commands in this guide assume the repository root as the working directory.

> Русская версия этого гайда (акцент на «поднять стенд и тестировать»):
> [README.ru.md](README.ru.md).

## What gets deployed

```
                    :${API_PORT:-8080} -> 8080 (the only published port)
                            |
  browser / proxy  -----> [ api ]  .NET 10 ASP.NET Core + React SPA in wwwroot
                            |  \__ /health/live, /health/ready
                            |
              +-------------+--------------+
              |                            |
        [ postgres:17 ]              [ redis:7 ]
              ^                            ^
              |                            |
        [ migrate ]                  [ matoi:3000 ]
```

| Service | Image | Role | Published port |
|---|---|---|---|
| `api` | `${VENUS_IMAGE}` (built `final` target) | ASP.NET Core API + built SPA, Quartz scheduler, health endpoints | `API_PORT` (default `8080`) |
| `migrate` | same image | one-shot: applies EF Core migrations + bootstrap admin, then exits 0 | none |
| `postgres` | `postgres:17-alpine` | primary data store | none (internal only) |
| `redis` | `redis:7-alpine` | Quartz coordination / cache | none (internal only) |
| `matoi` | `ghcr.io/sinkaroid/matoi:${MATOI_TAG:-latest}` | Booru provider gateway used for uploads | none (internal only) |

### How migrations actually run

`api` waits for `migrate` to complete successfully (`depends_on: condition:
service_completed_successfully`), so a fresh database is migrated before the app serves
traffic. The one-shot behaviour is **not** the `migrate` build target — it comes from the
compose override `entrypoint: ["/usr/local/bin/venus-migrate"]`, which the image ships in
the shared runtime stage. That gate boots the normal entrypoint, waits for `/health/live`
(startup initialization — migrations, Quartz schema, bootstrap admin — runs *before*
Kestrel starts listening), then stops the app and exits 0; a non-zero exit means startup
failed and `api` is deliberately not started.

- `MIGRATE_TIMEOUT_SECONDS` (default `180`) bounds that wait — raise it for very slow disks
  or a huge migration backlog.
- `api` would also migrate on its own: `appsettings.json` sets `APP:AutoMigrate=true`. Keep
  the ordering anyway so only one container migrates at a time, and never set
  `APP__AutoMigrate` in `.env` (see "Configuration reference").

State lives in the named volumes `venus_postgres_data` and `venus_redis_data` (compose
project name `venus`); removing containers does not remove data.

## Prerequisites

- **Docker Engine 24+** with the **Compose v2** plugin (`docker compose version`), or
  Docker Desktop for Windows/macOS. Rootless Docker works.
- **~2 GB RAM** and **~2 GB free disk** for the images (plus database growth).
- **A Telegram bot token** from [@BotFather](https://t.me/BotFather).
- **Matoi** credentials/API key for the providers you use (the bundled `matoi` container is
  a plain instance — configure providers in your own Matoi if you need non-default ones).
- **A domain name** if you want HTTPS (strongly recommended for production: the app uses
  cookie authentication).
- **`linux/amd64`** — published images are amd64 only. On arm64 hosts (Apple silicon,
  Ampere VPS) either build from source (`venus:local`) or run the published image under
  emulation.

## Quickstart (5 minutes, published image)

```bash
git clone https://github.com/RXDCODX/VENUS.git
cd VENUS

cp .env.example .env
# edit .env and set the values marked [REQUIRED]:
#   TELEGRAM__BOTTOKEN, MATOI__APIKEY, POSTGRES_PASSWORD,
#   DATABASE__CONNECTIONSTRING (same password), ADMIN_BOOTSTRAP_PASSWORD
# ADMIN_BOOTSTRAP_PASSWORD needs >= 8 characters and at least one digit
# (the app rejects anything else on first start).
${EDITOR:-vi} .env

chmod +x deploy/*.sh          # only needed if the executable bit was lost (zip download)
./deploy/install.sh --tag latest
```

`install.sh` checks Docker, creates `.env` if missing, refuses to continue while a
`change_me` placeholder is still present, pulls
`ghcr.io/rxdcodx/venus:latest`, starts the stack, and waits (up to 180 s) for
`http://localhost:<API_PORT>/health/live` (`API_PORT` from `.env`, default `8080`). It
finishes with:

```
OK: VENUS is running with image ghcr.io/rxdcodx/venus:latest
  Open:     http://localhost:8080
```

Open `http://<host>:<API_PORT>` (default <http://localhost:8080>; if 8080 is taken on the
host, set `API_PORT=18080` in `.env` before installing and use
`http://<host>:18080`) and log in with `ADMIN_BOOTSTRAP_USERNAME` /
`ADMIN_BOOTSTRAP_PASSWORD` from `.env`, then change that password in the UI.

Pin a release instead of `latest` for anything long-lived:

```bash
./deploy/install.sh --tag 1.2.3
```

Windows (PowerShell):

```powershell
git clone https://github.com/RXDCODX/VENUS.git
cd VENUS
Copy-Item .env.example .env
notepad .env                                   # set the [REQUIRED] values
./deploy/install.ps1 -Tag latest
```

## Build from source instead

Use this for development, for a fork, or on an architecture without published images.
`VENUS_IMAGE=venus:local` is the default in `.env.example`, so no tag is needed:

```bash
cp .env.example .env
${EDITOR:-vi} .env
./deploy/install.sh --local
```

`--local` writes `VENUS_IMAGE=venus:local` into `.env`, builds the `final` and `migrate`
targets with `docker compose build` (first build downloads npm and NuGet packages, allow a
few minutes) and starts the stack. A plain `docker build .` also works: `final` is the last
stage in the `Dockerfile`, so it is the default target — the auto-migrating `migrate` stage
is never what an unqualified build produces.

Manual equivalent of what the scripts do:

```bash
docker compose --env-file .env -f deploy/docker-compose.yml build
docker compose --env-file .env -f deploy/docker-compose.yml up -d --no-build
```

> `--env-file .env` matters: the compose project directory is `deploy/`, so compose would
> otherwise interpolate `POSTGRES_PASSWORD`/`VENUS_IMAGE` from defaults instead of your
> `.env` at the repository root. The helper scripts always pass it.

## Image tags

Published to `ghcr.io/rxdcodx/venus` (anonymous pull, `linux/amd64`). The images are built
and pushed by CI on release/PR events; until the first release has been published, install
from source (`./deploy/install.sh --local`).

| Source | Tags produced | Use for |
|---|---|---|
| release `vX.Y.Z` | `X.Y.Z`, `X.Y`, `X`, `sha-<sha7>`, `latest` | production — pin `X.Y.Z` |
| pre-release `vX.Y.Z-rc.1` | `X.Y.Z-rc.1`, `sha-<sha7>` only | staging; no `latest`, and no `X`/`X.Y` (those stay on the last stable release) |
| pull request #N | `pr-N`, `pr-N-<sha7>` | testing a PR — unstable, overwritten on every push |

- `latest` is moved only by stable releases. It is convenient, but not reproducible —
  pin a version or a digest in production.
- `X.Y` and `X` are floating aliases for the newest stable patch of a series; `sha-<sha7>`
  pins the exact commit.
- Digest form (what you want for an auditable deployment):

  ```bash
  docker pull ghcr.io/rxdcodx/venus:1.2.3
  docker inspect --format '{{index .RepoDigests 0}}' ghcr.io/rxdcodx/venus:1.2.3
  # ghcr.io/rxdcodx/venus@sha256:...
  ```

  then deploy the digest itself (both scripts accept a full reference via `--image`, so the
  rollback command keeps working):

  ```bash
  ./deploy/install.sh --image 'ghcr.io/rxdcodx/venus@sha256:<digest>'
  ./deploy/update.sh  --image 'ghcr.io/rxdcodx/venus@sha256:<digest>'
  ```

  `--tag <tag>` is only for tag names (validated against `[A-Za-z0-9._-]+`); `--image`
  writes whatever reference you give verbatim into `VENUS_IMAGE`.

### Testing a pull request build

```bash
./deploy/install.sh --tag pr-42              # latest build of PR #42
./deploy/install.sh --tag pr-42-abc1234      # exact commit of PR #42
```

PR images are unversioned: `pr-N` is overwritten on every push to the pull request, and
neither tag is deleted automatically — they stay in the registry until someone removes
them manually. Never point a production instance at a `pr-*` tag — use a separate host or a
separate compose project for the test, and go back with `./deploy/update.sh --tag <release>`
afterwards.

Publishing is gated: the `pr-*` tags are pushed by the `ci.yml` workflow only after the
`backend` and `frontend` jobs are green, so a pull request that is still running (or failing)
legitimately has no image yet — check the workflow run summary, which lists the published
tags and digest (there is no PR comment any more).

## Updating and rolling back

```bash
./deploy/update.sh --tag 1.2.4        # update to a release tag (default tag: latest)
./deploy/update.sh --image 'ghcr.io/rxdcodx/venus@sha256:<digest>'   # pin a digest
./deploy/update.sh --tag 1.2.3        # roll the image back to a previous tag
./deploy/update.sh --tag 1.2.4 --no-backup   # skip the pre-update dump
```

`update.sh`:

1. prints the image it is replacing and dumps PostgreSQL to `backups/venus-<timestamp>.dump`
   (`pg_dump -Fc`, executed inside the `postgres` container — no host tooling needed; if the
   container is down it falls back to `scripts/backup.sh --local`);
2. writes the full image reference into `VENUS_IMAGE` in `.env`;
3. `docker pull` + `docker compose up -d --no-build` (the `migrate` service runs first);
4. waits up to 180 s for `/health/live`;
5. on success appends `<time> <old> -> <new> OK` to `backups/deploy-history.log` and prints
   the rollback command; on failure prints the same rollback command and exits non-zero.

`--wait <seconds>` changes the health timeout. Every rollback hint is printed as the full
previous reference, so digest deployments roll back correctly too:

```bash
./deploy/update.sh --image 'ghcr.io/rxdcodx/venus@sha256:<previous-digest>' --no-backup
```

> EF Core migrations are forward-only. Rolling the image back does **not** revert the
> schema; a release that migrated destructively needs a database restore (below), not an
> image rollback. Back up before every update (the script does it for you).

Verify a deployment:

```bash
./deploy/status.sh
```

## Database backup and restore

The compose stack does not publish PostgreSQL, so backups run inside the container:

```bash
mkdir -p backups
docker compose --env-file .env -f deploy/docker-compose.yml exec -T postgres \
  sh -c 'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Fc' > "backups/venus-$(date +%F-%H%M).dump"
```

Restore (stop the API first so nothing writes during the restore):

```bash
docker compose --env-file .env -f deploy/docker-compose.yml stop api
docker compose --env-file .env -f deploy/docker-compose.yml exec -T postgres \
  sh -c 'pg_restore --clean --if-exists -U "$POSTGRES_USER" -d "$POSTGRES_DB"' \
  < backups/venus-2026-01-31-1200.dump
docker compose --env-file .env -f deploy/docker-compose.yml start api
```

Windows PowerShell equivalent for the dump:

```powershell
docker compose --env-file .env -f deploy/docker-compose.yml exec -T postgres `
  pg_dump -U autoposter -d autoposter -Fc -f /tmp/venus.dump
docker compose --env-file .env -f deploy/docker-compose.yml cp postgres:/tmp/venus.dump backups/
```

`deploy/backup.sh` and `deploy/backup.ps1` are for the case where PostgreSQL *is* reachable
directly (bare-metal install, or a published port) and you have `pg_dump` on the host:

```bash
PGPASSWORD='<POSTGRES_PASSWORD>' ./deploy/backup.sh localhost 5432 autoposter autoposter ./backups
```

```powershell
$env:PGPASSWORD = '<POSTGRES_PASSWORD>'; ./deploy/backup.ps1 -OutDir ./backups
```

Copy dumps off the host, test a restore into a scratch database regularly, and prune old
files. `backups/` is not tracked by git — keep it off the repository or add it to
`.gitignore`.

## Reverse proxy and HTTPS

Only `API_PORT` (default `8080`) is published on the host; the container always listens on
`8080`. Put nginx (or Caddy/Traefik) in front of `127.0.0.1:<API_PORT>` and terminate TLS
there. Example nginx site for `venus.example.com` (untested here — adapt paths, and point
`proxy_pass` at your `API_PORT`):

```nginx
server {
  listen 80;
  server_name venus.example.com;
  return 301 https://$host$request_uri;
}

server {
  listen 443 ssl;
  http2 on;
  server_name venus.example.com;

  ssl_certificate     /etc/letsencrypt/live/venus.example.com/fullchain.pem;
  ssl_certificate_key /etc/letsencrypt/live/venus.example.com/privkey.pem;

  client_max_body_size 25m;          # media uploads (MEDIA__MAXBYTES defaults to 10 MB)

  location / {
    proxy_pass         http://127.0.0.1:8080;   # = 127.0.0.1:<API_PORT>
    proxy_http_version 1.1;
    proxy_set_header   Host              $host;
    proxy_set_header   X-Real-IP         $remote_addr;
    proxy_set_header   X-Forwarded-For   $proxy_add_x_forwarded_for;
    proxy_set_header   X-Forwarded-Proto $scheme;
    proxy_read_timeout 120s;
  }
}
```

Get the certificate, e.g. `sudo certbot --nginx -d venus.example.com`, then check
`https://venus.example.com/health/live`. Firewall rules: allow `22`, `80`, `443`; block
`API_PORT` from the internet (bind it to localhost if the proxy runs on the same host —
change `"${API_PORT:-8080}:8080"` to `"127.0.0.1:${API_PORT:-8080}:8080"` in
`deploy/docker-compose.yml`).

## Health and status checks

```bash
./deploy/status.sh          # compose ps, container health, image tags, both health endpoints
./deploy/status.sh --base-url https://venus.example.com
```

`status.sh` probes `http://localhost:<API_PORT>` from `.env` (default `8080`); `--base-url`
overrides it. The script exits `0` only when every container is running/healthy, `migrate`
exited `0` and both endpoints answer `200` — usable from cron or a monitoring probe. Raw
checks:

```bash
curl -f http://localhost:8080/health/live    # process is up (no dependency checks)
curl -f http://localhost:8080/health/ready   # includes the database check
docker compose --env-file .env -f deploy/docker-compose.yml ps
docker compose --env-file .env -f deploy/docker-compose.yml logs --tail 100 api
```

Substitute your `API_PORT` for `8080` in the `curl` lines if you changed it.

## Configuration reference

All variables live in `.env` at the repository root (template: `.env.example`). Values
marked **[REQUIRED]** must be changed for production; `install.sh` refuses to start while
`TELEGRAM__BOTTOKEN`, `POSTGRES_PASSWORD`, `ADMIN_BOOTSTRAP_PASSWORD` or
`DATABASE__CONNECTIONSTRING` still contain `change_me`.

| Variable | Meaning | Default |
|---|---|---|
| `VENUS_IMAGE` | image for `api` and `migrate` (`venus:local` builds from source) | `venus:local` |
| `API_PORT` | host port the SPA/API is published on (container always listens on 8080); change if 8080 is busy | `8080` |
| `POSTGRES_DB` | database name | `autoposter` |
| `POSTGRES_USER` | database user | `autoposter` |
| `POSTGRES_PASSWORD` | **[REQUIRED]** database password (baked into the volume on first start) | `change_me` |
| `DATABASE__CONNECTIONSTRING` | **[REQUIRED]** Npgsql connection string; `Host=postgres` inside compose | `Host=postgres;Database=autoposter;Username=autoposter;Password=change_me` |
| `REDIS__CONNECTION` | Redis host:port | `redis:6379` (compose sets it) |
| `ASPNETCORE_URLS` | Kestrel bind address in the container | `http://+:8080` |
| `TELEGRAM__BOTTOKEN` | **[REQUIRED]** bot token from @BotFather | `change_me` |
| `TELEGRAM__MINSENDINTERVALSECONDS` | minimum delay between Telegram sends | `3` |
| `MATOI__BASEURL` | Matoi base URL | `http://matoi:3000` (compose sets it) |
| `MATOI__APIKEY` | **[REQUIRED]** Matoi API key | empty |
| `MATOI_TAG` | Matoi container tag — pin it in production | `latest` |
| `ADMIN_BOOTSTRAP_USERNAME` | first admin username (used only when the user table is empty) | `admin` |
| `ADMIN_BOOTSTRAP_PASSWORD` | **[REQUIRED]** first admin password. Policy (see `DependencyInjection.cs`): at least **8 characters** and at least **one digit**; no uppercase/non-alphanumeric requirement. A value that breaks the policy makes the first start fail — see Troubleshooting | `Change_me_first_run1` |
| `MIGRATE_TIMEOUT_SECONDS` | how long the `migrate` gate waits for startup before failing; raise for slow disks / long migrations | `180` |
| `APP__INSTANCE_ID` | stable instance id for clustered setups | empty |
| `APP__DEFAULTTIMEZONE` | timezone for schedule evaluation | `Asia/Almaty` |
| `MEDIA__TEMPDIR` | scratch directory for downloaded media | `/tmp/autoposter` |
| `MEDIA__MAXBYTES` | max media size in bytes | `10485760` |
| `QUARTZ__ISCLUSTERED` | `true` when several API instances share one database | `true` |
| `QUARTZ__INSTANCENAME` / `QUARTZ__INSTANCEID` | Quartz scheduler identity | `AutoPosterScheduler` / `AUTO` |

`ASPNETCORE_ENVIRONMENT` is not set, so containers run as **Production** — that is why the
bootstrap admin password is mandatory.

Do **not** put `APP__AutoMigrate` in `.env`: compose sets `APP__AutoMigrate=true` for the
`migrate` service only, and a value in `.env` also reaches `api` (through
`env_file: ../.env`), which would make every API replica race to migrate on start. The API
already migrates by default via `appsettings.json` (`APP:AutoMigrate=true`); the compose
ordering keeps that to one container at a time.

## Troubleshooting

**`docker compose` cannot resolve `../.env` / credentials look wrong.**
`api` and `migrate` use `env_file: ../.env`, so `.env` must exist at the repository root.
For interpolation (`VENUS_IMAGE`, `POSTGRES_*`) always pass `--env-file .env`, as the
scripts do:

```bash
docker compose --env-file .env -f deploy/docker-compose.yml config
```

**`install.sh` refuses to start.** It lists the `.env` keys that are empty or still
`change_me`. Fill them and re-run. This is deliberate: a stack started with the template
secrets is a stack anyone can log into.

**`migrate` exits 134 with `InvalidOperationException: Failed to create bootstrap admin:
Passwords must have at least one digit ('0'-'9')`.** `ADMIN_BOOTSTRAP_PASSWORD` does not
satisfy the Identity policy configured in `src/VENUS.Infrastructure/DependencyInjection.cs`
(minimum 8 characters, at least one digit). The bootstrap runs on every start when the user
table is empty, so the first deploy dies immediately. Set a compliant value in `.env` (for
example `Your_own_passw0rd`) and start again:

```bash
# .env
ADMIN_BOOTSTRAP_PASSWORD=Your_own_passw0rd
```

```bash
docker compose --env-file .env -f deploy/docker-compose.yml up -d --no-build
```

`install.sh` warns (does not block) when this value looks like it would be rejected, so a
re-run against an already-seeded database is never blocked.

**Windows checkout: `exec /usr/local/bin/venus-migrate: no such file or directory`, or
`bash: $'\r': command not found` from `./deploy/*.sh`.** The scripts were checked out with
CRLF endings, which breaks the shebang inside the image and in Git Bash. Two independent
defences are in place: the repository ships `.gitattributes` (`* text=auto eol=lf`), so every
*new* checkout writes LF for scripts/workflows/markdown, and the `Dockerfile` strips CR from
the migrate gate before use, so an image built from an already-CRLF checkout still runs.
For an existing clone, re-checkout the affected files or re-clone with
`git config core.autocrlf input` (recommended on Windows; `true` converts LF→CRLF on
checkout).

Check the *index* side, which is what other clones and CI get:

```bash
git ls-files --eol deploy/docker/migrate-entrypoint.sh
# i/lf    w/lf ...   on a fresh clone
# i/lf    w/crlf ...  in an existing Windows checkout: the repo is fine, the working copy
#                     only fixes itself on re-checkout (`git checkout -- .`)
```

The `sed` normalization in the `Dockerfile` is deliberate defence in depth, not a workaround
for a dirty repo.

**`api` is unhealthy / keeps restarting.** Check the migration result first:

```bash
docker compose --env-file .env -f deploy/docker-compose.yml ps -a
docker compose --env-file .env -f deploy/docker-compose.yml logs --tail 100 migrate
docker compose --env-file .env -f deploy/docker-compose.yml logs --tail 100 api
```

Typical causes: wrong `DATABASE__CONNECTIONSTRING` (password mismatch with
`POSTGRES_PASSWORD`), a `ADMIN_BOOTSTRAP_PASSWORD` that violates the password policy (see
above), or the database still migrating (wait, then `./deploy/status.sh`).

The container runs as the unprivileged `APP_UID` (1654) from the ASP.NET base image; if you
mount volumes into `/app` or replace `MEDIA__TEMPDIR`, make sure UID 1654 can write there.

**`migrate` exited non-zero.** It fails on any startup error (bad connection string,
missing bootstrap admin credentials, unreachable postgres, timeout after 180 s — raise
`MIGRATE_TIMEOUT_SECONDS` for very slow disks). `api` deliberately does not start until
`migrate` succeeds. Fix the cause and re-run:

```bash
docker compose --env-file .env -f deploy/docker-compose.yml up -d --no-build
```

**Changed `POSTGRES_PASSWORD` after the first start.** The volume keeps the original
password. Either revert the value in `.env` (and `DATABASE__CONNECTIONSTRING`), or change it
in the database and keep the volume:

```bash
docker compose --env-file .env -f deploy/docker-compose.yml exec -T postgres \
  psql -U autoposter -d autoposter -c "ALTER ROLE autoposter WITH PASSWORD '<new>';"
```

Only wipe data deliberately: `docker compose --env-file .env -f deploy/docker-compose.yml
down -v` deletes the volumes.

**Port 8080 is already in use.** `docker compose ... up -d` reports `address already in
use` (`sudo ss -ltnp | grep 8080` shows who owns it). Set a different host port in `.env` —
the scripts, their health waits and the printed URLs all follow `API_PORT`:

```bash
API_PORT=18080
```

```bash
./deploy/install.sh            # or: ./deploy/update.sh --tag <tag>
./deploy/status.sh             # probes http://localhost:18080
```

Do not edit `"${API_PORT:-8080}:8080"` in the compose file; the container side must stay
`8080` (that is the port the app listens on).

**`docker pull ghcr.io/rxdcodx/venus:<tag>` → 403 / `denied`.** Anonymous pulls only work
when the GHCR package is public. Either make it public (GitHub → Packages → VENUS → Package
settings → Change visibility) or authenticate first (`docker login ghcr.io`) and use a
token with `read:packages`. A `manifest unknown` instead of 403 means the tag does not
exist — check the release/PR list.

**Images do not run on arm64.** Published images are `linux/amd64`. Build from source
(`./deploy/install.sh --local`) on arm64, or run with `DOCKER_DEFAULT_PLATFORM=linux/amd64`
(emulated, slow).

**Telegram posts fail with Matoi errors.** Confirm `MATOI__BASEURL=http://matoi:3000` and
that `MATOI__APIKEY` matches the key your Matoi instance expects; check
`docker compose --env-file .env -f deploy/docker-compose.yml logs --tail 100 matoi` and the
bot token in `TELEGRAM__BOTTOKEN`. Restart `api` after changing `.env`
(`docker compose ... restart api`) — env changes need a recreate:
`docker compose ... up -d --force-recreate api`.

**Login "does not stick" behind the HTTPS proxy.** Cookie auth needs the app to see HTTPS.
If it misbehaves behind a proxy, try adding `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` to
`.env` and recreating `api` (not set by default; not verified by this guide), and check
that nginx forwards `X-Forwarded-Proto`.

## Security checklist

- [ ] Change every `[REQUIRED]` value: bot token, Matoi key, database password, bootstrap
      admin password. Do not reuse the bootstrap password for a real account.
- [ ] Pin `VENUS_IMAGE` to a version (`X.Y.Z`) or a digest, not `latest`/`pr-*`. Pin
      `MATOI_TAG` too.
- [ ] Keep PostgreSQL, Redis and Matoi unpublished — they are internal services in the
      shipped compose file by design. Do not add `ports:` for them.
- [ ] Put HTTPS in front (cookie auth, bot token in transit) and firewall everything except
      22/80/443. Bind `API_PORT` to `127.0.0.1` when the proxy is on the same host.
- [ ] Keep `.env` at mode `600`, out of git, and out of backups that leave the host
      unencrypted. Rotate the bot token and admin password if it ever leaked.
- [ ] Back up PostgreSQL before every update (`update.sh` does this) and store copies
      off-host. Test a restore.
- [ ] Watch `./deploy/status.sh` from monitoring; investigate unhealthy containers instead
      of restarting blindly.
- [ ] Apply image updates regularly and read release notes: migrations are forward-only.
- [ ] Keep the container non-root (it ships as `APP_UID` 1654). If you add bind mounts, give
      that UID write access instead of running the image as root.

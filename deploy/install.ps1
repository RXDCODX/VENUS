#Requires -Version 5.1
<#
.SYNOPSIS
  First install (or a safe re-run) of the VENUS compose stack on Windows.

.DESCRIPTION
  Idempotent: creates .env from .env.example when missing, refuses to start while
  placeholder secrets are still in place, pulls the configured image (or builds from
  source for VENUS_IMAGE=venus:local), starts the stack and waits for /health/live.

.EXAMPLE
  ./deploy/install.ps1
  ./deploy/install.ps1 -Tag 1.2.3
  ./deploy/install.ps1 -Tag pr-42-abc1234
  ./deploy/install.ps1 -Local
#>
[CmdletBinding()]
param(
  [string]$Tag,
  [Alias('Image')][string]$ImageRef,
  [switch]$Local,
  [switch]$NoPull,
  [int]$Wait = 180,
  [switch]$Help
)

$ErrorActionPreference = 'Stop'

$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$RepoRoot = Split-Path -Parent $ScriptDir
$ComposeFile = Join-Path $ScriptDir 'docker-compose.yml'
$EnvFile = Join-Path $RepoRoot '.env'
$EnvExample = Join-Path $RepoRoot '.env.example'
$RegistryImage = 'ghcr.io/rxdcodx/venus'
$ApiPort = 8080
$HealthUrl = 'http://localhost:8080/health/live'

function Write-Step { param([string]$Message) Write-Host "==> $Message" -ForegroundColor Cyan }
function Write-Ok { param([string]$Message) Write-Host "OK: $Message" -ForegroundColor Green }
function Write-Warn { param([string]$Message) Write-Host "WARN: $Message" -ForegroundColor Yellow }
function Write-Err { param([string]$Message) Write-Host "ERROR: $Message" -ForegroundColor Red }

function Show-Usage {
  @'
Usage: ./deploy/install.ps1 [options]

First install (or a safe re-run) of the VENUS compose stack.

Options:
  -Tag <tag>    Use the published image ghcr.io/rxdcodx/venus:<tag> and write it to .env
                (e.g. 1.2.3, latest, pr-42-abc1234). Tag names only, [A-Za-z0-9._-]+.
  -Image <ref>  Use a full image reference verbatim (e.g. ghcr.io/rxdcodx/venus@sha256:...).
  -Local        Build from source: write VENUS_IMAGE=venus:local to .env.
  -NoPull       Never pull; build/serve whatever is available locally.
  -Wait <sec>   Seconds to wait for /health/live after start (default 180).
  -Help         Show this help and exit.

Compose file: deploy/docker-compose.yml   Env file: .env (repo root)
Health probe: http://localhost:<API_PORT from .env>/health/live
'@ | Write-Host
}

function Assert-Docker {
  if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
    throw "docker not found in PATH. Install Docker Engine 24+ (or Docker Desktop) first."
  }
  & docker compose version *> $null
  if ($LASTEXITCODE -ne 0) {
    throw "'docker compose' (Compose v2 plugin) is not available."
  }
  & docker info *> $null
  if ($LASTEXITCODE -ne 0) {
    throw "cannot talk to the Docker daemon. Is Docker Desktop running?"
  }
}

function Get-EnvVar {
  param([string]$Key)
  if (-not (Test-Path -LiteralPath $EnvFile)) { return $null }
  $match = Get-Content -LiteralPath $EnvFile | Where-Object { $_ -like "$Key=*" } | Select-Object -Last 1
  if (-not $match) { return $null }
  return $match.Substring($Key.Length + 1).TrimEnd("`r")
}

function Set-EnvVar {
  param([string]$Key, [string]$Value)
  $lines = @()
  if (Test-Path -LiteralPath $EnvFile) {
    $lines = @(Get-Content -LiteralPath $EnvFile)
  }
  $found = $false
  $out = foreach ($line in $lines) {
    if ($line -like "$Key=*") {
      if (-not $found) { "$Key=$Value" } else { $line }
      $found = $true
    }
    else { $line }
  }
  if (-not $found) { $out = @($out) + "$Key=$Value" }
  $text = (@($out) -join "`n") + "`n"
  [System.IO.File]::WriteAllText($EnvFile, $text, (New-Object System.Text.UTF8Encoding($false)))
}

function Enable-EnvFile {
  if (Test-Path -LiteralPath $EnvFile) {
    Write-Ok ".env exists ($EnvFile)"
    return
  }
  if (-not (Test-Path -LiteralPath $EnvExample)) {
    throw "neither .env nor .env.example found in $RepoRoot"
  }
  Write-Step 'Creating .env from .env.example'
  Copy-Item -LiteralPath $EnvExample -Destination $EnvFile
  Write-Warn "Created $EnvFile - fill in the values marked [REQUIRED], then re-run this script."
}

function Resolve-ApiPort {
  $port = Get-EnvVar 'API_PORT'
  if ([string]::IsNullOrWhiteSpace($port) -or $port -notmatch '^\d+$') {
    $script:ApiPort = 8080
  }
  else {
    $script:ApiPort = [int]$port
  }
  $script:HealthUrl = "http://localhost:${script:ApiPort}/health/live"
}

function Assert-NoPlaceholders {
  $problems = New-Object System.Collections.Generic.List[string]

  $value = Get-EnvVar 'TELEGRAM__BOTTOKEN'
  $lower = if ($value) { $value.ToLowerInvariant() } else { '' }
  if ([string]::IsNullOrWhiteSpace($value) -or $lower -like 'change_me*') {
    $problems.Add('TELEGRAM__BOTTOKEN is empty or still a change_me placeholder')
  }

  $value = Get-EnvVar 'POSTGRES_PASSWORD'
  $lower = if ($value) { $value.ToLowerInvariant() } else { '' }
  if ([string]::IsNullOrWhiteSpace($value) -or $lower -like 'change_me*') {
    $problems.Add('POSTGRES_PASSWORD is empty or still a change_me placeholder')
  }

  $value = Get-EnvVar 'ADMIN_BOOTSTRAP_PASSWORD'
  $lower = if ($value) { $value.ToLowerInvariant() } else { '' }
  if ([string]::IsNullOrWhiteSpace($value) -or $lower -like 'change_me*') {
    $problems.Add('ADMIN_BOOTSTRAP_PASSWORD is empty or still a change_me placeholder')
  }

  $value = Get-EnvVar 'DATABASE__CONNECTIONSTRING'
  $lower = if ($value) { $value.ToLowerInvariant() } else { '' }
  if ([string]::IsNullOrWhiteSpace($value) -or $lower -like '*password=change_me*') {
    $problems.Add('DATABASE__CONNECTIONSTRING is empty or still contains Password=change_me')
  }

  if ($problems.Count -gt 0) {
    Write-Err "refusing to start: required values in $EnvFile are not set"
    foreach ($problem in $problems) { Write-Host "  - $problem" }
    Write-Host "  Edit .env (see deploy/README.md, 'Configuration reference'), then re-run ./deploy/install.ps1"
    exit 1
  }

  if ([string]::IsNullOrWhiteSpace((Get-EnvVar 'MATOI__APIKEY'))) {
    Write-Warn 'MATOI__APIKEY is empty - set it to the API key your Matoi instance expects'
  }

  # The bootstrap only runs while the user table is empty, so this is a warning rather than
  # a hard stop: re-running install.ps1 against an existing database must never be blocked.
  $adminPassword = Get-EnvVar 'ADMIN_BOOTSTRAP_PASSWORD'
  if (-not [string]::IsNullOrWhiteSpace($adminPassword)) {
    if ($adminPassword -notmatch '[0-9]') {
      Write-Warn "ADMIN_BOOTSTRAP_PASSWORD has no digit - the first start will fail with 'Passwords must have at least one digit (" + "'0'-'9'" + ")'"
    }
    if ($adminPassword.Length -lt 8) {
      Write-Warn 'ADMIN_BOOTSTRAP_PASSWORD is shorter than 8 characters - the first start will fail the password policy'
    }
  }
}

function Test-RegistryImage {
  param([string]$Image)
  if ([string]::IsNullOrWhiteSpace($Image)) { return $false }
  if ($Image -eq 'venus' -or $Image -eq 'venus:local') { return $false }
  if ($Image.Contains('/')) { return $true }
  if ($Image -match '^[^:]*\.[^:]*:') { return $true }
  return $false
}

function Test-Health {
  try {
    $response = Invoke-WebRequest -Uri $HealthUrl -UseBasicParsing -TimeoutSec 3 -ErrorAction Stop
    return ($response.StatusCode -eq 200)
  }
  catch {
    return $false
  }
}

function Wait-ForHealth {
  param([int]$LimitSeconds)
  Write-Step "Waiting up to ${LimitSeconds}s for $HealthUrl"
  $waited = 0
  while ($waited -lt $LimitSeconds) {
    if (Test-Health) {
      Write-Ok "API is healthy after ${waited}s"
      return $true
    }
    Start-Sleep -Seconds 3
    $waited += 3
  }
  return $false
}

if ($Help) {
  Show-Usage
  exit 0
}
if ($Wait -lt 1) {
  Write-Err '-Wait expects a positive number of seconds'
  exit 1
}

if (-not [string]::IsNullOrWhiteSpace($Tag) -and -not [string]::IsNullOrWhiteSpace($ImageRef)) {
  Write-Err '-Tag and -Image are mutually exclusive'
  exit 1
}
if (-not [string]::IsNullOrWhiteSpace($Tag) -and $Tag -notmatch '^[A-Za-z0-9._-]+$') {
  Write-Err "-Tag '$Tag' is not a valid tag name (allowed: A-Z a-z 0-9 . _ -)"
  Write-Host '  For a full reference (registry/repo@sha256:...) use -Image instead.'
  exit 1
}
if (-not [string]::IsNullOrWhiteSpace($ImageRef) -and $ImageRef -match '\s') {
  Write-Err "-Image must not contain spaces: $ImageRef"
  exit 1
}
if ($Local -and (-not [string]::IsNullOrWhiteSpace($Tag) -or -not [string]::IsNullOrWhiteSpace($ImageRef))) {
  Write-Err '-Local cannot be combined with -Tag/-Image'
  exit 1
}

Assert-Docker

Write-Step "Preparing $EnvFile"
Enable-EnvFile
Resolve-ApiPort

if (-not [string]::IsNullOrWhiteSpace($ImageRef)) {
  Write-Step "Selecting image $ImageRef"
  Set-EnvVar 'VENUS_IMAGE' $ImageRef
}
elseif (-not [string]::IsNullOrWhiteSpace($Tag)) {
  Write-Step "Selecting image ${RegistryImage}:${Tag}"
  Set-EnvVar 'VENUS_IMAGE' "${RegistryImage}:${Tag}"
}
elseif ($Local) {
  Write-Step 'Selecting source build (venus:local)'
  Set-EnvVar 'VENUS_IMAGE' 'venus:local'
}

Assert-NoPlaceholders

$image = Get-EnvVar 'VENUS_IMAGE'
if ([string]::IsNullOrWhiteSpace($image)) { $image = 'venus:local' }

$compose = @('compose', '--env-file', $EnvFile, '-f', $ComposeFile)

if (-not $NoPull -and (Test-RegistryImage $image)) {
  Write-Step "Pulling $image"
  & docker pull $image
  if ($LASTEXITCODE -ne 0) {
    Write-Err "failed to pull $image"
    Write-Host "  Anonymous pull of $RegistryImage requires the GHCR package to be public."
    Write-Host "  For private builds: docker login ghcr.io, or install from source without -Tag."
    exit 1
  }
}
else {
  if (Test-RegistryImage $image) {
    Write-Warn "-NoPull given: using the local image $image if present (nothing is pulled or built)"
  }
  else {
    Write-Step "Building ${image} from source (the first build downloads npm/NuGet packages)"
    & docker @compose build
    if ($LASTEXITCODE -ne 0) {
      Write-Err 'docker compose build failed'
      Write-Host "  Re-run to see the failing step: docker compose --env-file .env -f deploy/docker-compose.yml build"
      exit 1
    }
  }
}

Write-Step 'Starting the stack'
& docker @compose up -d --no-build
if ($LASTEXITCODE -ne 0) {
  Write-Err 'docker compose failed to start the stack'
  Write-Host "  Inspect: docker compose --env-file .env -f deploy/docker-compose.yml ps"
  Write-Host "  Logs:    docker compose --env-file .env -f deploy/docker-compose.yml logs --tail 100 migrate api"
  exit 1
}

if (-not (Wait-ForHealth -LimitSeconds $Wait)) {
  Write-Err "the API did not become healthy within ${Wait}s"
  Write-Host "  Status: docker compose --env-file .env -f deploy/docker-compose.yml ps"
  Write-Host "  Logs:   docker compose --env-file .env -f deploy/docker-compose.yml logs --tail 100 migrate api"
  Write-Host "  Guide:  deploy/README.md (Troubleshooting)"
  exit 1
}

& docker @compose ps

Write-Host ''
Write-Ok "VENUS is running with image $image"
Write-Host "  Open:     http://localhost:$ApiPort  (replace localhost with this machine's host name/IP)"
Write-Host "  Login:    $(Get-EnvVar 'ADMIN_BOOTSTRAP_USERNAME') - password from ADMIN_BOOTSTRAP_PASSWORD in .env"
Write-Host "  Status:   ./deploy/status.ps1"
Write-Host "  Logs:     docker compose --env-file .env -f deploy/docker-compose.yml logs -f api"
Write-Host "  Update:   ./deploy/update.ps1 -Tag <tag>"
Write-Host "  Stop:     docker compose --env-file .env -f deploy/docker-compose.yml down"
Write-Host "  Next:     set TELEGRAM__BOTTOKEN / MATOI__APIKEY, then put HTTPS in front (deploy/README.md)."

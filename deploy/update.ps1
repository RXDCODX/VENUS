#Requires -Version 5.1
<#
.SYNOPSIS
  Update a running VENUS stack to another published image tag.

.DESCRIPTION
  Dumps PostgreSQL first, records the tag it replaces, writes VENUS_IMAGE into .env, pulls,
  recreates the containers without building, and waits for /health/live. On failure it
  prints the exact rollback command.

.EXAMPLE
  ./deploy/update.ps1
  ./deploy/update.ps1 -Tag 1.2.4
  ./deploy/update.ps1 -Tag pr-42-abc1234 -NoBackup
#>
[CmdletBinding()]
param(
  [string]$Tag,
  [Alias('Image')][string]$ImageRef,
  [switch]$NoBackup,
  [int]$Wait = 180,
  [switch]$Help
)

$ErrorActionPreference = 'Stop'

$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$RepoRoot = Split-Path -Parent $ScriptDir
$ComposeFile = Join-Path $ScriptDir 'docker-compose.yml'
$EnvFile = Join-Path $RepoRoot '.env'
$RegistryImage = 'ghcr.io/rxdcodx/venus'
$ApiPort = 8080
$HealthUrl = 'http://localhost:8080/health/live'
$BackupDir = if ($env:VENUS_BACKUP_DIR) { $env:VENUS_BACKUP_DIR } else { Join-Path $RepoRoot 'backups' }
$HistoryFile = Join-Path $BackupDir 'deploy-history.log'

function Write-Step { param([string]$Message) Write-Host "==> $Message" -ForegroundColor Cyan }
function Write-Ok { param([string]$Message) Write-Host "OK: $Message" -ForegroundColor Green }
function Write-Warn { param([string]$Message) Write-Host "WARN: $Message" -ForegroundColor Yellow }
function Write-Err { param([string]$Message) Write-Host "ERROR: $Message" -ForegroundColor Red }

function Show-Usage {
  @'
Usage: ./deploy/update.ps1 [options]

Options:
  -Tag <tag>    Image tag to deploy (default: latest). Tag names only, [A-Za-z0-9._-]+.
                e.g. 1.2.4, 1.2, sha-abc1234, pr-42-abc1234
  -Image <ref>  Full image reference to deploy verbatim, e.g.
                ghcr.io/rxdcodx/venus@sha256:... (digest pinning).
  -NoBackup     Skip the pre-update PostgreSQL dump (not recommended).
  -Wait <sec>   Seconds to wait for /health/live after the update (default 180).
  -Help         Show this help and exit.

The previous image is recorded in backups/deploy-history.log and printed at the end,
and every rollback hint reuses the full previous reference (-Image keeps digests intact).
'@ | Write-Host
}

function Assert-Docker {
  if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
    throw 'docker not found in PATH'
  }
  & docker compose version *> $null
  if ($LASTEXITCODE -ne 0) {
    throw "'docker compose' (Compose v2 plugin) is not available"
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

function Test-RegistryImage {
  param([string]$Image)
  if ([string]::IsNullOrWhiteSpace($Image)) { return $false }
  if ($Image -eq 'venus' -or $Image -eq 'venus:local') { return $false }
  if ($Image.Contains('/')) { return $true }
  if ($Image -match '^[^:]*\.[^:]*:') { return $true }
  return $false
}

function Invoke-DatabaseBackup {
  param([string[]]$ComposeArgs)

  if (-not (Test-Path -LiteralPath $BackupDir)) {
    New-Item -ItemType Directory -Force -Path $BackupDir | Out-Null
  }
  $timestamp = Get-Date -Format 'yyyyMMdd-HHmmss'
  $file = Join-Path $BackupDir "venus-$timestamp.dump"
  $containerPath = "/tmp/venus-$timestamp.dump"

  $running = & docker @ComposeArgs ps --services --filter status=running
  if ($LASTEXITCODE -eq 0 -and ($running -contains 'postgres')) {
    Write-Step "Backing up PostgreSQL to $file"
    $db = Get-EnvVar 'POSTGRES_DB'
    $user = Get-EnvVar 'POSTGRES_USER'
    if ([string]::IsNullOrWhiteSpace($db)) { $db = 'autoposter' }
    if ([string]::IsNullOrWhiteSpace($user)) { $user = 'autoposter' }

    & docker @ComposeArgs exec -T postgres pg_dump -U $user -d $db -Fc -f $containerPath
    if ($LASTEXITCODE -ne 0) {
      Write-Err 'database backup failed - aborting the update (use -NoBackup to override)'
      exit 1
    }
    & docker @ComposeArgs cp "postgres:$containerPath" $file
    if ($LASTEXITCODE -ne 0) {
      Write-Err "could not copy the dump out of the postgres container"
      exit 1
    }
    & docker @ComposeArgs exec -T postgres rm -f $containerPath *> $null
  }
  elseif (Get-Command pg_dump -ErrorAction SilentlyContinue) {
    $script = Join-Path $RepoRoot 'scripts/backup.ps1'
    if (-not (Test-Path -LiteralPath $script)) {
      Write-Err 'cannot back up: postgres is not running and scripts/backup.ps1 is missing'
      Write-Host '  Start the stack first, or pass -NoBackup if you accept the risk.'
      exit 1
    }
    $db = Get-EnvVar 'POSTGRES_DB'
    $user = Get-EnvVar 'POSTGRES_USER'
    if ([string]::IsNullOrWhiteSpace($db)) { $db = 'autoposter' }
    if ([string]::IsNullOrWhiteSpace($user)) { $user = 'autoposter' }
    Write-Step 'postgres container is not running - delegating to scripts/backup.ps1 -Local'
    # PGPASSWORD is set in the process environment only for this invocation and restored
    # afterwards: it is never part of a command line and never written to output.
    $password = Get-EnvVar 'POSTGRES_PASSWORD'
    $previousPassword = $env:PGPASSWORD
    $backupError = $null
    try {
      if (-not [string]::IsNullOrEmpty($password)) { $env:PGPASSWORD = $password }
      & $script -Output $file -Database $db -User $user -Local
    }
    catch {
      $backupError = $_.Exception.Message
    }
    finally {
      if ($null -eq $previousPassword) {
        Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
      }
      else {
        $env:PGPASSWORD = $previousPassword
      }
    }
    if ($backupError) {
      Write-Err "scripts/backup.ps1 -Local failed: $backupError"
      Write-Host '  Aborting the update (use -NoBackup to override).'
      exit 1
    }
  }
  else {
    Write-Err 'cannot back up: postgres is not running and pg_dump is not available'
    Write-Host '  Start the stack first, or pass -NoBackup if you accept the risk.'
    exit 1
  }

  if ($file -and (Test-Path -LiteralPath $file) -and ((Get-Item -LiteralPath $file).Length -eq 0)) {
    Write-Err "backup file is empty: $file"
    exit 1
  }
  Write-Ok "Backup written: $file"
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

$tagSeen = $PSBoundParameters.ContainsKey('Tag')
$imageSeen = $PSBoundParameters.ContainsKey('ImageRef')

# An explicitly empty value must never fall through to the default `latest` tag.
if ($tagSeen -and [string]::IsNullOrWhiteSpace($Tag)) {
  Write-Err '-Tag was given an empty value'
  Write-Host "  Refusing to fall back to 'latest'. Pass -Tag <tag>, -Image <ref>, or no flag at all."
  exit 1
}
if ($imageSeen -and [string]::IsNullOrWhiteSpace($ImageRef)) {
  Write-Err '-Image was given an empty value'
  Write-Host '  Pass a full image reference (e.g. ghcr.io/rxdcodx/venus@sha256:...), or no flag at all.'
  exit 1
}

if ($tagSeen -and $imageSeen) {
  Write-Err '-Tag and -Image are mutually exclusive'
  exit 1
}
if ($tagSeen -and $Tag -notmatch '^[A-Za-z0-9._-]+$') {
  Write-Err "-Tag '$Tag' is not a valid tag name (allowed: A-Z a-z 0-9 . _ -)"
  Write-Host '  For a full reference (registry/repo@sha256:...) use -Image instead.'
  exit 1
}
if ($imageSeen -and $ImageRef -match '\s') {
  Write-Err "-Image must not contain spaces: $ImageRef"
  exit 1
}
# Default target is `latest`, but only when neither flag was passed at all.
if (-not $tagSeen -and -not $imageSeen) {
  $Tag = 'latest'
}

Assert-Docker

if (-not (Test-Path -LiteralPath $EnvFile)) {
  Write-Err "$EnvFile not found - run ./deploy/install.ps1 first"
  exit 1
}

$compose = @('compose', '--env-file', $EnvFile, '-f', $ComposeFile)

Resolve-ApiPort

$previousImage = Get-EnvVar 'VENUS_IMAGE'
if ([string]::IsNullOrWhiteSpace($previousImage)) { $previousImage = 'venus:local' }

if (-not [string]::IsNullOrWhiteSpace($ImageRef)) {
  $newImage = $ImageRef
}
else {
  $newImage = "${RegistryImage}:${Tag}"
}

if (Test-RegistryImage $previousImage) {
  $rollbackCmd = "./deploy/update.ps1 -Image '$previousImage' -NoBackup"
}
else {
  $rollbackCmd = './deploy/install.ps1 -Local'
}

Write-Step "Updating $previousImage -> $newImage"

if ($NoBackup) {
  Write-Warn 'skipping database backup (-NoBackup)'
}
else {
  Invoke-DatabaseBackup -ComposeArgs $compose
}

Set-EnvVar 'VENUS_IMAGE' $newImage

Write-Step "Pulling $newImage"
& docker pull $newImage
if ($LASTEXITCODE -ne 0) {
  Set-EnvVar 'VENUS_IMAGE' $previousImage
  Write-Err "pull failed - .env restored to $previousImage, the running stack is untouched"
  Write-Host '  Anonymous pull requires the GHCR package to be public: https://github.com/RXDCODX/VENUS/pkgs/container/venus'
  Write-Host '  For a private package run: docker login ghcr.io'
  exit 1
}

Write-Step 'Recreating the stack'
& docker @compose up -d --no-build
if ($LASTEXITCODE -ne 0) {
  Write-Err 'docker compose up failed'
  Write-Host "  Rollback: $rollbackCmd"
  exit 1
}

if (Wait-ForHealth -LimitSeconds $Wait) {
  if (-not (Test-Path -LiteralPath $BackupDir)) {
    New-Item -ItemType Directory -Force -Path $BackupDir | Out-Null
  }
  $line = "$([DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')) $previousImage -> $newImage OK"
  Add-Content -LiteralPath $HistoryFile -Value $line
  Write-Host ''
  Write-Ok "VENUS updated: $previousImage -> $newImage"
  Write-Host "  Previous image: $previousImage"
  Write-Host "  History:      $HistoryFile"
  Write-Host '  Status:       ./deploy/status.ps1'
  Write-Host "  Rollback:     $rollbackCmd"
  Write-Host '  Note: EF Core migrations are forward-only - rolling the image back does not revert the schema.'
  exit 0
}

Write-Err "the API is not healthy on $newImage - rolling back is recommended"
Write-Host "  Logs:     docker compose --env-file .env -f deploy/docker-compose.yml logs --tail 100 migrate api"
Write-Host "  Rollback: $rollbackCmd"
Write-Host "  .env still points at $newImage; the rollback command rewrites it."
exit 1

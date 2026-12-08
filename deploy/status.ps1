#Requires -Version 5.1
<#
.SYNOPSIS
  Show the state of the VENUS stack.

.DESCRIPTION
  Prints docker compose status, container health, the image tags in use and the
  /health/live + /health/ready endpoints. Exits 1 when the stack is unhealthy, so it can
  be used from a scheduled task or monitoring.

.EXAMPLE
  ./deploy/status.ps1
  ./deploy/status.ps1 -BaseUrl https://venus.example.com
#>
[CmdletBinding()]
param(
  [string]$BaseUrl = '',
  [switch]$Help
)

$ErrorActionPreference = 'Stop'

$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$RepoRoot = Split-Path -Parent $ScriptDir
$ComposeFile = Join-Path $ScriptDir 'docker-compose.yml'
$EnvFile = Join-Path $RepoRoot '.env'

function Write-Step { param([string]$Message) Write-Host "==> $Message" -ForegroundColor Cyan }
function Write-Ok { param([string]$Message) Write-Host "OK: $Message" -ForegroundColor Green }
function Write-Warn { param([string]$Message) Write-Host "WARN: $Message" -ForegroundColor Yellow }
function Write-Err { param([string]$Message) Write-Host "ERROR: $Message" -ForegroundColor Red }

function Show-Usage {
  @'
Usage: ./deploy/status.ps1 [options]

Options:
  -BaseUrl <url>   Base URL for the health probes (default http://localhost:<API_PORT from .env>).
  -Help            Show this help and exit.

Exit code 0 = every service is up/healthy and both health endpoints answer 200.
'@ | Write-Host
}

function Get-EnvVar {
  param([string]$Key)
  if (-not (Test-Path -LiteralPath $EnvFile)) { return $null }
  $match = Get-Content -LiteralPath $EnvFile | Where-Object { $_ -like "$Key=*" } | Select-Object -Last 1
  if (-not $match) { return $null }
  return $match.Substring($Key.Length + 1).TrimEnd("`r")
}

function Get-ContainerId {
  param([string[]]$ComposeArgs, [string]$Service, [switch]$IncludeStopped)
  $arguments = @()
  $arguments += $ComposeArgs
  $arguments += @('ps', '-q')
  if ($IncludeStopped) { $arguments += '-a' }
  $arguments += $Service
  $ids = & docker @arguments
  if ($LASTEXITCODE -ne 0) { return $null }
  return ($ids | Select-Object -First 1)
}

function Get-ContainerField {
  param([string]$ContainerId, [string]$Format)
  $value = & docker inspect --format $Format $ContainerId 2>$null
  if ($LASTEXITCODE -ne 0) { return 'unknown' }
  return "$value".Trim()
}

if ($Help) {
  Show-Usage
  exit 0
}

if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
  Write-Err 'docker with the Compose v2 plugin is required'
  exit 2
}
& docker compose version *> $null
if ($LASTEXITCODE -ne 0) {
  Write-Err 'docker with the Compose v2 plugin is required'
  exit 2
}

$compose = @('compose', '--env-file', $EnvFile, '-f', $ComposeFile)
$problems = 0

if ([string]::IsNullOrWhiteSpace($BaseUrl)) {
  $apiPort = Get-EnvVar 'API_PORT'
  if ([string]::IsNullOrWhiteSpace($apiPort) -or $apiPort -notmatch '^\d+$') { $apiPort = '8080' }
  $BaseUrl = "http://localhost:$apiPort"
}

Write-Step 'docker compose ps'
& docker @compose ps
if ($LASTEXITCODE -ne 0) {
  Write-Err 'docker compose ps failed'
  $problems++
}

$configuredImage = Get-EnvVar 'VENUS_IMAGE'
if ([string]::IsNullOrWhiteSpace($configuredImage)) { $configuredImage = 'venus:local' }

Write-Step 'Images in use'
Write-Host "  .env VENUS_IMAGE: $configuredImage"
& docker @compose images
if ($LASTEXITCODE -ne 0) { Write-Warn 'docker compose images failed' }

foreach ($service in @('api', 'migrate')) {
  $container = Get-ContainerId -ComposeArgs $compose -Service $service -IncludeStopped
  if ([string]::IsNullOrWhiteSpace($container)) { continue }
  $imageRef = Get-ContainerField -ContainerId $container -Format '{{.Config.Image}}'
  $repoDigest = Get-ContainerField -ContainerId $container -Format '{{if .RepoDigests}}{{index .RepoDigests 0}}{{else}}-{{end}}'
  Write-Host "  ${service}: $imageRef $repoDigest"
}

Write-Step 'Container health'
foreach ($service in @('postgres', 'redis', 'matoi', 'api')) {
  $container = Get-ContainerId -ComposeArgs $compose -Service $service
  if ([string]::IsNullOrWhiteSpace($container)) {
    Write-Err "${service}: no container (not started)"
    $problems++
    continue
  }
  $state = Get-ContainerField -ContainerId $container -Format '{{.State.Status}}'
  $health = Get-ContainerField -ContainerId $container -Format '{{if .State.Health}}{{.State.Health.Status}}{{else}}none{{end}}'
  if ($state -eq 'running' -and ($health -eq 'healthy' -or $health -eq 'none')) {
    Write-Ok "${service}: $state (health: $health)"
  }
  else {
    Write-Err "${service}: $state (health: $health)"
    $problems++
  }
}

$migrateContainer = Get-ContainerId -ComposeArgs $compose -Service 'migrate' -IncludeStopped
if ([string]::IsNullOrWhiteSpace($migrateContainer)) {
  Write-Warn 'migrate: no container yet (never run)'
}
else {
  $exitCode = Get-ContainerField -ContainerId $migrateContainer -Format '{{.State.ExitCode}}'
  if ($exitCode -eq '0') {
    Write-Ok 'migrate: completed (exit 0)'
  }
  else {
    Write-Err "migrate: exit code $exitCode - see docker compose logs migrate"
    $problems++
  }
}

Write-Step "Health endpoints on $BaseUrl"
foreach ($path in @('/health/live', '/health/ready')) {
  try {
    $response = Invoke-WebRequest -Uri "$BaseUrl$path" -UseBasicParsing -TimeoutSec 5 -ErrorAction Stop
    if ($response.StatusCode -eq 200) {
      Write-Ok "$path -> $($response.StatusCode)"
    }
    else {
      Write-Err "$path -> $($response.StatusCode)"
      $problems++
    }
  }
  catch {
    Write-Err "$path -> unreachable"
    $problems++
  }
}

Write-Host ''
if ($problems -eq 0) {
  Write-Ok 'VENUS stack is healthy'
  exit 0
}
Write-Err "$problems problem(s) detected - see deploy/README.md (Troubleshooting)"
exit 1

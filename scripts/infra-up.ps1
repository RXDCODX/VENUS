<#
.SYNOPSIS
Start infrastructure containers (postgres, redis, and optionally matoi).
#>
param(
    [switch]$Build,
    [switch]$All,
    [string[]]$Services = @("postgres", "redis")
)

. "$PSScriptRoot\_common.ps1"
Set-Location $RepoRoot

$compose = Get-ComposeFile
Assert-Command "docker"

$svc = $Services
if ($All) { $svc = @() }  # let compose start everything

$args = @("compose", "-f", $compose, "up", "-d")
if ($Build) { $args += "--build" }
if ($svc.Count -gt 0) { $args += $svc }

Write-Step "Starting infrastructure: $($svc -join ', ')"
Invoke-Checked "docker" $args
Write-Ok "Infrastructure is up"

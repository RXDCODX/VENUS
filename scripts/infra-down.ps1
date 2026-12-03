<#
.SYNOPSIS
Stop infrastructure containers.
#>
param(
    [switch]$Volumes,
    [switch]$All
)

. "$PSScriptRoot\_common.ps1"
Set-Location $RepoRoot

$compose = Get-ComposeFile
Assert-Command "docker"

$args = @("compose", "-f", $compose, "down")
if ($Volumes) { $args += "-v" }
if (-not $All) {
    # keep postgres/redis data by default; just stop app services
}

Write-Step "Stopping containers"
Invoke-Checked "docker" $args
Write-Ok "Stopped"

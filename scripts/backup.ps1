<#
.SYNOPSIS
Backup PostgreSQL database (via docker exec or local pg_dump).
#>
param(
    [string]$Output = "",
    [string]$Container = "booru-autoposter-postgres-1",
    [string]$Database = "autoposter",
    [string]$User = "autoposter",
    [switch]$Local
)

. "$PSScriptRoot\_common.ps1"
Set-Location $RepoRoot

if (-not $Output) {
    $stamp = Get-Date -Format "yyyyMMdd_HHmmss"
    $Output = Join-Path $RepoRoot "backups\autoposter_$stamp.dump"
}
New-Item -ItemType Directory -Force -Path (Split-Path $Output) | Out-Null

if ($Local) {
    Assert-Command "pg_dump"
    Write-Step "Running local pg_dump"
    & pg_dump -h localhost -U $User -d $Database -Fc -f $Output
} else {
    Assert-Command "docker"
    Write-Step "Running pg_dump inside container $Container"
    & docker exec $Container pg_dump -U $User -d $Database -Fc > $Output
}

if ($LASTEXITCODE -ne 0) { throw "Backup failed" }
Write-Ok "Backup saved to $Output"

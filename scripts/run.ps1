<#
.SYNOPSIS
Start infrastructure, API and web dev servers (API/web in separate windows).
#>
param(
    [switch]$InfraOnly,
    [switch]$NoInfra
)

. "$PSScriptRoot\_common.ps1"
Set-Location $RepoRoot

if (-not $NoInfra) {
    Write-Step "Starting infrastructure"
    & "$PSScriptRoot\infra-up.ps1"
}

if ($InfraOnly) { return }

Write-Step "Launching API and web in separate windows"
Start-Process powershell -ArgumentList "-NoExit", "-Command", "cd '$RepoRoot'; .\scripts\run-api.ps1"
Start-Process powershell -ArgumentList "-NoExit", "-Command", "cd '$RepoRoot'; .\scripts\run-web.ps1"
Write-Ok "Launched. Close the windows to stop."

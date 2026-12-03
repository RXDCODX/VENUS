<#
.SYNOPSIS
Remove build artifacts, caches and test results.
#>
param(
    [switch]$Docker,
    [switch]$Deep
)

. "$PSScriptRoot\_common.ps1"
Set-Location $RepoRoot

Write-Step "Cleaning .NET build artifacts"
Get-ChildItem -Path $RepoRoot -Recurse -Directory -Include bin,obj -ErrorAction SilentlyContinue |
    Remove-Item -Recurse -Force -ErrorAction SilentlyContinue

Write-Step "Cleaning frontend artifacts"
Remove-Item -Recurse -Force (Join-Path $RepoRoot "web\dist") -ErrorAction SilentlyContinue
Remove-Item -Recurse -Force (Join-Path $RepoRoot "web\node_modules\.cache") -ErrorAction SilentlyContinue

Write-Step "Cleaning publish/test results"
Remove-Item -Recurse -Force (Join-Path $RepoRoot "publish") -ErrorAction SilentlyContinue
Remove-Item -Recurse -Force (Join-Path $RepoRoot "TestResults") -ErrorAction SilentlyContinue

if ($Docker) {
    Assert-Command "docker"
    Write-Step "Pruning Docker (dangling images/containers)"
    & docker container prune -f | Out-Null
    & docker image prune -f | Out-Null
}

if ($Deep) {
    Write-Step "Deep clean (node_modules)"
    Remove-Item -Recurse -Force (Join-Path $RepoRoot "web\node_modules") -ErrorAction SilentlyContinue
}

Write-Ok "Clean complete"

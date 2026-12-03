<#
.SYNOPSIS
Lint/format backend and frontend.
#>
param(
    [switch]$Backend = $true,
    [switch]$Frontend = $true,
    [switch]$Fix
)

. "$PSScriptRoot\_common.ps1"
Set-Location $RepoRoot

if ($Backend) {
    Write-Step "Checking .NET formatting"
    if ($Fix) {
        Invoke-Checked "dotnet" @("format", "BooruAutoposter.slnx")
    } else {
        Invoke-Checked "dotnet" @("format", "BooruAutoposter.slnx", "--verify-no-changes")
    }
}

if ($Frontend) {
    Write-Step "Linting frontend"
    Push-Location (Join-Path $RepoRoot "web")
    try {
        if ($Fix) {
            Invoke-Checked "npm" @("run", "lint", "--", "--fix")
        } else {
            Invoke-Checked "npm" @("run", "lint")
        }
    } finally {
        Pop-Location
    }
}

Write-Ok "Lint complete"

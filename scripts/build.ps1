<#
.SYNOPSIS
Build backend (.NET) and/or frontend (Vite).
#>
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [switch]$Backend = $true,
    [switch]$Frontend = $true,
    [switch]$Clean,
    [switch]$Restore
)

. "$PSScriptRoot\_common.ps1"
Set-Location $RepoRoot

if ($Clean) {
    Write-Step "Cleaning build artifacts"
    Get-ChildItem -Path $RepoRoot -Recurse -Directory -Filter bin -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
    Get-ChildItem -Path $RepoRoot -Recurse -Directory -Filter obj -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item -Recurse -Force (Join-Path $RepoRoot "web\dist") -ErrorAction SilentlyContinue
}

if ($Restore) {
    Write-Step "Restoring .NET solution"
    Invoke-Checked "dotnet" @("restore", "BooruAutoposter.slnx")
}

if ($Backend) {
    Write-Step "Building .NET solution ($Configuration)"
    Invoke-Checked "dotnet" @("build", "BooruAutoposter.slnx", "-c", $Configuration)
}

if ($Frontend) {
    Write-Step "Building frontend"
    Push-Location (Join-Path $RepoRoot "web")
    try {
        Invoke-Checked "npm" @("run", "build")
    } finally {
        Pop-Location
    }
}

Write-Ok "Build complete"

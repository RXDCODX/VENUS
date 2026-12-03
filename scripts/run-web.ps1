<#
.SYNOPSIS
Run the Vite dev server for the frontend.
#>
param(
    [string]$Port = "5173"
)

. "$PSScriptRoot\_common.ps1"
Set-Location $RepoRoot

$webDir = Join-Path $RepoRoot "web"
Assert-Command "npm"

Push-Location $webDir
try {
    Write-Step "Starting Vite dev server (port $Port)"
    $env:PORT = $Port
    & npm run dev
} finally {
    Pop-Location
}

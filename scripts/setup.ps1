<#
.SYNOPSIS
Initial project setup: checks tools, creates .env, restores dependencies.
#>
param(
    [switch]$SkipEnv,
    [switch]$SkipInstall
)

. "$PSScriptRoot\_common.ps1"
Set-Location $RepoRoot

Write-Step "Checking required tools"
foreach ($tool in @("dotnet", "node", "npm", "docker", "git")) {
    if (Test-Command $tool) { Write-Ok "$tool found" } else { Write-WarnMsg "$tool not found" }
}
Assert-Command "dotnet"
Assert-Command "node"
Assert-Command "npm"

if (-not $SkipEnv) {
    $envFile = Join-Path $RepoRoot ".env"
    $example = Join-Path $RepoRoot ".env.example"
    if (-not (Test-Path $envFile) -and (Test-Path $example)) {
        Copy-Item $example $envFile
        Write-Ok "Created .env from .env.example (fill secrets before running)"
    } elseif (Test-Path $envFile) {
        Write-Ok ".env already exists"
    }
}

if (-not $SkipInstall) {
    Write-Step "Restoring .NET solution"
    Invoke-Checked "dotnet" @("restore", "BooruAutoposter.slnx")

    Write-Step "Installing frontend dependencies"
    Push-Location (Join-Path $RepoRoot "web")
    try {
        if (Test-Path "package-lock.json") {
            Invoke-Checked "npm" @("ci")
        } else {
            Invoke-Checked "npm" @("install")
        }
    } finally {
        Pop-Location
    }
}

Write-Ok "Setup complete"
Write-Host ""
Write-Host "Next steps:" -ForegroundColor White
Write-Host "  1. Edit .env and set TELEGRAM__BOTTOKEN, MATOI__*, admin bootstrap credentials."
Write-Host "  2. Start infra:    .\scripts\infra-up.ps1"
Write-Host "  3. Run API:        .\scripts\run-api.ps1"
Write-Host "  4. Run web:        .\scripts\run-web.ps1"
Write-Host "  5. Build all:      .\scripts\build.ps1"
Write-Host "  6. Run tests:      .\scripts\test.ps1"

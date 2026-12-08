<#
.SYNOPSIS
Run backend and/or frontend tests.
#>
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [switch]$Unit,
    [switch]$Integration,
    [switch]$Frontend,
    [switch]$All,
    [switch]$StartInfra,
    [string]$Filter = "",
    [switch]$Coverage
)

. "$PSScriptRoot\_common.ps1"
Set-Location $RepoRoot

if ($All -or (-not $Unit -and -not $Integration -and -not $Frontend)) {
    $Unit = $true; $Integration = $true; $Frontend = $true
}

# Compose creates only POSTGRES_DB (default `autoposter`); the integration suite
# runs against `autoposter_test`, so create it once if it is missing. Idempotent:
# a second run finds the database and does nothing.
function Ensure-TestDatabase {
    $compose = Get-ComposeFile
    $db = if ($env:TEST_DATABASE_NAME) { $env:TEST_DATABASE_NAME } else { "autoposter_test" }
    $user = if ($env:POSTGRES_USER) { $env:POSTGRES_USER } else { "autoposter" }

    # `compose up -d` returns before the server accepts connections; wait for the
    # healthcheck equivalent instead of failing on the first psql attempt.
    Write-Step "Waiting for PostgreSQL to accept connections"
    $ready = $false
    for ($attempt = 1; $attempt -le 60; $attempt++) {
        & docker compose -f $compose exec -T postgres pg_isready -U $user -d postgres *> $null
        if ($LASTEXITCODE -eq 0) { $ready = $true; break }
        Start-Sleep -Seconds 2
    }
    if (-not $ready) {
        throw "PostgreSQL did not become ready within 120 seconds"
    }

    Write-Step "Ensuring test database '$db' exists"
    $exists = & docker compose -f $compose exec -T postgres `
        psql -U $user -d postgres -tAc "SELECT 1 FROM pg_database WHERE datname='$db'"
    if ($LASTEXITCODE -ne 0) {
        throw "Cannot query PostgreSQL in the postgres container; is the compose stack up?"
    }

    if ([string]::IsNullOrWhiteSpace(($exists -join ""))) {
        & docker compose -f $compose exec -T postgres createdb -U $user $db
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to create test database '$db' as role '$user'"
        }
        Write-Ok "Test database '$db' created"
    } else {
        Write-Ok "Test database '$db' already exists"
    }
}

if ($StartInfra) {
    Write-Step "Starting infrastructure for integration tests"
    & "$PSScriptRoot\infra-up.ps1"
    Import-DotEnv
    Ensure-TestDatabase
    [Environment]::SetEnvironmentVariable("DATABASE__CONNECTIONSTRING", "Host=localhost;Database=autoposter_test;Username=autoposter;Password=autoposter", "Process")
    [Environment]::SetEnvironmentVariable("REDIS__CONNECTION", "localhost:6379", "Process")
}

if ($Unit -or $Integration) {
    $projects = @()
    if ($Unit) { $projects += "tests/VENUS.UnitTests/VENUS.UnitTests.csproj" }
    if ($Integration) { $projects += "tests/VENUS.IntegrationTests/VENUS.IntegrationTests.csproj" }

    foreach ($proj in $projects) {
        Write-Step "Testing $proj"
        $args = @("test", $proj, "-c", $Configuration)
        if ($Filter) { $args += @("--filter", $Filter) }
        if ($Coverage) { $args += @("--collect", "XPlat Code Coverage") }
        Invoke-Checked "dotnet" $args
    }
}

if ($Frontend) {
    $pkg = Get-Content (Join-Path $RepoRoot "web\package.json") -Raw
    if ($pkg -notmatch '"test"\s*:') {
        Write-WarnMsg "No frontend test script found; skipping"
    } else {
        Write-Step "Running frontend tests"
        Push-Location (Join-Path $RepoRoot "web")
        try {
            $args = @("test", "--", "--run")
            if ($Filter) { $args += @("-t", $Filter) }
            Invoke-Checked "npm" $args
        } finally {
            Pop-Location
        }
    }
}

Write-Ok "Tests complete"

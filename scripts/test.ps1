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

# Filled in the -StartInfra branch after Import-DotEnv; empty/$false when it is not used.
$script:TestDbHost = ""
$script:TestDbPort = ""
$script:TestDbUser = ""
$script:TestDbPassword = ""
$script:TestDbName = ""
$script:TestConnectionPublished = $false

if ($All -or (-not $Unit -and -not $Integration -and -not $Frontend)) {
    $Unit = $true; $Integration = $true; $Frontend = $true
}

# Hide the password before printing a connection string.
function Hide-DbPassword([string]$ConnectionString) {
    return ($ConnectionString -replace '(?i)(Password=)[^;]*', '$1***')
}

# Compose creates only POSTGRES_DB (default `autoposter`); the integration suite
# runs against $script:TestDbName, so create it once if it is missing. Idempotent:
# a second run finds the database and does nothing.
function Ensure-TestDatabase {
    $compose = Get-ComposeFile

    # `compose up -d` returns before the server accepts connections; wait for the
    # healthcheck equivalent instead of failing on the first psql attempt.
    Write-Step "Waiting for PostgreSQL to accept connections"
    $ready = $false
    for ($attempt = 1; $attempt -le 60; $attempt++) {
        & docker compose -f $compose exec -T postgres pg_isready -U $script:TestDbUser -d postgres *> $null
        if ($LASTEXITCODE -eq 0) { $ready = $true; break }
        Start-Sleep -Seconds 2
    }
    if (-not $ready) {
        throw "PostgreSQL did not become ready within 120 seconds"
    }

    Write-Step "Ensuring test database '$($script:TestDbName)' exists"
    $exists = & docker compose -f $compose exec -T postgres `
        psql -U $script:TestDbUser -d postgres -tAc "SELECT 1 FROM pg_database WHERE datname='$($script:TestDbName)'"
    if ($LASTEXITCODE -ne 0) {
        throw "Cannot query PostgreSQL in the postgres container; is the compose stack up?"
    }

    if ([string]::IsNullOrWhiteSpace(($exists -join ""))) {
        & docker compose -f $compose exec -T postgres createdb -U $script:TestDbUser $script:TestDbName
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to create test database '$($script:TestDbName)' as role '$($script:TestDbUser)'"
        }
        Write-Ok "Test database '$($script:TestDbName)' created"
    } else {
        Write-Ok "Test database '$($script:TestDbName)' already exists"
    }
}

# The connection string is only useful to host-run tests if compose publishes
# the postgres port. deploy/docker-compose.yml deliberately does not (see the
# deploy README security checklist), so warn instead of promising a dead one.
function Set-TestConnection {
    $compose = Get-ComposeFile

    Write-Step "Checking whether PostgreSQL is reachable from the host"
    $mapping = & docker compose -f $compose port postgres 5432
    if ($LASTEXITCODE -ne 0) {
        throw "Cannot inspect the published postgres port; is the compose stack up?"
    }

    # `docker compose port` prints nothing or `:0` when the port is not published.
    $joined = ($mapping -join "`n").Trim()
    $published = if ($joined -match ':(\d+)$') { [int]$Matches[1] } else { 0 }

    if ($published -le 0) {
        $script:TestConnectionPublished = $false
        Write-WarnMsg "PostgreSQL port 5432 is not published by deploy/docker-compose.yml"
        Write-WarnMsg "The compose file is production-oriented and intentionally publishes no postgres/redis ports; do not add them there."
        Write-WarnMsg "Database '$($script:TestDbName)' exists inside the postgres container, but host-run tests cannot reach $($script:TestDbHost):$($script:TestDbPort)."
        Write-WarnMsg "Run the tests inside the compose network, or use Testcontainers; a published port is only possible via a local dev override."
        return
    }

    $script:TestConnectionPublished = $true
    $connection = "Host=$($script:TestDbHost);Port=$($script:TestDbPort);Database=$($script:TestDbName);Username=$($script:TestDbUser);Password=$($script:TestDbPassword)"
    [Environment]::SetEnvironmentVariable("DATABASE__CONNECTIONSTRING", $connection, "Process")
    [Environment]::SetEnvironmentVariable("REDIS__CONNECTION", "$($script:TestDbHost):6379", "Process")
    Write-Ok "PostgreSQL is published as '$($mapping -join ", ")'; DATABASE__CONNECTIONSTRING is exported for host-run tests"
}

if ($StartInfra) {
    Write-Step "Starting infrastructure for integration tests"
    & "$PSScriptRoot\infra-up.ps1"
    Import-DotEnv

    # Single source for createdb and the exported connection string. Defaults
    # match deploy/docker-compose.yml and .env.example.
    $script:TestDbHost = if ($env:POSTGRES_HOST) { $env:POSTGRES_HOST } else { "localhost" }
    $script:TestDbPort = if ($env:POSTGRES_PORT) { $env:POSTGRES_PORT } else { "5432" }
    $script:TestDbUser = if ($env:POSTGRES_USER) { $env:POSTGRES_USER } else { "autoposter" }
    $script:TestDbPassword = if ($env:POSTGRES_PASSWORD) { $env:POSTGRES_PASSWORD } else { "change_me" }
    $script:TestDbName = if ($env:TEST_DATABASE_NAME) { $env:TEST_DATABASE_NAME } else { "autoposter_test" }

    Ensure-TestDatabase
    Set-TestConnection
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

if ($StartInfra) {
    Write-Step "Test environment summary"
    Write-Host "  database:   $($script:TestDbName) (compose postgres container)"
    if ($script:TestConnectionPublished) {
        Write-Host "  connection: $(Hide-DbPassword $env:DATABASE__CONNECTIONSTRING)"
    } else {
        Write-WarnMsg "connection: not exported - postgres port is not published (host tests cannot reach the database)"
    }
}

Write-Ok "Tests complete"

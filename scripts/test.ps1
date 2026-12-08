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

# Filled in the -StartInfra branch after Import-DotEnv; empty when it is not used.
$script:TestDbHost = ""
$script:TestDbPort = ""
$script:TestDbUser = ""
$script:TestDbPassword = ""
$script:TestDbName = ""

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

# `docker compose port` prints a host mapping like `0.0.0.0:15432` (one line per
# address family) or nothing/`:0` when the port is not published. Return the host
# port, or the fallback when the output cannot be parsed as a port.
function Read-PublishedPort {
    param($Mapping, [string]$Fallback = "")
    $joined = ($Mapping -join "`n").Trim()
    if ([string]::IsNullOrWhiteSpace($joined)) { return "" }
    $port = $joined.Substring($joined.LastIndexOf(":") + 1).Trim()
    if ($port -eq "0") { return "" }
    if ($port -match '^\d+$') { return $port }
    return $Fallback
}

# The connection strings are only useful to host-run tests if compose publishes
# the corresponding port. deploy/docker-compose.yml deliberately does not (see
# the deploy README security checklist), so warn instead of promising dead ones.
function Set-TestConnection {
    $compose = Get-ComposeFile

    Write-Step "Checking whether PostgreSQL is reachable from the host"
    $mapping = & docker compose -f $compose port postgres 5432
    if ($LASTEXITCODE -ne 0) {
        throw "Cannot inspect the published postgres port; is the compose stack up?"
    }

    $pgPort = Read-PublishedPort $mapping $script:TestDbPort
    if ([string]::IsNullOrWhiteSpace($pgPort)) {
        Write-WarnMsg "PostgreSQL port 5432 is not published by deploy/docker-compose.yml"
        Write-WarnMsg "The compose file is production-oriented and intentionally publishes no postgres/redis ports; do not add them there."
        Write-WarnMsg "Database '$($script:TestDbName)' exists inside the postgres container, but host-run tests cannot reach $($script:TestDbHost):$($script:TestDbPort)."
        Write-WarnMsg "Run the tests inside the compose network, or use Testcontainers; a published port is only possible via a local dev override."
    } else {
        $connection = "Host=$($script:TestDbHost);Port=$pgPort;Database=$($script:TestDbName);Username=$($script:TestDbUser);Password=$($script:TestDbPassword)"
        [Environment]::SetEnvironmentVariable("DATABASE__CONNECTIONSTRING", $connection, "Process")
        Write-Ok "PostgreSQL is published on host port $pgPort; DATABASE__CONNECTIONSTRING is exported for host-run tests"
    }

    Write-Step "Checking whether Redis is reachable from the host"
    $redisMapping = & docker compose -f $compose port redis 6379
    if ($LASTEXITCODE -ne 0) {
        throw "Cannot inspect the published redis port; is the compose stack up?"
    }

    $redisPort = Read-PublishedPort $redisMapping "6379"
    if ([string]::IsNullOrWhiteSpace($redisPort)) {
        Write-WarnMsg "Redis port 6379 is not published by deploy/docker-compose.yml; REDIS__CONNECTION is not exported"
    } else {
        [Environment]::SetEnvironmentVariable("REDIS__CONNECTION", "$($script:TestDbHost):$redisPort", "Process")
        Write-Ok "Redis is published on host port $redisPort; REDIS__CONNECTION is exported"
    }
}

if ($StartInfra) {
    Write-Step "Starting infrastructure for integration tests"
    & "$PSScriptRoot\infra-up.ps1"
    Import-DotEnv

    # `.env` carries container-network values (Host=postgres, redis:6379). Drop them
    # so the summary and the tests see only what this run actually exports.
    [Environment]::SetEnvironmentVariable("DATABASE__CONNECTIONSTRING", $null, "Process")
    [Environment]::SetEnvironmentVariable("REDIS__CONNECTION", $null, "Process")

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
    if ($env:DATABASE__CONNECTIONSTRING) {
        Write-Host "  connection: $(Hide-DbPassword $env:DATABASE__CONNECTIONSTRING)"
    } else {
        Write-WarnMsg "connection: not exported - postgres port is not published (host tests cannot reach the database)"
    }
    if ($env:REDIS__CONNECTION) {
        Write-Host "  redis:      $($env:REDIS__CONNECTION)"
    } else {
        Write-WarnMsg "redis: not exported - redis port is not published (host tests cannot reach it)"
    }
}

Write-Ok "Tests complete"

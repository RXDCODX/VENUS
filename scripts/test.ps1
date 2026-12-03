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

if ($StartInfra) {
    Write-Step "Starting infrastructure for integration tests"
    & "$PSScriptRoot\infra-up.ps1"
    Import-DotEnv
    [Environment]::SetEnvironmentVariable("DATABASE__CONNECTIONSTRING", "Host=localhost;Database=autoposter_test;Username=autoposter;Password=autoposter", "Process")
    [Environment]::SetEnvironmentVariable("REDIS__CONNECTION", "localhost:6379", "Process")
}

if ($Unit -or $Integration) {
    $projects = @()
    if ($Unit) { $projects += "tests/BooruAutoposter.UnitTests/BooruAutoposter.UnitTests.csproj" }
    if ($Integration) { $projects += "tests/BooruAutoposter.IntegrationTests/BooruAutoposter.IntegrationTests.csproj" }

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

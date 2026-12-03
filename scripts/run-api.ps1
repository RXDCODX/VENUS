<#
.SYNOPSIS
Run the .NET API in development mode.
#>
param(
    [string]$Project = "src/BooruAutoposter.Api/BooruAutoposter.Api.csproj",
    [string]$Configuration = "Debug",
    [switch]$NoBuild,
    [switch]$Background
)

. "$PSScriptRoot\_common.ps1"
Set-Location $RepoRoot
Import-DotEnv

Assert-Command "dotnet"

$args = @("run", "--project", $Project, "-c", $Configuration)
if ($NoBuild) { $args += "--no-build" }

Write-Step "Starting API ($Project)"
if ($Background) {
    $p = Start-Process -FilePath "dotnet" -ArgumentList $args -PassThru -WindowStyle Hidden
    Write-Ok "API started in background (PID $($p.Id))"
} else {
    & dotnet @args
}

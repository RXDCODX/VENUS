<#
.SYNOPSIS
Publish backend and frontend artifacts, optionally build Docker image.
#>
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [string]$Output = "publish",
    [switch]$Docker,
    [string]$Tag = "latest",
    [switch]$Frontend = $true,
    [switch]$Backend = $true
)

. "$PSScriptRoot\_common.ps1"
Set-Location $RepoRoot

$outRoot = Join-Path $RepoRoot $Output
if (Test-Path $outRoot) { Remove-Item -Recurse -Force $outRoot }
New-Item -ItemType Directory -Path $outRoot | Out-Null

if ($Backend) {
    Write-Step "Publishing API ($Configuration)"
    $apiOut = Join-Path $outRoot "api"
    Invoke-Checked "dotnet" @("publish", "src/BooruAutoposter.Api/BooruAutoposter.Api.csproj", "-c", $Configuration, "-o", $apiOut, "/p:UseAppHost=false")
}

if ($Frontend) {
    Write-Step "Building frontend"
    Push-Location (Join-Path $RepoRoot "web")
    try {
        Invoke-Checked "npm" @("run", "build")
    } finally {
        Pop-Location
    }
    $webOut = Join-Path $outRoot "web"
    New-Item -ItemType Directory -Path $webOut | Out-Null
    Copy-Item -Recurse -Force (Join-Path $RepoRoot "web\dist\*") $webOut
}

if ($Docker) {
    Assert-Command "docker"
    Write-Step "Building Docker image booru-autoposter:$Tag"
    Invoke-Checked "docker" @("build", "-t", "booru-autoposter:$Tag", ".")
}

Write-Ok "Published to $outRoot"
if ($Docker) { Write-Ok "Docker image booru-autoposter:$Tag built" }

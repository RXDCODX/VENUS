# Shared helpers for scripts/*.ps1
$Global:RepoRoot = Split-Path -Parent $PSScriptRoot

function Write-Step([string]$Message) { Write-Host "==> $Message" -ForegroundColor Cyan }
function Write-Ok([string]$Message) { Write-Host "OK: $Message" -ForegroundColor Green }
function Write-WarnMsg([string]$Message) { Write-Host "WARN: $Message" -ForegroundColor Yellow }
function Write-ErrMsg([string]$Message) { Write-Host "ERROR: $Message" -ForegroundColor Red }

function Test-Command([string]$Name) {
    $cmd = Get-Command $Name -ErrorAction SilentlyContinue
    if (-not $cmd) { return $false }
    return $true
}

function Assert-Command([string]$Name) {
    if (-not (Test-Command $Name)) {
        throw "Required command '$Name' is not available in PATH."
    }
}

function Invoke-Checked {
    param(
        [string]$FilePath,
        [string[]]$ArgumentList = @()
    )
    & $FilePath @ArgumentList
    if ($LASTEXITCODE -ne 0) {
        throw "Command failed (exit $LASTEXITCODE): $FilePath $($ArgumentList -join ' ')"
    }
}

function Import-DotEnv {
    param([string]$Path = (Join-Path $RepoRoot ".env"))
    if (-not (Test-Path $Path)) { return }
    Get-Content $Path | ForEach-Object {
        $line = $_.Trim()
        if ($line -eq "" -or $line.StartsWith("#")) { return }
        $idx = $line.IndexOf("=")
        if ($idx -lt 1) { return }
        $key = $line.Substring(0, $idx).Trim()
        $val = $line.Substring($idx + 1).Trim()
        if ($val.StartsWith('"') -and $val.EndsWith('"')) { $val = $val.Substring(1, $val.Length - 2) }
        if ($val.StartsWith("'") -and $val.EndsWith("'")) { $val = $val.Substring(1, $val.Length - 2) }
        [Environment]::SetEnvironmentVariable($key, $val, "Process")
    }
}

function Get-ComposeFile { return (Join-Path $RepoRoot "deploy\docker-compose.yml") }

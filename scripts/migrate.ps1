<#
.SYNOPSIS
EF Core migration helpers (add/update/bundle/remove).
#>
param(
    [ValidateSet("add", "update", "bundle", "remove", "script")]
    [string]$Action = "update",
    [string]$Name = "",
    [string]$Project = "src/VENUS.Infrastructure/VENUS.Infrastructure.csproj",
    [string]$Startup = "src/VENUS.Api/VENUS.Api.csproj",
    [string]$OutputDir = "Data/Migrations",
    [string]$Output = "efbundle"
)

. "$PSScriptRoot\_common.ps1"
Set-Location $RepoRoot
Import-DotEnv

Assert-Command "dotnet"

# dotnet-ef теперь локальный инструмент (.config/dotnet-tools.json), а не
# глобальный: без restore манифеста `dotnet ef` не существует. Restore
# идемпотентен и в сеть не ходит, если пакет уже в кэше.
Write-Step "Restoring local dotnet tools"
Invoke-Checked "dotnet" @("tool", "restore")

$common = @("--project", $Project, "--startup-project", $Startup)

switch ($Action) {
    "add" {
        if (-not $Name) { throw "Provide -Name for migration" }
        Write-Step "Adding migration '$Name'"
        Invoke-Checked "dotnet" (@("ef", "migrations", "add", $Name) + $common + @("--output-dir", $OutputDir))
    }
    "update" {
        Write-Step "Applying migrations"
        Invoke-Checked "dotnet" (@("ef", "database", "update") + $common)
    }
    "bundle" {
        Write-Step "Creating migration bundle"
        Invoke-Checked "dotnet" (@("ef", "migrations", "bundle") + $common + @("-o", $Output))
    }
    "remove" {
        Write-Step "Removing last migration"
        Invoke-Checked "dotnet" (@("ef", "migrations", "remove") + $common)
    }
    "script" {
        Write-Step "Generating SQL script"
        Invoke-Checked "dotnet" (@("ef", "migrations", "script") + $common + @("-o", "migrations.sql"))
    }
}
Write-Ok "Migration action '$Action' complete"

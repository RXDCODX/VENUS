param(
  [string]$Host = "localhost",
  [int]$Port = 5432,
  [string]$Database = "autoposter",
  [string]$User = "autoposter",
  [string]$OutDir = "./backups"
)

$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$ts = Get-Date -Format "yyyyMMdd-HHmmss"
$file = Join-Path $OutDir "autoposter-$ts.dump"

Write-Host "Creating backup: $file"
# Requires pg_dump in PATH and PGPASSWORD env var set
& pg_dump -h $Host -p $Port -U $User -d $Database -Fc -f $file
if ($LASTEXITCODE -ne 0) { throw "pg_dump failed with exit code $LASTEXITCODE" }
Write-Host "Backup created: $file"
Write-Host "Verify restore periodically: pg_restore --clean --if-exists -h <host> -U <user> -d <scratch_db> $file"

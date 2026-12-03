<#
.SYNOPSIS
Check API health endpoints.
#>
param(
    [string]$BaseUrl = "http://localhost:8080"
)

. "$PSScriptRoot\_common.ps1"

foreach ($path in @("/health/live", "/health/ready")) {
    $url = "$BaseUrl$path"
    try {
        $resp = Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 5
        Write-Ok "$path -> $($resp.StatusCode)"
    } catch {
        Write-ErrMsg "$path -> $($_.Exception.Message)"
    }
}

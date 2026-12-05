<#
.SYNOPSIS
    Runs the browser suite against a real API and a real database.

.DESCRIPTION
    E2E is not part of `dotnet test`: it needs a browser, a running API and a tenant with
    an administrator. This script assembles those three and leaves nothing running.

    Prerequisites, once per machine:
        scripts/dev-db.ps1 · scripts/dev-cert.ps1 · npx playwright install chromium

.EXAMPLE
    ./scripts/e2e.ps1
#>
[CmdletBinding()]
param(
    [string] $Email = 'admin@acme.test',
    [string] $Password = 'Cantera.2026!',
    [string] $Slug = 'acme',
    [string] $Project = 'chromium'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$connection = 'Host=localhost;Port=5432;Database=cantera;Username=cantera;Password=cantera'

Write-Host 'Building the client...' -ForegroundColor Cyan
Push-Location (Join-Path $root 'web')
try {
    npm run build
}
finally {
    Pop-Location
}

Write-Host 'Clearing the rows earlier runs left behind...' -ForegroundColor Cyan
$reset = Join-Path $PSScriptRoot 'reset-dev-data.sql'
& cmd /c "docker exec -i cantera-postgres psql -U cantera -d cantera -v ON_ERROR_STOP=1 < `"$reset`""
if ($LASTEXITCODE -ne 0) {
    throw 'The suite could not clear the rows of its earlier runs. Is cantera-postgres up?'
}

Write-Host 'Repairing the catalogues the flows read...' -ForegroundColor Cyan
$env:ConnectionStrings__Default = $connection
& dotnet run --project (Join-Path $root 'src/Cantera.Worker') --no-build -- --seed-catalogues --slug $Slug
if ($LASTEXITCODE -ne 0) { throw 'The catalogue seed failed.' }

Write-Host 'Starting the API on https://cantera.local:7080...' -ForegroundColor Cyan
$env:ConnectionStrings__Default = $connection
# The suite owns this database; applying the migrations keeps a new schema (tenant_host) present
# without a separate step before the browser starts.
$env:Database__MigrateOnStart = 'true'
# TEN-05: the browser suite runs against a fresh, unlicensed install whose vendor key is the
# development key committed beside it. The activation test writes the file to this path.
$licenseDir = Join-Path $env:TEMP 'cantera-e2e-license'
New-Item -ItemType Directory -Force -Path $licenseDir | Out-Null
$licensePath = Join-Path $licenseDir 'license.json'
Remove-Item $licensePath -Force -ErrorAction SilentlyContinue
$env:License__Path = $licensePath
$env:License__PublicKey = (Get-Content (Join-Path $root 'scripts/license/dev-public.txt') -Raw).Trim()
# IAM-09 is enforced in production; the browser suite runs with it off so the older specs keep
# signing in with a password. mfa.spec.ts covers the flows of an account that already has a factor.
$env:Auth__MfaRequiredForAdministrators = 'false'
# The directory callback must return to the preview the browser is on, not to the TLS port the proxy
# targets; the provider redirect and the exchange use the same value.
$env:Auth__Oidc__RedirectBase = 'http://localhost:4173'
$api = Start-Process dotnet -ArgumentList "run --project src/Cantera.Api --no-build" `
    -WorkingDirectory $root -PassThru -WindowStyle Hidden `
    -RedirectStandardOutput (Join-Path $env:TEMP 'cantera-e2e-api.log') `
    -RedirectStandardError (Join-Path $env:TEMP 'cantera-e2e-api.err.log')

try {
    $ready = $false
    for ($attempt = 0; $attempt -lt 30; $attempt++) {
        Start-Sleep -Seconds 1
        & curl.exe -s -o NUL --resolve cantera.local:7080:127.0.0.1 https://cantera.local:7080/api/v1/health/ready
        if ($LASTEXITCODE -eq 0) { $ready = $true; break }
    }

    if (-not $ready) {
        Write-Host 'The API did not answer readiness. Log:' -ForegroundColor Red
        Get-Content (Join-Path $env:TEMP 'cantera-e2e-api.log') -ErrorAction SilentlyContinue | Select-Object -Last 20
        throw 'API not ready'
    }

    Write-Host 'Running Playwright...' -ForegroundColor Cyan
    $env:CANTERA_E2E_EMAIL = $Email
    $env:CANTERA_E2E_PASSWORD = $Password
    $env:CANTERA_E2E_SLUG = $Slug

    Push-Location (Join-Path $root 'web')
    try {
        npx playwright test --project=$Project
        $exit = $LASTEXITCODE
    }
    finally {
        Pop-Location
    }

    if ($exit -ne 0) { throw "Playwright failed with exit code $exit" }
}
finally {
    Get-CimInstance Win32_Process -Filter "name='Cantera.Api.exe'" -ErrorAction SilentlyContinue |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
    Get-CimInstance Win32_Process -Filter "name='dotnet.exe'" -ErrorAction SilentlyContinue |
        Where-Object { $_.CommandLine -like '*Cantera.Api*' } |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
    Write-Host 'Stopped the API.' -ForegroundColor Green
}



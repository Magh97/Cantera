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
$ownerConnection = 'Host=localhost;Port=5432;Database=cantera;Username=cantera;Password=cantera'
$appConnection = 'Host=localhost;Port=5432;Database=cantera;Username=cantera_app;Password=cantera'
$compose = Join-Path $root 'docker-compose.yml'

# S-04: Compose requires the three secrets at interpolation time even when only the oidc/keycloak
# profile is raised. The browser suite never brings up the db/app services, so placeholders are
# enough to let the keycloak service start; a real deployment sets unique values.
if (-not $env:CANTERA_DB_PASSWORD) { $env:CANTERA_DB_PASSWORD = 'e2e-owner-not-used' }
if (-not $env:CANTERA_APP_PASSWORD) { $env:CANTERA_APP_PASSWORD = 'e2e-runtime-not-used' }
if (-not $env:CANTERA_SIGNING_KEY) { $env:CANTERA_SIGNING_KEY = 'e2e-signing-not-used-0123456789abcdef' }

# Compose writes progress to stderr; with Stop preference PowerShell turns that into a
# NativeCommandError. The profile is infrastructure, so its exit code is what matters.
function Invoke-OidcCompose {
    param([string[]] $Arguments)

    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & docker compose -f $compose --profile oidc @Arguments | Out-Null
        return $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previous
    }
}

Write-Host 'Building the client...' -ForegroundColor Cyan
Push-Location (Join-Path $root 'web')
try {
    npm run build
}
finally {
    Pop-Location
}

Write-Host 'Repairing the catalogues the flows read...' -ForegroundColor Cyan
$env:ConnectionStrings__Default = $ownerConnection
& dotnet run --project (Join-Path $root 'src/Cantera.Worker') --no-build -- --seed-catalogues --slug $Slug
if ($LASTEXITCODE -ne 0) { throw 'The catalogue seed failed.' }

Write-Host 'Clearing the rows earlier runs left behind...' -ForegroundColor Cyan
$reset = Join-Path $PSScriptRoot 'reset-dev-data.sql'
& cmd /c "docker exec -i cantera-postgres psql -U cantera -d cantera -v ON_ERROR_STOP=1 < `"$reset`""
if ($LASTEXITCODE -ne 0) {
    throw 'The suite could not clear the rows of its earlier runs. Is cantera-postgres up?'
}

# The browser suite also exercises the tenant policy: the API runs as cantera_app, not as the owner.
Write-Host 'Applying the runtime role...' -ForegroundColor Cyan
$role = Join-Path $PSScriptRoot 'dev/app-role.sql'
& cmd /c "docker exec -i cantera-postgres psql -U cantera -d cantera -v ON_ERROR_STOP=1 < `"$role`""
if ($LASTEXITCODE -ne 0) {
    throw 'The runtime role could not be applied. Is cantera-postgres up?'
}

# T-138: a real issuer for the directory spec. The oidc profile is not part of the product; the
# suite brings it up, waits for discovery and stops it at the end.
Write-Host 'Starting the real directory (Keycloak, oidc profile)...' -ForegroundColor Cyan
if ((Invoke-OidcCompose @('up', '-d', 'keycloak')) -ne 0) { throw 'Keycloak could not start.' }

Write-Host 'Starting the API on https://cantera.local:7080...' -ForegroundColor Cyan
$env:ConnectionStrings__Default = $appConnection
# S-03: migrations were applied by --seed-catalogues (owner); the API service runs as cantera_app
# and its configuration carries no owner credential.
Remove-Item Env:ConnectionStrings__Owner -ErrorAction SilentlyContinue
$env:Database__MigrateOnStart = 'false'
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
# The browser suite signs in from one address hundreds of times in a minute; the production
# default stays at 120/min and the suite raises it so a test is not a rate-limit test.
$env:Auth__RateLimit__PermitLimit = '2000'
# S-11. The browser suite is not a rate-limit test either: raise the per-user search, report,
# export and upload ceilings the same way the login ceiling is raised.
$env:RateLimit__Search__PermitLimit = '2000'
$env:RateLimit__Reports__PermitLimit = '2000'
$env:RateLimit__Exports__PermitLimit = '2000'
$env:RateLimit__Uploads__PermitLimit = '2000'
# S-09. The browser suite runs a local Keycloak over http://localhost:8082; production keeps the
# loopback escape hatch off and requires https for every directory URL.
$env:Auth__Oidc__AllowInsecureLoopback = 'true'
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

    # The directory spec is skipped unless the issuer answers; discovery is the cheapest proof
    # that the realm finished importing.
    $issuer = 'http://localhost:8082/realms/cantera'
    $directoryReady = $false
    for ($attempt = 0; $attempt -lt 60; $attempt++) {
        & curl.exe -s -o NUL --fail "$issuer/.well-known/openid-configuration"
        if ($LASTEXITCODE -eq 0) { $directoryReady = $true; break }
        Start-Sleep -Seconds 2
    }

    if (-not $directoryReady) { throw 'Keycloak did not answer discovery within 120 seconds.' }
    $env:CANTERA_E2E_KEYCLOAK = '1'
    $env:CANTERA_E2E_KEYCLOAK_ISSUER = $issuer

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
    Invoke-OidcCompose @('stop', 'keycloak') | Out-Null
}



<#
.SYNOPSIS
    Builds the image, seeds the certificate volume and raises the stack.

.DESCRIPTION
    Development and hosted-mode only: the on-premise install is one binary and one service
    (ADR-0001). The certificate is copied into a named volume because bind mounts are not
    available in every Docker Desktop setup, and because a private key should not be an image
    layer. Provisioning runs only when the tenant does not exist, so the command is safe to
    repeat.

.EXAMPLE
    ./scripts/docker-up.ps1
    ./scripts/docker-up.ps1 -SkipBuild
    ./scripts/docker-up.ps1 -SkipMfa     # local exploration: the administrator enters without a second factor
#>
[CmdletBinding()]
param(
    [switch] $SkipBuild,
    [switch] $SkipMfa,
    [string] $Slug = 'acme',
    [string] $Email = 'admin@acme.test',
    [string] $Password = 'Cantera.2026!'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root

try {
    if (-not $SkipBuild) {
        Write-Host 'Building cantera:dev...' -ForegroundColor Cyan
        docker build --tag cantera:dev .
        if ($LASTEXITCODE -ne 0) { throw 'docker build failed' }
    }

    # Cast the switch to a string, so the value the container reads is 'true' or 'false' and not
    # an empty variable that the policy would treat as its secure default.
    $env:CANTERA_MFA_REQUIRED_FOR_ADMINISTRATORS = if ($SkipMfa) { 'false' } else { 'true' }
    if ($SkipMfa) {
        Write-Host 'Second factor off (IAM-09): administrators sign in with a password only.' -ForegroundColor Yellow
    }

    $pfx = Join-Path $root 'certs/cantera.local.pfx'
    if (-not (Test-Path $pfx)) { throw "Missing $pfx. Run scripts/dev-cert.ps1 first." }

    Write-Host 'Seeding the certificate volume...' -ForegroundColor Cyan
    docker volume create cantera-certs | Out-Null
    $seed = docker create --name cantera-cert-seed --volume cantera-certs:/certs cantera:dev
    docker cp $pfx "cantera-cert-seed:/certs/cantera.local.pfx"
    docker rm cantera-cert-seed | Out-Null

    Write-Host 'Starting the database...' -ForegroundColor Cyan
    # The allowlist is built from the address this machine actually has, so opening the app
    # from a phone by IP does not answer 400 from host filtering.
    $route = Get-NetRoute -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue |
        Sort-Object RouteMetric |
        Select-Object -First 1
    $lan = if ($route) {
        Get-NetIPAddress -InterfaceIndex $route.InterfaceIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue |
            Where-Object { $_.IPAddress -notlike '169.254.*' } |
            Select-Object -First 1 -ExpandProperty IPAddress
    }
    $env:CANTERA_ALLOWED_HOSTS = "localhost;cantera.local;127.0.0.1$(if ($lan) { ";$lan" })"

    docker compose up --detach --wait db

    Write-Host 'Starting the application...' -ForegroundColor Cyan
    docker compose up --detach app

    $ready = $false
    for ($attempt = 0; $attempt -lt 40; $attempt++) {
        Start-Sleep -Seconds 1
        & curl.exe -s -o NUL --insecure https://127.0.0.1:443/api/v1/health/ready
        if ($LASTEXITCODE -eq 0) { $ready = $true; break }
    }
    if (-not $ready) {
        Write-Host 'The application did not answer readiness. Last log lines:' -ForegroundColor Red
        docker compose logs app --tail 20
        throw 'app not ready'
    }

    $tenants = docker compose exec -T db psql --username cantera --dbname cantera --tuples-only --no-align `
        --command "select count(*) from tenant where slug = '$Slug';"
    if ([int]($tenants | Select-Object -First 1) -eq 0) {
        Write-Host 'Provisioning the tenant...' -ForegroundColor Cyan
        docker compose --profile seed run --rm provision
    }

    Write-Host ''
    Write-Host "Ready: https://localhost/api/v1/health/version" -ForegroundColor Green
    if ($lan) { Write-Host "       https://$lan/api/v1/health/version  (from another device on this network)" }
    Write-Host "Sign in with $Email / $Password (or the credentials you passed)."
    Write-Host 'Stop it with: docker compose down'
}
finally {
    Pop-Location
}

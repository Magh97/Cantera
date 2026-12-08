# Refreshes the demo tenant: role, reset and curated seed.
#
#   .\scripts\demo\refresh.ps1                 # reseed an existing demo tenant (daily)
#   .\scripts\demo\refresh.ps1 -Provision      # first run: create the tenant, then seed
#
# It uses the owner role (`cantera`) through the local PostgreSQL container. The application
# runtime should use `cantera_app`, created by role.sql, so RLS is enforced.
[CmdletBinding()]
param(
    [string] $Slug = 'demo',
    [string] $HostName = 'demo.localhost',
    [string] $Email = 'demo@cantera.test',
    [string] $Password = 'Cantera.2026!',
    [string] $Container = 'cantera-postgres',
    [string] $Connection = 'Host=localhost;Port=5432;Database=cantera;Username=cantera;Password=cantera',
    [switch] $Provision
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$demo = Join-Path $root 'scripts/demo'

function Invoke-Sql {
    param([string] $File)

    cmd /c "docker exec -i $Container psql -U cantera -d cantera -v ON_ERROR_STOP=1 < ""$File"""
    if ($LASTEXITCODE -ne 0) {
        throw "psql failed for $File"
    }
}

if ($Provision) {
    Write-Host "Provisioning tenant '$Slug'..." -ForegroundColor Cyan
    $env:ConnectionStrings__Default = $Connection
    & dotnet run --project (Join-Path $root 'src/Cantera.Worker') --no-build -- `
        --provision --slug $Slug --email $Email --password $Password --host $HostName `
        --name 'Administrador' --legal-name 'Cantera Demo'
    if ($LASTEXITCODE -ne 0) {
        Write-Host 'Provision did not complete (the tenant may already exist). Continuing to seed.' -ForegroundColor Yellow
    }
}

Write-Host 'Creating the application role (idempotent)...' -ForegroundColor Cyan
Invoke-Sql (Join-Path $demo 'role.sql')

Write-Host "Resetting and seeding tenant '$Slug'..." -ForegroundColor Cyan
Invoke-Sql (Join-Path $demo 'seed.sql')

Write-Host "Demo '$Slug' refreshed." -ForegroundColor Green
Write-Host "  Host: $HostName (and 127.0.0.1)" -ForegroundColor DarkGray
Write-Host "  Login: $Email / $Password" -ForegroundColor DarkGray

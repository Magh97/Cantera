<#
.SYNOPSIS
    Starts the local PostgreSQL 18 the development host uses.

.DESCRIPTION
    Docker runs on the developer machine only. The client's host gets a native
    PostgreSQL service and no Docker at all (ADR-0001). The container listens on
    5432 and matches the connection string in appsettings.Development.json.

.EXAMPLE
    ./scripts/dev-db.ps1
    ./scripts/dev-db.ps1 -Recreate
#>
[CmdletBinding()]
param(
    [string] $ContainerName = 'cantera-postgres',
    [int] $Port = 5432,
    [switch] $Recreate
)

$ErrorActionPreference = 'Stop'

if ($Recreate) {
    docker rm --force $ContainerName 2>$null | Out-Null
}

$running = docker ps --filter "name=^/$ContainerName$" --filter 'status=running' --format '{{.Names}}'
if ($running -eq $ContainerName) {
    Write-Host "PostgreSQL is already running in $ContainerName." -ForegroundColor Green
    return
}

$exists = docker ps --all --filter "name=^/$ContainerName$" --format '{{.Names}}'
if ($exists -eq $ContainerName) {
    Write-Host "Starting the existing container $ContainerName..."
    docker start $ContainerName | Out-Null
}
else {
    Write-Host "Creating PostgreSQL 18 in $ContainerName on port $Port..."
    # PostgreSQL 18 keeps its data under /var/lib/postgresql/18/docker, so the mount
    # point is the parent directory. Mounting .../data is what the image rejects.
    docker run --detach `
        --name $ContainerName `
        --env POSTGRES_DB=cantera `
        --env POSTGRES_USER=cantera `
        --env POSTGRES_PASSWORD=cantera `
        --publish "$($Port):5432" `
        --volume cantera-postgres-data:/var/lib/postgresql `
        postgres:18-alpine | Out-Null
}

Write-Host 'Waiting for PostgreSQL to accept connections...'
$ready = $false
for ($attempt = 0; $attempt -lt 30; $attempt++) {
    docker exec $ContainerName pg_isready --username cantera --dbname cantera 2>$null | Out-Null
    if ($LASTEXITCODE -eq 0) { $ready = $true; break }
    Start-Sleep -Seconds 1
}

if (-not $ready) { throw 'PostgreSQL did not become ready within 30 seconds.' }

Write-Host 'Ready: Host=localhost;Port=5432;Database=cantera;Username=cantera' -ForegroundColor Green

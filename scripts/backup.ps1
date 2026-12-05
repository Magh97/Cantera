<#
.SYNOPSIS
    Backs up the database and the storage directory, prunes old copies and writes a line to the log.

.DESCRIPTION
    SYS-02. The dump is `pg_dump -Fc`, the storage directory is copied next to it, and a dump
    without its storage is treated as half a backup (OPERATIONS.md section 4.1). Retention is
    30 dailies plus the last copy of each of the last 12 months.

    On a client host PostgreSQL is installed natively and `pg_dump` is on the PATH. On a
    development machine the database lives in Docker, so the script uses the container's
    `pg_dump` and copies the file out. Same format either way.

.EXAMPLE
    ./scripts/backup.ps1
    ./scripts/backup.ps1 -Destination D:\Backups\cantera -Retention 30
#>
[CmdletBinding()]
param(
    [string] $Destination,
    [int] $Retention = 30,
    [int] $MonthlyRetention = 12,
    [string] $Container = 'cantera-postgres',
    [string] $ConnectionString = $env:ConnectionStrings__Default
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

if (-not $Destination) {
    $Destination = if ($env:CANTERA_BACKUP_DIR) { $env:CANTERA_BACKUP_DIR } else { Join-Path $root 'backups' }
}

New-Item -ItemType Directory -Force -Path $Destination | Out-Null

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$dump = Join-Path $Destination "cantera-$stamp.dump"
$connection = if ($ConnectionString) { $ConnectionString } else { 'Host=localhost;Port=5432;Database=cantera;Username=cantera;Password=cantera' }

# The connection string is read here and turned into libpq variables, so the password never
# travels as a command-line argument where another local user could read it from the process list.
$parts = @{}
foreach ($pair in ($connection -split ';')) {
    $kv = $pair -split '=', 2
    if ($kv.Count -eq 2) { $parts[$kv[0].Trim().ToLowerInvariant()] = $kv[1].Trim() }
}

function Get-Part([hashtable] $Map, [string] $Key, [string] $Default) {
    if ($Map.ContainsKey($Key) -and $Map[$Key]) { return $Map[$Key] }
    return $Default
}

$env:PGHOST = Get-Part $parts 'host' 'localhost'
$env:PGPORT = Get-Part $parts 'port' '5432'
$env:PGDATABASE = Get-Part $parts 'database' 'cantera'
$env:PGUSER = Get-Part $parts 'username' 'cantera'
$env:PGPASSWORD = Get-Part $parts 'password' ''

Write-Host "Backing up $($env:PGDATABASE) on $($env:PGHOST):$($env:PGPORT) to $Destination..." -ForegroundColor Cyan
$started = Get-Date

$native = Get-Command pg_dump -ErrorAction SilentlyContinue
if ($native) {
    & pg_dump --format=custom --no-owner --no-privileges --file=$dump
    if ($LASTEXITCODE -ne 0) { throw "pg_dump failed with exit code $LASTEXITCODE" }
}
elseif (Get-Command docker -ErrorAction SilentlyContinue) {
    $running = docker ps --filter "name=^/$Container$" --filter 'status=running' --format '{{.Names}}'
    if ($running -ne $Container) { throw "pg_dump is not on the PATH and $Container is not running." }

    $remote = "/tmp/cantera-$stamp.dump"
    docker exec $Container pg_dump --format=custom --no-owner --no-privileges --file=$remote --username=$($env:PGUSER) --dbname=$($env:PGDATABASE)
    if ($LASTEXITCODE -ne 0) { throw "docker exec pg_dump failed with exit code $LASTEXITCODE" }

    docker cp "$($Container):$remote" $dump | Out-Null
    docker exec $Container rm -f $remote | Out-Null
}
else {
    throw 'Neither pg_dump nor docker is available. Install PostgreSQL client tools on this host.'
}

# The storage directory is part of the backup, not a detail of it.
$storageRoot = $env:Storage__Root
if ($storageRoot -and (Test-Path $storageRoot)) {
    $storageTarget = Join-Path $Destination "storage-$stamp"
    Copy-Item -Path $storageRoot -Destination $storageTarget -Recurse -Force
    Write-Host "Storage copied to $storageTarget"
}
else {
    Write-Host 'No storage directory configured; the walking skeleton stores nothing yet.' -ForegroundColor Yellow
}

$elapsed = (Get-Date) - $started
$sizeMb = [math]::Round((Get-Item $dump).Length / 1MB, 2)

# Retention: the last N dailies, plus the last copy of each of the last M months.
$dumps = Get-ChildItem -Path $Destination -Filter 'cantera-*.dump' | Sort-Object LastWriteTime -Descending
$keep = [System.Collections.Generic.HashSet[string]]::new()
foreach ($item in ($dumps | Select-Object -First $Retention)) { [void]$keep.Add($item.FullName) }
foreach ($item in ($dumps | Group-Object { $_.LastWriteTime.ToString('yyyy-MM') } | Sort-Object Name -Descending | Select-Object -First $MonthlyRetention)) {
    [void]$keep.Add(($item.Group | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName)
}
$pruned = 0
foreach ($item in $dumps) {
    if (-not $keep.Contains($item.FullName)) {
        Remove-Item -Force $item.FullName
        $pruned++
    }
}

$logLine = '{0}  dump={1}  size={2} MB  duration={3:N1}s  pruned={4}  storage={5}' -f `
    (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), (Split-Path $dump -Leaf), $sizeMb, $elapsed.TotalSeconds, $pruned, ($(if ($storageRoot -and (Test-Path $storageRoot)) { 'yes' } else { 'none' }))
Add-Content -Path (Join-Path $Destination 'backup.log') -Value $logLine
Write-Host $logLine -ForegroundColor Green


<#
.SYNOPSIS
    Restores a dump into a clean PostgreSQL instance, timed, and records the rehearsal.

.DESCRIPTION
    SYS-03 and NFR-3.1. A restore rehearsed into the database it came from proves very little:
    the tables are already there. This script starts a second, empty PostgreSQL 18, restores
    the dump into it, counts the rows recovered and appends the measurement to the log that
    OPERATIONS.md section 4.4 keeps.

.EXAMPLE
    ./scripts/restore.ps1
    ./scripts/restore.ps1 -Dump D:\Backups\cantera-20261125-1200.dump -KeepInstance
#>
[CmdletBinding()]
param(
    [string] $Dump,
    [string] $BackupDirectory,
    [string] $Container = 'cantera-restore',
    [int] $Port = 5433,
    [switch] $KeepInstance
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

if (-not $BackupDirectory) {
    $BackupDirectory = if ($env:CANTERA_BACKUP_DIR) { $env:CANTERA_BACKUP_DIR } else { Join-Path $root 'backups' }
}

if (-not $Dump) {
    $Dump = Get-ChildItem -Path $BackupDirectory -Filter 'cantera-*.dump' |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1 -ExpandProperty FullName
}

if (-not $Dump -or -not (Test-Path $Dump)) {
    throw "No dump found in $BackupDirectory. Run scripts/backup.ps1 first."
}

$dumpSize = [math]::Round((Get-Item $Dump).Length / 1MB, 2)
$tables = @('tenant', 'user_account', 'role', 'user_role', 'refresh_token', 'audit_log')

Write-Host "Rehearsing a restore of $(Split-Path $Dump -Leaf) ($dumpSize MB) into a clean PostgreSQL..." -ForegroundColor Cyan

docker rm --force $Container 2>$null | Out-Null
docker run --detach --name $Container `
    --env POSTGRES_PASSWORD=restore `
    --env POSTGRES_DB=cantera `
    --publish "$($Port):5432" `
    postgres:18-alpine | Out-Null

try {
    $ready = $false
    for ($attempt = 0; $attempt -lt 60; $attempt++) {
        docker exec $Container pg_isready --username postgres --dbname cantera 2>$null | Out-Null
        if ($LASTEXITCODE -eq 0) { $ready = $true; break }
        Start-Sleep -Seconds 1
    }
    if (-not $ready) { throw 'The clean instance did not become ready.' }

    docker cp $Dump "$($Container):/tmp/restore.dump" | Out-Null

    $started = Get-Date
    docker exec $Container pg_restore --username=postgres --dbname=cantera --no-owner --no-privileges --exit-on-error /tmp/restore.dump
    if ($LASTEXITCODE -ne 0) { throw "pg_restore failed with exit code $LASTEXITCODE" }
    $elapsed = (Get-Date) - $started

    # Row counts are the proof the data arrived, not just that the command exited zero.
    $counts = @{}
    foreach ($table in $tables) {
        $value = docker exec $Container psql --username=postgres --dbname=cantera --tuples-only --no-align --command "select count(*) from $table;"
        $counts[$table] = [int]($value | Select-Object -First 1)
    }

    $rows = ($tables | ForEach-Object { $value = 0; if ($counts.ContainsKey($_)) { $value = $counts[$_] }; "$value $_" }) -join ' · '
    $logLine = '{0}  dump={1}  size={2} MB  duration={3:N1}s  rows={4}' -f `
        (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), (Split-Path $Dump -Leaf), $dumpSize, $elapsed.TotalSeconds, $rows

    Add-Content -Path (Join-Path $BackupDirectory 'restore.log') -Value $logLine
    Write-Host $logLine -ForegroundColor Green
    Write-Host "RTO target is 8 h; this rehearsal took $([math]::Round($elapsed.TotalSeconds, 1)) s." -ForegroundColor Green
}
finally {
    if (-not $KeepInstance) {
        docker rm --force $Container 2>$null | Out-Null
        Write-Host "Removed the clean instance $Container."
    }
    else {
        Write-Host "Left $Container running on port $Port for inspection."
    }
}

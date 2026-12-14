<#
.SYNOPSIS
    Rolls a host back to the previous binary and the dump taken before the update.

.DESCRIPTION
    SYS-05. A rollback is a data-loss operation by definition: everything written after the dump is
    gone. The script states the window from the dump's name, stops the service, restores the dump,
    swaps the binary folder for the previous package (keeping the failed one), optionally restores
    storage, starts the service and waits for /health/version to answer with the version in the
    previous package's manifest.

    The dump is restored with pg_restore when it is on the PATH, or through the PostgreSQL container
    (docker cp + docker exec) on a development machine.

.EXAMPLE
    ./scripts/rollback.ps1 -PreviousPath artifacts/win-x64 -TargetPath C:\Cantera -ServiceName Cantera
    ./scripts/rollback.ps1 -BackupFile backups/cantera-20261205-120000.dump `
        -PreviousPath artifacts/win-x64 -TargetPath artifacts/rehearsal/current `
        -HealthUrl https://localhost:7443/api/v1/health -Executable Cantera.Api.exe
#>
[CmdletBinding()]
param(
    [string] $BackupFile,
    [Parameter(Mandatory)] [string] $PreviousPath,
    [Parameter(Mandatory)] [string] $TargetPath,
    [string] $ServiceName,
    [string] $ConnectionString = $env:ConnectionStrings__Default,
    [string] $HealthUrl = 'https://localhost/api/v1/health',
    [string] $Container = 'cantera-postgres',
    [string] $StorageBackup,
    [string] $StoragePath = $env:Storage__Root,
    [string] $Executable = 'Cantera.Api.exe',
    [switch] $SkipDatabase
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$started = Get-Date

$PreviousPath = (Resolve-Path $PreviousPath).Path
$manifestPath = Join-Path $PreviousPath 'manifest.json'

if (-not (Test-Path $manifestPath)) {
    throw "The previous package has no manifest at $manifestPath; it cannot declare the version to verify."
}

$manifest = Get-Content $manifestPath -Raw | ConvertFrom-Json
$version = $manifest.version

if (-not $BackupFile) {
    $BackupFile = Get-ChildItem (Join-Path $root 'backups') -Filter 'cantera-*.dump' -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1 -ExpandProperty FullName
}

if (-not $SkipDatabase -and (-not $BackupFile -or -not (Test-Path $BackupFile))) {
    throw 'No dump to restore. Pass -BackupFile or run scripts/backup.ps1 first.'
}

$window = 'unknown'
if ($BackupFile -and (Test-Path $BackupFile)) {
    $taken = if ((Split-Path $BackupFile -Leaf) -match '^cantera-(\d{8})-(\d{6})\.dump$') {
        [datetime]::ParseExact("$($Matches[1])$($Matches[2])", 'yyyyMMddHHmmss', $null)
    }
    else {
        # A dump renamed by hand still states its instant by its file timestamp.
        (Get-Item $BackupFile).LastWriteTime
    }

    $lost = (Get-Date) - $taken
    $window = "$($taken.ToString('yyyy-MM-dd HH:mm:ss')) ($([math]::Round($lost.TotalMinutes)) minutes before the rollback)"
}

Write-Host "Rollback to version $version (schema $($manifest.schema))." -ForegroundColor Yellow
Write-Host "Everything written after the dump is lost: $window" -ForegroundColor Yellow

$durations = [ordered]@{}

function Step([string] $Name, [scriptblock] $Body) {
    $stepStarted = Get-Date
    & $Body
    $durations[$Name] = [math]::Round(((Get-Date) - $stepStarted).TotalSeconds, 1)
}

if ($ServiceName) {
    Step 'stop' {
        Stop-Service -Name $ServiceName -ErrorAction SilentlyContinue
        $service = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
        if ($service) {
            $service.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(60))
        }
    }
}

if (-not $SkipDatabase) {
    $parts = @{}
    foreach ($pair in ($ConnectionString -split ';')) {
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

    Step 'restore' {
        # The reset emits NOTICE lines on stderr (the cascade count). PowerShell treats a native
        # stderr line as an error under Stop, so this block decides by exit code, not by prompt.
        $ErrorActionPreference = 'Continue'
        $reset = 'drop schema public cascade; create schema public;'
        $native = Get-Command pg_restore -ErrorAction SilentlyContinue

        if ($native) {
            & psql --dbname=$($env:PGDATABASE) --command $reset
            if ($LASTEXITCODE -ne 0) { throw "psql could not reset the schema (exit $LASTEXITCODE)" }

            & pg_restore --no-owner --no-privileges --dbname=$($env:PGDATABASE) $BackupFile
            if ($LASTEXITCODE -ne 0) { throw "pg_restore failed with exit code $LASTEXITCODE" }
            return
        }

        $running = docker ps --filter "name=^/$Container$" --filter 'status=running' --format '{{.Names}}'
        if ($running -ne $Container) {
            throw "pg_restore is not on the PATH and $Container is not running."
        }

        docker exec $Container psql --username=$($env:PGUSER) --dbname=$($env:PGDATABASE) --command $reset
        if ($LASTEXITCODE -ne 0) { throw "psql could not reset the schema (exit $LASTEXITCODE)" }

        $remote = "/tmp/cantera-rollback-$([guid]::NewGuid().ToString('N')).dump"
        docker cp $BackupFile "$($Container):$remote" | Out-Null
        docker exec $Container pg_restore --no-owner --no-privileges `
            --username=$($env:PGUSER) --dbname=$($env:PGDATABASE) $remote
        $code = $LASTEXITCODE
        docker exec $Container rm -f $remote | Out-Null
        if ($code -ne 0) { throw "docker exec pg_restore failed with exit code $code" }
    }
}

Step 'swap' {
    $TargetPath = [System.IO.Path]::GetFullPath($TargetPath)
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'

    if (Test-Path $TargetPath) {
        # Copy, not move: a stopped service can still hold a handle for a moment, and a move that
        # fails halfway leaves an install nobody can start. The failed tree stays for forensics.
        $failed = "$TargetPath.failed-$stamp"
        New-Item -ItemType Directory -Force -Path $failed | Out-Null
        Copy-Item -Path (Join-Path $TargetPath '*') -Destination $failed -Recurse -Force
    }

    New-Item -ItemType Directory -Force -Path $TargetPath | Out-Null
    Copy-Item -Path (Join-Path $PreviousPath '*') -Destination $TargetPath -Recurse -Force
}

if ($StorageBackup) {
    if (-not $StoragePath) {
        throw 'A storage backup was given but StoragePath is empty.'
    }

    Step 'storage' {
        New-Item -ItemType Directory -Force -Path $StoragePath | Out-Null
        Copy-Item -Path (Join-Path $StorageBackup '*') -Destination $StoragePath -Recurse -Force
    }
}

Step 'start' {
    if ($ServiceName) {
        Start-Service -Name $ServiceName
        return
    }

    $exe = Join-Path $TargetPath $Executable
    if (-not (Test-Path $exe)) {
        throw "No service name and no $exe in $TargetPath. Start the previous binary by hand and check $HealthUrl."
    }

    Start-Process -FilePath $exe -WorkingDirectory $TargetPath | Out-Null
}

Step 'health' {
    $deadline = (Get-Date).AddSeconds(120)
    $healthy = $false

    while ((Get-Date) -lt $deadline) {
        $body = & curl.exe --insecure --silent "$HealthUrl/version" 2>$null

        if ($LASTEXITCODE -eq 0 -and $body) {
            try {
                $reported = $body | ConvertFrom-Json
                if ($reported.version -eq $version) {
                    & curl.exe --insecure --silent --fail "$HealthUrl/ready" | Out-Null
                    if ($LASTEXITCODE -eq 0) {
                        $healthy = $true
                        break
                    }
                }
            }
            catch {
                # The service is still binding; try again.
            }
        }

        Start-Sleep -Seconds 2
    }

    if (-not $healthy) {
        throw "The previous binary did not answer $HealthUrl with version $version within 120 seconds."
    }
}

$elapsed = [math]::Round(((Get-Date) - $started).TotalSeconds, 1)
$summary = "version=$version schema=$($manifest.schema) total=${elapsed}s " +
    (($durations.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)s" }) -join ' ')

Write-Host $summary -ForegroundColor Green
Write-Host "Data-loss window: $window" -ForegroundColor Yellow

$logDirectory = Join-Path $root 'backups'
New-Item -ItemType Directory -Force -Path $logDirectory | Out-Null
Add-Content -Path (Join-Path $logDirectory 'rollback.log') -Value "$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')  $summary  window=$window"

<#
.SYNOPSIS
    Rehearses the Windows service install with real services, temporary names and a scratch database.

.DESCRIPTION
    T-145. Runs install.ps1 from a published package with two temporary Windows services and a
    temporary backup task, verifies the services are running, the worker depends on the API,
    /health/version answers with the manifest version, provisioning works and the packaged worker
    writes its signed audit digest. Stops and removes everything it created unless -Keep is passed.

    This script registers Windows services and must run from an elevated PowerShell.

.EXAMPLE
    ./scripts/rehearse-windows-services.ps1 `
        -Package artifacts/cantera-1.2.0-win-x64.zip `
        -ConnectionString "Host=localhost;Port=5432;Database=cantera_rehearsal;Username=cantera_owner;Password=rehearsal-owner-2026" `
        -CertificatePassword cantera-dev
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Package,
    [Parameter(Mandatory)] [string] $ConnectionString,
    [string] $CertificatePath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'certs/cantera.local.pfx'),
    [string] $CertificatePassword = $env:CANTERA_CERTIFICATE_PASSWORD,
    [string] $RootPath = (Join-Path $env:ProgramData ("CanteraRehearsal-" + (Get-Date -Format 'yyyyMMdd-HHmmss'))),
    [string] $ServiceName = 'CanteraRehearsal',
    [string] $WorkerServiceName = 'CanteraRehearsal.Worker',
    [string] $BackupTaskName = 'Cantera rehearsal backup',
    [string] $TenantSlug = 'rehearsal',
    [int] $TlsPort = 7443,
    [switch] $SkipBackupTask,
    [switch] $Keep
)

$ErrorActionPreference = 'Stop'
$started = Get-Date

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'This rehearsal registers Windows services; run it from an elevated PowerShell (Run as administrator).'
}

if ([string]::IsNullOrWhiteSpace($CertificatePassword)) {
    throw 'Pass -CertificatePassword or set CANTERA_CERTIFICATE_PASSWORD.'
}

if (-not (Test-Path $CertificatePath)) {
    throw "The certificate is not at $CertificatePath."
}

$packagePath = (Resolve-Path $Package).Path
if ([string]::IsNullOrWhiteSpace($RootPath)) {
    throw 'The rehearsal needs a working directory.'
}

foreach ($name in @($ServiceName, $WorkerServiceName)) {
    if (Get-Service -Name $name -ErrorAction SilentlyContinue) {
        throw "Service '$name' already exists. Choose another -ServiceName or remove it first."
    }
}

if (-not $SkipBackupTask -and (Get-ScheduledTask -TaskName $BackupTaskName -ErrorAction SilentlyContinue)) {
    throw "Task '$BackupTaskName' already exists. Choose another -BackupTaskName or use -SkipBackupTask."
}

if (Test-Path $RootPath) {
    throw "The rehearsal directory already exists: $RootPath. Choose a new -RootPath."
}

New-Item -ItemType Directory -Force -Path $RootPath | Out-Null
$work = (Resolve-Path $RootPath).Path
$provisioned = $false

try {
    if ($packagePath.EndsWith('.zip', [StringComparison]::OrdinalIgnoreCase)) {
        Expand-Archive -Path $packagePath -DestinationPath $work -Force
    }
    else {
        Copy-Item -Path (Join-Path $packagePath '*') -Destination $work -Recurse -Force
    }

    $manifestPath = Join-Path $work 'manifest.json'
    $installScript = Join-Path $work 'scripts/install.ps1'
    $workerExe = Join-Path $work 'worker/Cantera.Worker.exe'
    if (-not (Test-Path $manifestPath) -or -not (Test-Path $installScript) -or -not (Test-Path $workerExe)) {
        throw 'The package is incomplete: manifest.json, scripts/install.ps1 or worker/Cantera.Worker.exe is missing.'
    }

    $manifest = Get-Content $manifestPath -Raw | ConvertFrom-Json
    New-Item -ItemType Directory -Force -Path (Join-Path $work 'certs') | Out-Null
    Copy-Item $CertificatePath -Destination (Join-Path $work 'certs/cantera.local.pfx') -Force

    $runtimeBytes = New-Object byte[] 32
    $runtimeRandom = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $runtimeRandom.GetBytes($runtimeBytes) } finally { $runtimeRandom.Dispose() }
    $runtimePassword = [Convert]::ToBase64String($runtimeBytes)
    $adminPassword = 'Rehearsal.' + [Guid]::NewGuid().ToString('N') + '!1'

    Write-Host "Installing version $($manifest.version) (schema $($manifest.schema)) with services $ServiceName and $WorkerServiceName..." -ForegroundColor Cyan
    $installArgs = @{
        PublishPath          = $work
        ServiceName          = $ServiceName
        WorkerServiceName    = $WorkerServiceName
        DisplayName          = 'Cantera rehearsal'
        TenantSlug           = $TenantSlug
        CertificatePath      = 'certs/cantera.local.pfx'
        CertificatePassword  = $CertificatePassword
        StoragePath          = 'data/storage'
        LicensePath          = 'license/license.json'
        ConnectionString     = $ConnectionString
        RuntimePassword      = $runtimePassword
        TlsPort              = $TlsPort
        BackupTaskName       = $BackupTaskName
    }
    if ($SkipBackupTask) { $installArgs['SkipBackupTask'] = $true }

    & $installScript @installArgs

    $apiService = Get-Service -Name $ServiceName -ErrorAction Stop
    $workerService = Get-Service -Name $WorkerServiceName -ErrorAction Stop
    if ($apiService.Status -ne 'Running' -or $workerService.Status -ne 'Running') {
        throw "Services are not running: API=$($apiService.Status), worker=$($workerService.Status)."
    }

    $dependsOn = @($workerService.ServicesDependedOn | ForEach-Object { $_.Name })
    if ($dependsOn -notcontains $ServiceName) {
        throw "The worker service does not depend on $ServiceName."
    }

    $readyRaw = & curl.exe --fail --insecure --silent "https://localhost:$TlsPort/api/v1/health/ready"
    if ($LASTEXITCODE -ne 0 -or -not $readyRaw) {
        throw "The API did not answer https://localhost:$TlsPort/api/v1/health/ready."
    }

    if (-not $SkipBackupTask) {
        $task = Get-ScheduledTask -TaskName $BackupTaskName -ErrorAction Stop
        if (-not $task) {
            throw "The backup task '$BackupTaskName' was not registered."
        }
    }

    $previousOwner = $env:ConnectionStrings__Owner
    try {
        $env:ConnectionStrings__Owner = $ConnectionString
        $provisionOutput = & $workerExe --provision --slug $TenantSlug --email "admin@$TenantSlug.test" `
            --password $adminPassword --name 'Administrador' --legal-name 'Cantera Rehearsal'
        if ($LASTEXITCODE -ne 0) {
            throw "Provisioning failed with exit code $LASTEXITCODE."
        }
    }
    finally {
        $env:ConnectionStrings__Owner = $previousOwner
    }

    $provisionText = $provisionOutput -join "`n"
    if ($provisionText -notmatch 'Tenant id:\s*([0-9a-fA-F-]{36})') {
        throw "The provisioning output did not report the tenant id: $provisionText"
    }
    $tenantId = $Matches[1]
    $provisioned = $true

    $healthRaw = & curl.exe --fail --insecure --silent "https://localhost:$TlsPort/api/v1/health/version"
    if ($LASTEXITCODE -ne 0 -or -not $healthRaw) {
        throw "The API did not answer https://localhost:$TlsPort/api/v1/health/version after provisioning."
    }

    $health = $healthRaw | ConvertFrom-Json
    if ($health.version -ne $manifest.version -or $health.migration -ne $manifest.schema) {
        throw "Unexpected health payload: $healthRaw"
    }

    Restart-Service -Name $WorkerServiceName -Force
    $digestDirectory = Join-Path $work ("data/storage/.audit-digests/" + $tenantId.Replace('-', ''))
    $deadline = (Get-Date).AddSeconds(30)
    $digest = $null
    while ((Get-Date) -lt $deadline) {
        if (Test-Path $digestDirectory) {
            $digest = Get-ChildItem $digestDirectory -Filter '*.json' -ErrorAction SilentlyContinue | Select-Object -First 1
            if ($digest) { break }
        }
        Start-Sleep -Milliseconds 500
    }
    if (-not $digest) {
        throw "The worker service did not write an audit digest under $digestDirectory within 30 seconds."
    }

    $total = ((Get-Date) - $started).TotalSeconds
    $taskSummary = if ($SkipBackupTask) { 'backup task skipped' } else { "backup task '$BackupTaskName' registered" }
    Write-Host ("Rehearsal OK in {0:N1} s: services {1} and {2} running, worker depends on API, version {3}, schema {4}, {5}, digest {6}." -f `
        $total, $ServiceName, $WorkerServiceName, $manifest.version, $manifest.schema, $taskSummary, $digest.Name) -ForegroundColor Green
}
finally {
    if ($Keep) {
        Write-Host "Kept the rehearsal at $work; services and task were left in place." -ForegroundColor Yellow
    }
    else {
        foreach ($name in @($WorkerServiceName, $ServiceName)) {
            $service = Get-Service -Name $name -ErrorAction SilentlyContinue
            if ($service) {
                Stop-Service -Name $name -Force -ErrorAction SilentlyContinue
                for ($attempt = 0; $attempt -lt 20; $attempt++) {
                    $current = Get-Service -Name $name -ErrorAction SilentlyContinue
                    if (-not $current -or $current.Status -eq 'Stopped') { break }
                    Start-Sleep -Milliseconds 500
                }
                & sc.exe delete $name | Out-Null
            }
        }

        if (-not $SkipBackupTask) {
            Unregister-ScheduledTask -TaskName $BackupTaskName -Confirm:$false -ErrorAction SilentlyContinue
        }

        for ($attempt = 0; $attempt -lt 10; $attempt++) {
            if (-not (Test-Path $work)) { break }
            try {
                Remove-Item $work -Recurse -Force -ErrorAction Stop
            }
            catch {
                Start-Sleep -Milliseconds 500
            }
        }
        if (Test-Path $work) {
            Write-Host "The rehearsal directory could not be fully removed: $work" -ForegroundColor Yellow
        }
        if ($provisioned) {
            Write-Host "The scratch database still carries tenant '$TenantSlug'; drop it when done." -ForegroundColor Yellow
        }
    }
}

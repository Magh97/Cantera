<#
.SYNOPSIS
    Installs the packaged API and worker as Windows services, with their configuration and folders.

.DESCRIPTION
    SYS-06. The package carries the API, the worker, wwwroot, manifest.json and the operational
    scripts. This script reads the manifest, creates or refreshes cantera_app (the NOSUPERUSER
    NOBYPASSRLS runtime role) with a generated password, writes appsettings.Production.json next to
    the binaries (the runtime connection, the owner connection for migrations and administrative
    commands, the certificate, the storage root, the tenant and the signing key), registers Cantera
    and Cantera.Worker, a daily backup task, starts the API and waits for /health/version before
    starting the worker.

    Run as an administrator. The certificate must be in certs/ and PostgreSQL must be reachable.
    -ValidateOnly checks the package and prints the plan without touching the service table.

.EXAMPLE
    ./scripts/install.ps1 -PublishPath C:\Cantera -CertificatePassword cantera-dev `
        -ConnectionString "Host=localhost;Port=5432;Database=cantera;Username=cantera;Password=cantera"
    ./scripts/install.ps1 -PublishPath C:\Cantera -ValidateOnly
    # -RuntimePassword overrides the generated password for cantera_app.
#>
[CmdletBinding()]
param(
    [string] $PublishPath = '.',
    [string] $ServiceName = 'Cantera',
    [string] $WorkerServiceName = 'Cantera.Worker',
    [string] $DisplayName = 'Cantera recruitment',
    [string] $Account,
    [string] $ConnectionString = 'Host=localhost;Port=5432;Database=cantera;Username=cantera;Password=cantera',
    [string] $TenantSlug = 'acme',
    [string] $CertificatePath = 'certs/cantera.local.pfx',
    [string] $CertificatePassword = '',
    [string] $StoragePath = 'data/storage',
    [string] $LicensePath = 'license/license.json',
    [string] $SigningKey,
    [string] $RuntimePassword,
    [int] $TlsPort = 443,
    [string] $BackupTaskName = 'Cantera backup',
    [switch] $SkipBackupTask,
    [switch] $NoServices,
    [switch] $ValidateOnly
)

$ErrorActionPreference = 'Stop'
$publish = (Resolve-Path $PublishPath).Path
$api = Join-Path $publish 'Cantera.Api.exe'
$worker = Join-Path $publish 'worker/Cantera.Worker.exe'
$manifestPath = Join-Path $publish 'manifest.json'

if (-not (Test-Path $api)) { throw "Not found: $api. Point -PublishPath at the extracted package." }
if (-not (Test-Path $worker)) { throw "Not found: $worker. The package must carry the worker." }
if (-not (Test-Path $manifestPath)) { throw "Not found: $manifestPath. The package is incomplete." }

$manifest = Get-Content $manifestPath -Raw | ConvertFrom-Json

function Assert-NotDevelopmentPassword {
    param([string] $Connection)

    if ($Connection -match '(?i)(?:Password|Pwd)\s*=\s*"?cantera"?\s*(?:;|$)') {
        throw 'The connection string uses the development database password. Set a unique password for the owner before installing.'
    }
}

Assert-NotDevelopmentPassword -Connection $ConnectionString

$certificate = if ([System.IO.Path]::IsPathRooted($CertificatePath)) { $CertificatePath } else { Join-Path $publish $CertificatePath }
if (-not (Test-Path $certificate)) {
    throw "The certificate is not at $certificate. Install it before the service (OPERATIONS.md step 7)."
}

$storage = if ([System.IO.Path]::IsPathRooted($StoragePath)) { $StoragePath } else { Join-Path $publish $StoragePath }
$license = if ([System.IO.Path]::IsPathRooted($LicensePath)) { $LicensePath } else { Join-Path $publish $LicensePath }
$backups = Join-Path $publish 'data/backups'

if (-not $SigningKey) {
    $existingConfig = Join-Path $publish 'appsettings.Production.json'
    if (Test-Path $existingConfig) {
        try { $SigningKey = (Get-Content $existingConfig -Raw | ConvertFrom-Json).Auth.SigningKey } catch { }
    }

    if (-not $SigningKey) {
        $bytes = New-Object byte[] 32
        $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
        try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
        $SigningKey = [Convert]::ToBase64String($bytes)
    }
}

if (-not $RuntimePassword) {
    $bytes = New-Object byte[] 32
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    $RuntimePassword = [Convert]::ToBase64String($bytes)
}

Write-Host "Package: version $($manifest.version), schema $($manifest.schema), runtime $($manifest.runtime)" -ForegroundColor Cyan

if ($ValidateOnly) {
    Write-Host 'Validation only. The install would:'
    Write-Host "  create or refresh the runtime role cantera_app (NOSUPERUSER NOBYPASSRLS)"
    Write-Host "  apply the pending migrations with the owner connection"
    Write-Host "  write  $publish\appsettings.Production.json (runtime connection only)"
    Write-Host "  create $storage, $backups and $(Split-Path $license -Parent)"
    Write-Host "  register $ServiceName (API) and $WorkerServiceName (worker) for tenant $TenantSlug"
    if (-not $SkipBackupTask) { Write-Host "  register the backup task '$BackupTaskName' (daily at 02:00)" }
    Write-Host "  start the API and wait for https://localhost:$TlsPort/api/v1/health/version"
    return
}

# S-03. Create or refresh cantera_app and apply the pending migrations before the service starts.
# The owner connection is passed only through the worker environment and is removed before the API
# starts, so no child process inherits it and it is never written to the service configuration.
$previousConnection = $env:ConnectionStrings__Default
$previousRuntimePassword = $env:CANTERA_RUNTIME_PASSWORD
$previousRuntimeFile = $env:CANTERA_RUNTIME_CONNECTION_FILE
$runtimeFile = Join-Path ([System.IO.Path]::GetTempPath()) ("cantera-runtime-" + [Guid]::NewGuid().ToString('N') + ".txt")
$runtimeConnection = $null

try {
    $env:ConnectionStrings__Default = $ConnectionString
    $env:CANTERA_RUNTIME_PASSWORD = $RuntimePassword
    $env:CANTERA_RUNTIME_CONNECTION_FILE = $runtimeFile

    & $worker '--ensure-runtime-role' | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'The worker could not create the runtime role cantera_app.' }
    if (-not (Test-Path $runtimeFile)) { throw 'The worker did not write the runtime connection string.' }
    $runtimeConnection = (Get-Content $runtimeFile -Raw).Trim()

    & $worker '--migrate' | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'The worker could not apply the database migrations.' }
}
finally {
    $env:ConnectionStrings__Default = $previousConnection
    $env:CANTERA_RUNTIME_PASSWORD = $previousRuntimePassword
    $env:CANTERA_RUNTIME_CONNECTION_FILE = $previousRuntimeFile
    Remove-Item $runtimeFile -Force -ErrorAction SilentlyContinue
}

if (-not $runtimeConnection -or -not $runtimeConnection.StartsWith('Host=')) {
    throw 'The worker did not return the runtime connection string.'
}

Write-Host 'Runtime role cantera_app ready (NOSUPERUSER NOBYPASSRLS) and schema migrated.' -ForegroundColor Green

foreach ($directory in @($storage, $backups, (Split-Path $license -Parent), (Join-Path $publish 'certs'))) {
    New-Item -ItemType Directory -Force -Path $directory | Out-Null
}

$configuration = [ordered]@{
    AllowedHosts      = 'cantera.local;localhost'
    ConnectionStrings = [ordered]@{
        Default = $runtimeConnection
    }
    Tls               = [ordered]@{
        Host                = 'cantera.local'
        Port                = $TlsPort
        CertificatePath     = $certificate
        CertificatePassword = $CertificatePassword
    }
    Database          = [ordered]@{ MigrateOnStart = $false }
    Tenant            = [ordered]@{ Slug = $TenantSlug }
    Auth              = [ordered]@{ SigningKey = $SigningKey }
    Storage           = [ordered]@{ Root = $storage }
    License           = [ordered]@{ Path = $license }
    Logging           = [ordered]@{ LogLevel = [ordered]@{ Default = 'Information'; 'Microsoft.AspNetCore' = 'Warning' } }
}

$configPath = Join-Path $publish 'appsettings.Production.json'
[System.IO.File]::WriteAllText(
    $configPath,
    ($configuration | ConvertTo-Json -Depth 6),
    [System.Text.UTF8Encoding]::new($false))

# The file carries the signing key and the certificate password: only administrators, the system
# and the service account read it.
& icacls $configPath /inheritance:r /grant:r '*S-1-5-32-544:F' '*S-1-5-18:F' | Out-Null
if ($Account) { & icacls $configPath /grant:r "${Account}:R" | Out-Null }
# The operator who installed it keeps read access: an update and the signing-key reuse read this file.
& icacls $configPath /grant:r "$([System.Security.Principal.WindowsIdentity]::GetCurrent().Name):R" | Out-Null

Write-Host "Configuration written to $configPath" -ForegroundColor Green

if ($NoServices) {
    Write-Host 'Starting the API and the worker as processes (no service registered).' -ForegroundColor Cyan

    $apiProcess = Start-Process -FilePath $api -WorkingDirectory $publish -PassThru
    $healthBase = "https://localhost:$TlsPort/api/v1/health"
    $deadline = (Get-Date).AddSeconds(120)
    $healthy = $false

    while ((Get-Date) -lt $deadline) {
        $body = & curl.exe --fail --insecure --silent "$healthBase/ready" 2>$null

        if ($LASTEXITCODE -eq 0 -and $body) {
            $healthy = $true
            break
        }

        Start-Sleep -Seconds 2
    }

    if (-not $healthy) {
        throw "The API did not answer $healthBase/version within 120 seconds."
    }

    $workerProcess = Start-Process -FilePath $worker `
        -ArgumentList '--worker', '--slug', $TenantSlug `
        -WorkingDirectory (Join-Path $publish 'worker') -PassThru

    Write-Host "API PID $($apiProcess.Id), worker PID $($workerProcess.Id). Stop them with Stop-Process." -ForegroundColor Green
    return
}

if (Get-Service -Name $ServiceName -ErrorAction SilentlyContinue) {
    throw "The service '$ServiceName' already exists. Remove it with: sc.exe delete $ServiceName"
}

if (Get-Service -Name $WorkerServiceName -ErrorAction SilentlyContinue) {
    throw "The service '$WorkerServiceName' already exists. Remove it with: sc.exe delete $WorkerServiceName"
}

$credential = if ($Account) { Get-Credential -UserName $Account -Message "Password for $Account" } else { $null }

$apiArguments = @{
    Name           = $ServiceName
    BinaryPathName = "`"$api`" --contentRoot `"$publish`""
    DisplayName    = $DisplayName
    StartupType    = 'Automatic'
}
if ($credential) { $apiArguments['Credential'] = $credential }
New-Service @apiArguments | Out-Null

$workerArguments = @{
    Name           = $WorkerServiceName
    BinaryPathName = "`"$worker`" --worker --slug $TenantSlug"
    DisplayName    = "$DisplayName worker"
    StartupType    = 'Automatic'
}
if ($credential) { $workerArguments['Credential'] = $credential }
New-Service @workerArguments | Out-Null

# The worker waits for the API on boot: the API is what applies a pending migration.
sc.exe config $WorkerServiceName depend= $ServiceName | Out-Null
sc.exe failure $ServiceName reset= 86400 actions= restart/5000/restart/5000/restart/5000 | Out-Null
sc.exe failure $WorkerServiceName reset= 86400 actions= restart/5000/restart/5000/restart/5000 | Out-Null

Write-Host "Registered services '$ServiceName' and '$WorkerServiceName'." -ForegroundColor Green

if (-not $SkipBackupTask) {
    $backupScript = Join-Path $publish 'scripts/backup.ps1'
    if (-not (Test-Path $backupScript)) {
        throw "The package has no $backupScript; run with -SkipBackupTask or extract the full package."
    }

    $taskAction = New-ScheduledTaskAction -Execute 'powershell.exe' `
        -Argument "-NoProfile -ExecutionPolicy Bypass -File `"$backupScript`" -Destination `"$backups`" -ConnectionString `"$ConnectionString`""
    $taskTrigger = New-ScheduledTaskTrigger -Daily -At 2am
    Register-ScheduledTask -TaskName $BackupTaskName -Action $taskAction -Trigger $taskTrigger `
        -User 'SYSTEM' -RunLevel Highest -Force | Out-Null
    Write-Host "Registered scheduled task '$BackupTaskName' (daily at 02:00)." -ForegroundColor Green
}

Start-Service -Name $ServiceName

$deadline = (Get-Date).AddSeconds(120)
$healthy = $false

while ((Get-Date) -lt $deadline) {
    $body = & curl.exe --fail --insecure --silent "https://localhost:$TlsPort/api/v1/health/ready" 2>$null

    if ($LASTEXITCODE -eq 0 -and $body) {
        $healthy = $true
        break
    }

    Start-Sleep -Seconds 2
}

if (-not $healthy) {
    throw 'The API did not answer /health/ready within 120 seconds. Check the service log and the certificate.'
}

Start-Service -Name $WorkerServiceName

Write-Host "API and worker are running (version $($manifest.version))." -ForegroundColor Green
Write-Host 'Next: provision the tenant and its first administrator with worker/Cantera.Worker.exe --provision (OPERATIONS.md), then activate the licence from the Administración screen.'

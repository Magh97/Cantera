<#
.SYNOPSIS
    Registers the published API as a Windows service.

.DESCRIPTION
    One executable, one service (NFR-8.4). The service runs with its content root set
    to the publish folder, because a Windows service starts in System32 and would
    otherwise miss appsettings.json, wwwroot and certs.

    Run as an administrator. The certificate must already be in place and the
    connection string reachable before the service can start (OPERATIONS.md).

.EXAMPLE
    ./scripts/install.ps1 -PublishPath artifacts/win-x64
    ./scripts/install.ps1 -Account "DOMAIN\svc-cantera"
#>
[CmdletBinding()]
param(
    [string] $PublishPath = 'artifacts/win-x64',
    [string] $ServiceName = 'Cantera',
    [string] $DisplayName = 'Cantera recruitment',
    [string] $Account
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$publish = (Resolve-Path (Join-Path $root $PublishPath)).Path
$exe = Join-Path $publish 'Cantera.Api.exe'

if (-not (Test-Path $exe)) {
    throw "Not found: $exe. Run scripts/publish.ps1 first."
}

if (Get-Service -Name $ServiceName -ErrorAction SilentlyContinue) {
    throw "The service '$ServiceName' already exists. Remove it with: sc.exe delete $ServiceName"
}

$binary = "`"$exe`" --contentRoot `"$publish`""
$arguments = @{
    Name           = $ServiceName
    BinaryPathName = $binary
    DisplayName    = $DisplayName
    StartupType    = 'Automatic'
}
if ($Account) { $arguments['Credential'] = (Get-Credential -UserName $Account -Message "Password for $Account") }

New-Service @arguments | Out-Null
Write-Host "Registered service '$ServiceName' -> $binary"

# SYS-02: the daily dump is a scheduled task, not a job inside the service. The worker
# takes the job over when it gains its schedule loop; until then the host guarantees it.
$backupTask = 'Cantera backup'
$taskAction = New-ScheduledTaskAction -Execute 'powershell.exe' `
    -Argument "-NoProfile -ExecutionPolicy Bypass -File `"$root\scripts\backup.ps1`""
$taskTrigger = New-ScheduledTaskTrigger -Daily -At 2am
Register-ScheduledTask -TaskName $backupTask -Action $taskAction -Trigger $taskTrigger `
    -User 'SYSTEM' -RunLevel Highest -Force | Out-Null
Write-Host "Registered scheduled task '$backupTask' (daily at 02:00)."

Start-Service -Name $ServiceName
Write-Host 'Started. Verify with:'
Write-Host "    Invoke-RestMethod https://cantera.local/api/v1/health/live"

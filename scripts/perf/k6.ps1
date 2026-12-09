# Runs one k6 profile. On Windows the native k6 binary is preferred: it is the load generator
# and must stay outside the 4 vCPU / 8 GB given to WSL. Docker is the fallback.
#
#   .\scripts\perf\k6.ps1 reads.js
#   .\scripts\perf\k6.ps1 writes.js -Env @{ DURATION = '2m' }
#   .\scripts\perf\k6.ps1 reports.js -Summary
#   .\scripts\perf\k6.ps1 reads.js -ApiUrl https://192.168.1.50:7080
#
# With WSL, the API on https://localhost:7080 is reachable from Windows through WSL's
# localhost forwarding. The profiles send Host: perf.localhost, so no hosts entry is needed
# for k6. The Docker fallback translates localhost to host.docker.internal; Docker Desktop's
# VM does not always reach a WSL-forwarded port, so native k6 is the reliable path there.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $Profile,
    [string] $ApiUrl = 'https://localhost:7080',
    [hashtable] $Env = @{},
    [string] $Image = 'grafana/k6',
    [switch] $Summary
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$data = Join-Path $root 'perf'
$results = Join-Path $data 'results'
$script = Join-Path $data "k6/$Profile"
$summaryName = [System.IO.Path]::GetFileNameWithoutExtension($Profile) + '.json'

New-Item -ItemType Directory -Force -Path $results | Out-Null

$localK6 = Get-Command k6 -ErrorAction SilentlyContinue

if ($localK6) {
    $arguments = @('run')

    if ($Summary) {
        $arguments += @('--summary-export', (Join-Path $results $summaryName))
    }

    $arguments += @('-e', "API_URL=$ApiUrl", '-e', 'API_HOST=perf.localhost')

    foreach ($key in $Env.Keys) {
        $arguments += @('-e', "$key=$($Env[$key])")
    }

    $arguments += $script
    & $localK6.Source @arguments
    exit $LASTEXITCODE
}

Write-Host 'k6 is not on PATH; using the grafana/k6 image.' -ForegroundColor Yellow

$dockerUrl = $ApiUrl -replace '//localhost', '//host.docker.internal'

if ($dockerUrl -ne $ApiUrl) {
    Write-Host 'Docker runs outside the WSL network; if the API is in WSL, prefer native k6.' -ForegroundColor Yellow
}

$name = 'cantera-k6-' + [guid]::NewGuid().ToString('N').Substring(0, 8)

$arguments = @(
    'create', '--name', $name,
    '--add-host', 'host.docker.internal:host-gateway',
    '--user', 'root',
    '-e', "API_URL=$dockerUrl"
)

foreach ($key in $Env.Keys) {
    $arguments += @('-e', "$key=$($Env[$key])")
}

$run = @('run', "/perf/k6/$Profile")
if ($Summary) {
    $run += @('--summary-export', "/perf/results/$summaryName")
}

$arguments += $Image
$arguments += $run

try {
    & docker @arguments | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "docker create failed for $Profile"
    }

    & docker cp (Join-Path $data '.') "${name}:/perf" | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "docker cp failed for $Profile"
    }

    & docker start -a $name
    $code = $LASTEXITCODE

    if ($Summary) {
        & docker cp "${name}:/perf/results/$summaryName" (Join-Path $results $summaryName) | Out-Null
    }

    exit $code
}
finally {
    & docker rm -f $name | Out-Null
}

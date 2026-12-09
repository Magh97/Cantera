# Runs one k6 profile through the official image without relying on a bind mount.
#
#   .\scripts\perf\k6.ps1 reads.js
#   .\scripts\perf\k6.ps1 writes.js -Env @{ DURATION = '2m' }
#   .\scripts\perf\k6.ps1 reports.js -Summary
#
# The image copies `perf/` into the container with `docker cp`: Docker Desktop on Windows
# mounted the repository subfolder as an empty directory in this environment, and a copy is
# deterministic. The summary JSON (if -Summary) lands in perf/results/.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $Profile,
    [string] $ApiUrl = 'https://host.docker.internal:7080',
    [hashtable] $Env = @{},
    [string] $Image = 'grafana/k6',
    [switch] $Summary
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$data = Join-Path $root 'perf'
$results = Join-Path $data 'results'
$name = 'cantera-k6-' + [guid]::NewGuid().ToString('N').Substring(0, 8)
$summaryName = [System.IO.Path]::GetFileNameWithoutExtension($Profile) + '.json'

New-Item -ItemType Directory -Force -Path $results | Out-Null

$arguments = @(
    'create', '--name', $name,
    '--add-host', 'host.docker.internal:host-gateway',
    '--user', 'root',
    '-e', "API_URL=$ApiUrl"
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

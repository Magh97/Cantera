<#
.SYNOPSIS
    Builds the client and publishes the API as one self-contained binary per runtime.

.DESCRIPTION
    The client is built first and copied next to the binary as wwwroot, because one
    binary serves the SPA and the API (ARCHITECTURE.md section 2). The worker is
    published from the same solution; T-002 unifies it behind the --worker flag.

.EXAMPLE
    ./scripts/publish.ps1
    ./scripts/publish.ps1 -Runtime linux-x64 -Configuration Debug
#>
[CmdletBinding()]
param(
    [string[]] $Runtime = @('win-x64', 'linux-x64'),
    [string] $Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

Write-Host 'Building the client...' -ForegroundColor Cyan
Push-Location (Join-Path $root 'web')
try {
    npm ci
    npm run build
}
finally {
    Pop-Location
}

foreach ($rid in $Runtime) {
    $output = Join-Path $root "artifacts/$rid"
    Write-Host "Publishing $rid to $output..." -ForegroundColor Cyan

    dotnet publish (Join-Path $root 'src/Cantera.Api') `
        --configuration $Configuration `
        --runtime $rid `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:RestorePackagesWithLockFile=false `
        --output $output
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $rid" }

    $wwwroot = Join-Path $output 'wwwroot'
    New-Item -ItemType Directory -Force -Path $wwwroot | Out-Null
    Copy-Item -Path (Join-Path $root 'web/dist/*') -Destination $wwwroot -Recurse -Force

    Write-Host "Done: $output" -ForegroundColor Green
}

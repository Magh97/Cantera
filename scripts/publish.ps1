<#
.SYNOPSIS
    Builds the client, publishes the API and the worker as one self-contained package per runtime,
    and writes the manifest the update procedure reads.

.DESCRIPTION
    The client is built first and copied next to the binary as wwwroot, because one binary serves
    the SPA and the API (ARCHITECTURE.md section 2). The worker is published from its own project and
    travels in the same package under worker/. Each artifact carries manifest.json with the product
    version, the schema migration this binary knows (SYS-04), the runtime and a SHA-256 per file; the
    same tree is zipped as artifacts/cantera-<version>-<rid>.zip.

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

[xml] $props = Get-Content (Join-Path $root 'Directory.Build.props')
$version = ([string] $props.Project.PropertyGroup.Version).Trim()

$schema = Get-ChildItem (Join-Path $root 'src/Cantera.Infrastructure/Persistence/Migrations') -Filter *.cs |
    Where-Object { $_.Name -match '^\d{14}_' -and $_.Name -notlike '*.Designer.cs' } |
    Sort-Object Name -Descending |
    Select-Object -First 1 |
    ForEach-Object { $_.BaseName }

if (-not $schema) { throw 'No migration found; the package cannot declare its schema version.' }

Write-Host "Building the client for $version..." -ForegroundColor Cyan
Push-Location (Join-Path $root 'web')
try {
    npm run build
}
finally {
    Pop-Location
}

foreach ($rid in $Runtime) {
    $output = Join-Path $root "artifacts/$rid"

    # A package never inherits an earlier publish folder: a rehearsal or an installed tree left
    # under artifacts/<rid> could carry appsettings.Production.json with its signing key and
    # owner credentials (S-04). Start from an empty directory.
    if (Test-Path $output) {
        Remove-Item $output -Recurse -Force
    }

    Write-Host "Publishing $rid to $output..." -ForegroundColor Cyan

    dotnet publish (Join-Path $root 'src/Cantera.Api') `
        --configuration $Configuration `
        --runtime $rid `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        --output $output
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $rid" }

    dotnet publish (Join-Path $root 'src/Cantera.Worker') `
        --configuration $Configuration `
        --runtime $rid `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        --output (Join-Path $output 'worker')
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish of the worker failed for $rid" }

    $wwwroot = Join-Path $output 'wwwroot'
    New-Item -ItemType Directory -Force -Path $wwwroot | Out-Null
    Copy-Item -Path (Join-Path $root 'web/dist/*') -Destination $wwwroot -Recurse -Force

    # The host owns its operations: the backup, restore, rollback and install scripts and the
    # runbook travel with the package, so a client does not need the source tree.
    $scriptsTarget = Join-Path $output 'scripts'
    New-Item -ItemType Directory -Force -Path $scriptsTarget | Out-Null
    foreach ($script in @('backup.ps1', 'backup.sh', 'restore.ps1', 'restore.sh', 'rollback.ps1', 'install.ps1', 'install.sh', 'rehearse-windows-services.ps1')) {
        Copy-Item (Join-Path $root "scripts/$script") -Destination $scriptsTarget -Force
    }

    $docsTarget = Join-Path $output 'docs'
    New-Item -ItemType Directory -Force -Path $docsTarget | Out-Null
    Copy-Item (Join-Path $root 'docs/OPERATIONS.md') -Destination $docsTarget -Force

    # The SDK copies appsettings.Development.json with the build output; it carries a development
    # signing key and is removed. A production settings file cannot come from the source tree: if
    # one is present the publish folder was not clean, and it must not travel with its keys (S-04).
    $developmentSettings = Join-Path $output 'appsettings.Development.json'
    if (Test-Path $developmentSettings) {
        Remove-Item $developmentSettings -Force
    }

    $productionSettings = Join-Path $output 'appsettings.Production.json'
    if (Test-Path $productionSettings) {
        Remove-Item $productionSettings -Force
        throw 'The publish output carried appsettings.Production.json; refusing to package a host configuration.'
    }

    $files = Get-ChildItem $output -Recurse -File |
        Where-Object { $_.Name -ne 'manifest.json' } |
        ForEach-Object {
            [pscustomobject]@{
                path   = $_.FullName.Substring($output.Length + 1).Replace('\', '/')
                bytes  = $_.Length
                sha256 = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
            }
        }

    $manifest = [pscustomobject]@{
        product  = 'cantera'
        version  = $version
        schema   = $schema
        runtime  = $rid
        builtAt  = (Get-Date).ToUniversalTime().ToString('o')
        files    = $files
    }

    $manifestPath = Join-Path $output 'manifest.json'
    $manifestText = $manifest | ConvertTo-Json -Depth 5
    [System.IO.File]::WriteAllText($manifestPath, $manifestText, [System.Text.UTF8Encoding]::new($false))

    $zip = Join-Path $root "artifacts/cantera-$version-$rid.zip"
    Compress-Archive -Path (Join-Path $output '*') -DestinationPath $zip -Force

    Write-Host "Done: $output" -ForegroundColor Green
    Write-Host "      $zip" -ForegroundColor Green
}

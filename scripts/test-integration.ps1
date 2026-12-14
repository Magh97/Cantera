<#
.SYNOPSIS
    Runs the integration suite in chunks of test classes.

.DESCRIPTION
    The suite starts one PostgreSQL container per test class. A single process that starts all
    135 containers exhausts Docker Desktop halfway through, so this runner groups the classes,
    runs each group in its own `dotnet test` process and prunes stopped containers between
    chunks. The result is the same suite, without the environment failure.

    -Coverage collects Cobertura from the unit, contract and integration suites and runs
    scripts/coverage/check.py after the last chunk: the Application and Domain line floors in
    thresholds.json are a ratchet, and falling below one fails the run.

    Run it from the repository root with the SDK required by global.json. On a machine that
    cannot resolve that SDK from the repository, pass -WorkingDirectory to a directory where
    `dotnet` resolves the installed SDK (the project path is absolute).

.EXAMPLE
    ./scripts/test-integration.ps1
    ./scripts/test-integration.ps1 -ChunkSize 6
    ./scripts/test-integration.ps1 -NoBuild
    ./scripts/test-integration.ps1 -NoBuild -Coverage
#>
[CmdletBinding()]
param(
    [int] $ChunkSize = 8,
    [string] $WorkingDirectory = '',
    [switch] $NoBuild,
    [switch] $ListOnly,
    [switch] $Coverage
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'tests/Cantera.IntegrationTests/Cantera.IntegrationTests.csproj'
$coverageRoot = Join-Path $root 'artifacts/coverage'

if (-not $WorkingDirectory) { $WorkingDirectory = $root }
if ($ChunkSize -lt 1) { throw 'ChunkSize must be at least 1.' }

if ($Coverage) {
    Remove-Item -Recurse -Force $coverageRoot -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force -Path $coverageRoot | Out-Null
}

Push-Location $WorkingDirectory

try {
    if (-not $NoBuild) {
        Write-Host 'Building the integration tests...' -ForegroundColor Cyan
        & dotnet build $project -v q
        if ($LASTEXITCODE -ne 0) { throw 'the integration tests did not build' }
    }

    Write-Host 'Discovering test classes...' -ForegroundColor Cyan
    $listed = & dotnet test $project --no-build --list-tests

    $classes = $listed |
        Where-Object { $_ -match '^\s+Cantera\.IntegrationTests\.([A-Za-z0-9_]+)\.' } |
        ForEach-Object { $Matches[1] } |
        Sort-Object -Unique

    if ($classes.Count -eq 0) { throw 'no integration test classes were found' }

    Write-Host "Found $($classes.Count) classes; chunks of $ChunkSize." -ForegroundColor Cyan

    if ($ListOnly) {
        $classes | ForEach-Object { $_ }
        return
    }

    if ($Coverage) {
        $unitProject = Join-Path $root 'tests/Cantera.UnitTests/Cantera.UnitTests.csproj'
        $contractProject = Join-Path $root 'tests/Cantera.ContractTests/Cantera.ContractTests.csproj'

        if (-not $NoBuild) {
            & dotnet build $unitProject -v q
            if ($LASTEXITCODE -ne 0) { throw 'the unit tests did not build' }
            & dotnet build $contractProject -v q
            if ($LASTEXITCODE -ne 0) { throw 'the contract tests did not build' }
        }

        Write-Host 'Collecting coverage from the unit and contract suites...' -ForegroundColor Cyan

        & dotnet test $unitProject --no-build -v q `
            --collect 'XPlat Code Coverage' --results-directory (Join-Path $coverageRoot 'unit')
        if ($LASTEXITCODE -ne 0) { throw 'the unit suite failed while collecting coverage' }

        & dotnet test $contractProject --no-build -v q `
            --collect 'XPlat Code Coverage' --results-directory (Join-Path $coverageRoot 'contract')
        if ($LASTEXITCODE -ne 0) { throw 'the contract suite failed while collecting coverage' }
    }

    $chunks = @()

    for ($i = 0; $i -lt $classes.Count; $i += $ChunkSize) {
        $end = [Math]::Min($i + $ChunkSize - 1, $classes.Count - 1)
        $chunks += ,@($classes[$i..$end])
    }

    $failed = @()
    $index = 0

    foreach ($chunk in $chunks) {
        $index++
        $filter = ($chunk | ForEach-Object { "FullyQualifiedName~Cantera.IntegrationTests.$_" }) -join '|'

        Write-Host "Chunk $index/$($chunks.Count): $($chunk -join ', ')" -ForegroundColor Cyan
        $testArguments = @('test', $project, '--no-build', '--filter', $filter, '-v', 'q')

        if ($Coverage) {
            $testArguments += @(
                '--collect', 'XPlat Code Coverage',
                '--results-directory', (Join-Path $coverageRoot "chunk-$index")
            )
        }

        & dotnet @testArguments

        if ($LASTEXITCODE -ne 0) {
            $failed += "chunk $index"
            Write-Warning "Chunk $index failed."
        }

        # Remove stopped Testcontainers and give Docker a moment before the next group.
        & docker container prune --force 2>$null | Out-Null
        Start-Sleep -Seconds 2
    }

    if ($failed.Count -gt 0) {
        throw "The integration suite failed in: $($failed -join ', ')"
    }

    if ($Coverage) {
        $checker = Join-Path $root 'scripts/coverage/check.py'
        & python $checker $coverageRoot
        if ($LASTEXITCODE -ne 0) {
            throw 'The coverage ratchet failed: a critical path dropped below its floor.'
        }
    }

    Write-Host 'All integration chunks passed.' -ForegroundColor Green
}
finally {
    Pop-Location
}

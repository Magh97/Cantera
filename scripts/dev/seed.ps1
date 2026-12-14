<#
.SYNOPSIS
    Rebuilds the development dataset for one tenant.

.DESCRIPTION
    Runs scripts/dev/seed.sql against the compose database. The script creates the org chart,
    the catalogues, the vacancies with their publications, the questionnaires, the contract
    templates, the employees and the approver chain. It clears the tenant's rows first, so
    never point it at a tenant with real data.

    The administrator keeps its password; every seeded user shares it (Cantera.2026!).

.EXAMPLE
    ./scripts/dev/seed.ps1
    ./scripts/dev/seed.ps1 -Slug demo
#>
[CmdletBinding()]
param(
    [string] $Slug = 'acme'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Push-Location $root

try {
    Write-Host "Seeding tenant '$Slug'..." -ForegroundColor Cyan

    # Copied, not piped: PowerShell 5.1 re-encodes a pipeline and the accents arrive as question
    # marks. `docker compose cp` moves the bytes untouched.
    $sqlPath = Join-Path $PSScriptRoot 'seed.sql'
    docker compose cp $sqlPath db:/tmp/cantera-seed.sql | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'the seed file could not be copied into the container' }

    docker compose exec -T db psql --username cantera --dbname cantera `
        --set ON_ERROR_STOP=1 --set "slug=$Slug" --file /tmp/cantera-seed.sql
    if ($LASTEXITCODE -ne 0) { throw 'seed failed' }

    docker compose exec -T db psql --username cantera --dbname cantera --tuples-only --no-align `
        --command @"
select 'organizations=' || (select count(*) from organization o join tenant t on t.id = o.tenant_id where t.slug = '$Slug')
    || ' units=' || (select count(*) from org_unit u join tenant t on t.id = u.tenant_id where t.slug = '$Slug')
    || ' templates=' || (select count(*) from job_template j join tenant t on t.id = j.tenant_id where t.slug = '$Slug')
    || ' documentTypes=' || (select count(*) from document_type d join tenant t on t.id = d.tenant_id where t.slug = '$Slug')
    || ' channels=' || (select count(*) from publication_channel c join tenant t on t.id = c.tenant_id where t.slug = '$Slug')
    || ' publications=' || (select count(*) from publication_record p join tenant t on t.id = p.tenant_id where t.slug = '$Slug');
select 'questionnaires=' || (select count(*) from questionnaire q join tenant t on t.id = q.tenant_id where t.slug = '$Slug')
    || ' contractTemplates=' || (select count(*) from contract_template c join tenant t on t.id = c.tenant_id where t.slug = '$Slug')
    || ' employees=' || (select count(*) from employee e join tenant t on t.id = e.tenant_id where t.slug = '$Slug')
    || ' approvers=' || (select count(*) from request_approver a join tenant t on t.id = a.tenant_id where t.slug = '$Slug')
    || ' users=' || (select count(*) from user_account u join tenant t on t.id = u.tenant_id where t.slug = '$Slug');
"@

    Write-Host ''
    Write-Host "Done. Sign in as admin@acme.test / Cantera.2026! (or reclutador@acme.test, gerente.*@acme.test)." -ForegroundColor Green
}
finally {
    Pop-Location
}

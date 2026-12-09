# Rebuilds the perf tenant and exports the fixtures k6 and Playwright read.
#
#   .\scripts\perf\refresh.ps1                 # reseed an existing perf tenant
#   .\scripts\perf\refresh.ps1 -Provision      # first run: create the tenant, then seed
#
# It runs as the owner (`cantera`) through the local PostgreSQL container, because it resets
# data. The API that measures the NFRs must run as `cantera_app`, which does not bypass RLS.
#
# Outputs (all ignored by git):
#   perf/data/ids.json        tenant, stages, request position/template, vacancies, ids
#   perf/data/write-apps.txt  10,000 applications in Received, one per line
#   perf/data/sample.pdf      20 KB upload used by the write profile
[CmdletBinding()]
param(
    [string] $Slug = 'perf',
    [string] $HostName = 'perf.localhost',
    [string] $Email = 'perf@cantera.test',
    [string] $Password = 'Cantera.2026!',
    [string] $Container = 'cantera-postgres',
    [string] $Connection = 'Host=localhost;Port=5432;Database=cantera;Username=cantera;Password=cantera',
    [switch] $Provision
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$scripts = Join-Path $root 'scripts/perf'
$data = Join-Path $root 'perf/data'
$tmp = Join-Path ([System.IO.Path]::GetTempPath()) ("cantera-perf-" + [guid]::NewGuid().ToString('N'))

New-Item -ItemType Directory -Force -Path $data, $tmp | Out-Null

function Invoke-PsqlFile {
    param([string] $File)

    cmd /c "docker exec -i $Container psql -U cantera -d cantera -v ON_ERROR_STOP=1 < ""$File"""
    if ($LASTEXITCODE -ne 0) {
        throw "psql failed for $File"
    }
}

function Invoke-PsqlQuery {
    param([string] $Sql)

    $file = Join-Path $tmp ([guid]::NewGuid().ToString('N') + '.sql')
    [System.IO.File]::WriteAllText($file, $Sql, [System.Text.UTF8Encoding]::new($false))

    $output = cmd /c "docker exec -i $Container psql -U cantera -d cantera -v ON_ERROR_STOP=1 -t -A -f - < ""$file"""
    if ($LASTEXITCODE -ne 0) {
        throw "psql query failed: $Sql"
    }

    return ($output -join "`n").Trim()
}

function Write-TextFile {
    param([string] $Path, [string] $Text)

    [System.IO.File]::WriteAllText($Path, $Text, [System.Text.UTF8Encoding]::new($false))
}

if ($Provision) {
    Write-Host "Provisioning tenant '$Slug'..." -ForegroundColor Cyan
    $env:ConnectionStrings__Default = $Connection
    & dotnet run --project (Join-Path $root 'src/Cantera.Worker') --no-build -- `
        --provision --slug $Slug --email $Email --password $Password --host $HostName `
        --name 'Administrador' --legal-name 'Cantera Perf'
    if ($LASTEXITCODE -ne 0) {
        Write-Host 'Provision did not complete (the tenant may already exist). Continuing to seed.' -ForegroundColor Yellow
    }
}

Write-Host 'Creating the application role (idempotent)...' -ForegroundColor Cyan
Invoke-PsqlFile (Join-Path $scripts 'role.sql')

Write-Host "Resetting and seeding tenant '$Slug'..." -ForegroundColor Cyan
Invoke-PsqlFile (Join-Path $scripts 'seed.sql')

Write-Host 'Exporting the fixtures...' -ForegroundColor Cyan

$ids = Invoke-PsqlQuery @"
select json_build_object(
  'tenantId', t.id,
  'tenantSlug', t.slug,
  'apiHost', '$HostName',
  'login', json_build_object('email', '$Email', 'password', '$Password'),
  'stages', (select json_object_agg(key, id) from pipeline_stage where tenant_id = t.id),
  'channels', (select json_object_agg(key, id) from publication_channel where tenant_id = t.id),
  'documentTypeId', (
    select id from document_type where tenant_id = t.id and key = 'identification' limit 1),
  'request', json_build_object(
    'id', (select id from headcount_request where tenant_id = t.id order by created_at limit 1),
    'unitId', (select id from org_unit where tenant_id = t.id and code = 'U01'),
    'positionId', (select id from position where tenant_id = t.id and code = 'P0001'),
    'templateId', (select id from job_template where tenant_id = t.id and name = 'Perfil 1')),
  'vacancies', json_build_object(
    'pipeline', '60000000-0000-4000-8000-000000000001'::uuid,
    'write', '60000000-0000-4000-8000-000000000002'::uuid,
    'all', (select json_agg(id order by id) from vacancy where tenant_id = t.id)),
  'clients', (select json_agg(id order by code) from organization where tenant_id = t.id and kind = 'client'),
  'users', (
    select json_agg(json_build_object('id', id, 'email', email) order by email)
    from user_account where tenant_id = t.id and email like 'perf%@perf.test'),
  'candidateIds', (
    select json_agg(id order by email)
    from (select id, email from candidate where tenant_id = t.id order by email limit 5000) c)
)
from tenant t
where t.slug = '$Slug';
"@

if (-not $ids) {
    throw 'The fixture export returned nothing.'
}

Write-TextFile (Join-Path $data 'ids.json') $ids

$writeApps = Invoke-PsqlQuery @"
select a.id
from application a
join vacancy v on v.id = a.vacancy_id
join pipeline_stage s on s.id = a.current_stage_id
where a.tenant_id = (select id from tenant where slug = '$Slug')
  and v.id = '60000000-0000-4000-8000-000000000002'::uuid
  and s.key = 'received'
order by a.id;
"@

if (-not $writeApps) {
    throw 'The write application pool is empty.'
}

Write-TextFile (Join-Path $data 'write-apps.txt') ($writeApps + "`n")

# A small, readable PDF. The API stores the bytes and hashes them; it does not render it.
$pdf = @"
%PDF-1.4
1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj
2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 >> endobj
3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R >> endobj
4 0 obj << /Length 44 >>
stream
BT /F1 18 Tf 72 760 Td (Cantera perf fixture) Tj ET
endstream
endobj
trailer << /Root 1 0 R >>
%%EOF
"@
$pdf = $pdf.PadRight(20000, ' ')
Write-TextFile (Join-Path $data 'sample.pdf') $pdf

Remove-Item -Force -Recurse $tmp -ErrorAction SilentlyContinue

Write-Host "Perf '$Slug' refreshed." -ForegroundColor Green
Write-Host "  Host: $HostName" -ForegroundColor DarkGray
Write-Host "  Login: $Email / $Password (plus perf1..perf50@perf.test)" -ForegroundColor DarkGray
Write-Host "  Fixtures: $data" -ForegroundColor DarkGray

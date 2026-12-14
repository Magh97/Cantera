<#
.SYNOPSIS
    Rebuilds the development hiring flows on top of the seed.

.DESCRIPTION
    Runs scripts/dev/seed.sql (unless -SkipSeed), writes the two example PDFs into the app's
    storage volume and runs scripts/dev/flows.sql. The result is a tenant with requests in every
    approval state and ninety applications from received to contracted, including a registered
    contract whose hash verifies against the stored file, a client with submissions and placements,
    and a published health questionnaire with answers and procedures.

    The last step signs in through the API, links candidate 9's portal access and saves its
    personal record, so the portal flow is demo-ready. Pass -SkipApi to stop after the SQL.

    It clears the tenant's applications, candidates and flow requests first.

.EXAMPLE
    ./scripts/dev/flows.ps1
    ./scripts/dev/flows.ps1 -SkipSeed
    ./scripts/dev/flows.ps1 -SkipApi
#>
[CmdletBinding()]
param(
    [string] $Slug = 'acme',
    [string] $ApiBase = 'https://localhost',
    [switch] $SkipSeed,
    [switch] $SkipApi
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Push-Location $root

function New-Pdf([string] $text) {
    $stream = "BT /F1 11 Tf 72 760 Td ($text) Tj ET"
    $body = @(
        '%PDF-1.4'
        '1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj'
        '2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj'
        '3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Contents 4 0 R/Resources<</Font<</F1 5 0 R>>>>>>endobj'
        "4 0 obj<</Length $($stream.Length)>>stream"
        $stream
        'endstream'
        'endobj'
        '5 0 obj<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>endobj'
        'trailer<</Root 1 0 R>>'
        '%%EOF'
    ) -join "`n"

    return [Text.Encoding]::ASCII.GetBytes($body)
}

function Send-Cantera {
    param(
        [string] $Method,
        [string] $Path,
        [string] $Body,
        [string] $Token,
        [string] $Base
    )

    $headers = @{}
    if ($Token) { $headers.Authorization = "Bearer $Token" }

    $request = @{
        Uri                = "$Base$Path"
        Method             = $Method
        Headers            = $headers
        UseBasicParsing    = $true
        ErrorAction        = 'Stop'
        TimeoutSec         = 30
    }

    if ($Body) {
        $request.ContentType = 'application/json'
        $request.Body = $Body
    }

    try {
        $response = Invoke-WebRequest @request
        $status = [int]$response.StatusCode
        $text = $response.Content
    }
    catch [System.Net.WebException] {
        $failed = $_.Exception.Response
        if ($null -eq $failed) {
            return [pscustomobject]@{ Status = 0; Text = $_.Exception.Message; Json = $null }
        }

        $status = [int]$failed.StatusCode
        $reader = New-Object IO.StreamReader($failed.GetResponseStream())
        $text = $reader.ReadToEnd()
    }

    $json = $null
    if ($text) {
        try { $json = $text | ConvertFrom-Json } catch { }
    }

    return [pscustomobject]@{ Status = $status; Text = $text; Json = $json }
}

try {
    if (-not $SkipSeed) {
        & (Join-Path $PSScriptRoot 'seed.ps1') -Slug $Slug
        if ($LASTEXITCODE -ne 0) { throw 'the seed failed' }
    }

    Write-Host "Writing the example files for '$Slug'..." -ForegroundColor Cyan

    $temp = Join-Path ([IO.Path]::GetTempPath()) 'cantera-flows'
    New-Item -ItemType Directory -Force -Path $temp | Out-Null

    $contractPath = Join-Path $temp 'contrato-firmado.pdf'
    $docPath = Join-Path $temp 'expediente-candidato.pdf'

    [IO.File]::WriteAllBytes($contractPath, (New-Pdf 'Contrato individual de trabajo - Bruno Caceres - Empresa de Desarrollo'))
    [IO.File]::WriteAllBytes($docPath, (New-Pdf 'Expediente del candidato - documento de ejemplo'))

    $contractHash = (Get-FileHash -Algorithm SHA256 $contractPath).Hash.ToLowerInvariant()
    $docHash = (Get-FileHash -Algorithm SHA256 $docPath).Hash.ToLowerInvariant()
    $contractSize = (Get-Item $contractPath).Length
    $docSize = (Get-Item $docPath).Length

    $tenantId = (docker compose exec -T db psql --username cantera --dbname cantera --tuples-only --no-align `
        --command "select replace(id::text, '-', '') from tenant where slug = '$Slug';").Trim()
    if (-not $tenantId) { throw "Tenant '$Slug' does not exist." }

    docker compose exec -T app mkdir -p "/app/storage/tenants/$tenantId" | Out-Null
    docker compose cp $contractPath "app:/app/storage/tenants/$tenantId/$contractHash" | Out-Null
    docker compose cp $docPath "app:/app/storage/tenants/$tenantId/$docHash" | Out-Null

    Write-Host 'Running the flows...' -ForegroundColor Cyan

    docker compose cp (Join-Path $PSScriptRoot 'flows.sql') db:/tmp/cantera-flows.sql | Out-Null
    docker compose exec -T db psql --username cantera --dbname cantera --set ON_ERROR_STOP=1 --set "slug=$Slug" `
        --set "contract_sha=$contractHash" --set "contract_size=$contractSize" `
        --set "doc_sha=$docHash" --set "doc_size=$docSize" `
        --file /tmp/cantera-flows.sql
    if ($LASTEXITCODE -ne 0) { throw 'flows failed' }

    docker compose exec -T db psql --username cantera --dbname cantera --tuples-only --no-align `
        --command @"
select 'applications=' || count(*) || ' byStage=' || string_agg(distinct s.key, ',')
  from application a join pipeline_stage s on s.id = a.current_stage_id
 where a.tenant_id = (select id from tenant where slug = '$Slug');
select 'interviews=' || (select count(*) from interview where tenant_id = (select id from tenant where slug = '$Slug'))
    || ' finalists=' || (select count(*) from finalist where tenant_id = (select id from tenant where slug = '$Slug'))
    || ' offers=' || (select count(*) from offer where tenant_id = (select id from tenant where slug = '$Slug'))
    || ' contracts=' || (select count(*) from contract where tenant_id = (select id from tenant where slug = '$Slug'));
select 'requests: ' || string_agg(status || '=' || total, ', ')
  from (select status, count(*) as total from headcount_request
         where tenant_id = (select id from tenant where slug = '$Slug') group by status) q;
select 'clients=' || (select count(*) from organization where kind = 'client'
                       and tenant_id = (select id from tenant where slug = '$Slug'))
    || ' submissions=' || (select count(*) from client_submission where tenant_id = (select id from tenant where slug = '$Slug'))
    || ' placements=' || (select count(*) from placement where tenant_id = (select id from tenant where slug = '$Slug'))
    || ' healthQuestionnaires=' || (select count(*) from health_questionnaire where tenant_id = (select id from tenant where slug = '$Slug'))
    || ' healthProcedures=' || (select count(*) from health_procedure where tenant_id = (select id from tenant where slug = '$Slug'));
"@

    if (-not $SkipApi) {
        Write-Host ''
        Write-Host 'Linking the portal and the client account through the API...' -ForegroundColor Cyan

        # The local stack uses the development certificate; this script runs on the developer's machine.
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        [Net.ServicePointManager]::ServerCertificateValidationCallback = { $true }

        $candidate = 'f2000000-0000-4000-8000-000000000009'
        $clientOrg = '0f000000-0000-4000-8000-000000000002'
        $curp = 'CACB900515HDFRRN09'

        $login = Send-Cantera -Method POST -Path '/api/v1/auth/login' `
            -Body '{"email":"admin@acme.test","password":"Cantera.2026!"}' -Base $ApiBase

        if ($login.Status -ne 200) {
            if ($login.Status -eq 0) {
                Write-Warning "The API is not reachable at $ApiBase; the SQL dataset is ready but the portal was not linked. Start the app or rerun with -SkipApi."
            }
            else {
                Write-Warning "The API did not accept the administrator sign-in ($($login.Status)); the SQL dataset is ready but the portal was not linked."
            }
        }
        else {
            $token = $login.Json.accessToken

            $access = Send-Cantera -Method POST -Path "/api/v1/candidates/$candidate/portal-access" `
                -Body '{"reissue":false}' -Token $token -Base $ApiBase

            if ($access.Status -ne 200) {
                Write-Warning "The portal access was not issued ($($access.Status))."
            }
            else {
                $accessId = $access.Json.accessId
                $authBody = @{ accessId = $accessId; curp = $curp } | ConvertTo-Json -Compress
                $auth = Send-Cantera -Method POST -Path '/api/v1/portal/auth' -Body $authBody -Base $ApiBase

                if ($auth.Status -ne 200) {
                    Write-Warning "The portal sign-in failed ($($auth.Status))."
                }
                else {
                    $portalToken = $auth.Json.accessToken
                    $profile = '{"curp":"' + $curp + '","nss":"12345678901","birthDate":"1990-05-15",' +
                        '"street":"Avenida Constitucion","exteriorNumber":"1420","interiorNumber":"3B",' +
                        '"neighborhood":"Centro","city":"Monterrey","state":"Nuevo Leon","postalCode":"64000",' +
                        '"emergencyName":"Maria Caceres","emergencyRelationship":"Madre","emergencyPhone":"+52 81 5555 0199"}'

                    $saved = Send-Cantera -Method PUT -Path '/api/v1/portal/record' `
                        -Body $profile -Token $portalToken -Base $ApiBase

                    if ($saved.Status -ne 200) {
                        Write-Warning "The portal record was not saved ($($saved.Status)): $($saved.Text)"
                    }
                    else {
                        Write-Host "Portal ready: $($access.Json.link) (CURP $curp)" -ForegroundColor Green
                    }
                }
            }

            $clientBody = '{"email":"patricia.luna@nortesur.test","fullName":"Patricia Luna","password":"Cantera.2026!"}'
            $client = Send-Cantera -Method POST -Path "/api/v1/organizations/$clientOrg/client-users" `
                -Body $clientBody -Token $token -Base $ApiBase

            if ($client.Status -in 200, 201) {
                Write-Host 'Client account: patricia.luna@nortesur.test / Cantera.2026!' -ForegroundColor Green
            }
            elseif ($client.Status -eq 409) {
                Write-Host 'Client account already existed; left it in place.' -ForegroundColor Yellow
            }
            else {
                Write-Warning "The client account was not created ($($client.Status)): $($client.Text)"
            }

            $placements = Send-Cantera -Method GET -Path '/api/v1/placements' -Token $token -Base $ApiBase
            $health = Send-Cantera -Method GET -Path '/api/v1/health/dashboard' -Token $token -Base $ApiBase

            if ($placements.Status -eq 200) {
                Write-Host "Placements visible through the API: $(@($placements.Json).Count)" -ForegroundColor Green
            }

            if ($health.Status -eq 200) {
                $totals = $health.Json.totals
                Write-Host ("Health dashboard: candidates=$($totals.candidates) open=$($totals.openProcedures) attended=$($totals.attendedProcedures)") -ForegroundColor Green
            }
        }
    }

    Write-Host ''
    Write-Host 'Done. The contract hash matches the PDF written into the storage volume.' -ForegroundColor Green
}
finally {
    Pop-Location
}

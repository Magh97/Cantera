<#
.SYNOPSIS
    Creates the development certificate and trusts it for the current user.

.DESCRIPTION
    The certificate covers cantera.local **and** localhost, so https://localhost works without
    editing the hosts file: adding that entry needs an administrator, and needing one to see
    the app on your own machine is a bad first five minutes.

    A self-signed certificate is enough on a development host and nowhere else: a client
    install uses its own CA-issued certificate and the operator replaces Tls:CertificatePath.
    The private key stays under certs/, which git ignores.

    Browsers: Edge and Chrome read the Windows store. Firefox keeps its own and will warn
    until you either set security.enterprise_roots.enabled=true in about:config or import
    certs/cantera.local.cer under Settings, Privacy & Security, Certificates, Authorities.

.EXAMPLE
    ./scripts/dev-cert.ps1
    ./scripts/dev-cert.ps1 -DnsName cantera.local,localhost
#>
[CmdletBinding()]
param(
    [string[]] $DnsName = @('cantera.local', 'localhost'),
    [string] $Password = 'cantera-dev'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$certs = Join-Path $root 'certs'
New-Item -ItemType Directory -Force -Path $certs | Out-Null

function Get-SubjectNames([System.Security.Cryptography.X509Certificates.X509Certificate2] $Certificate) {
    # The extension's formatted text is localised ("DNS Name=" vs "Nombre DNS="), so the
    # names are read from the ASN.1 bytes: a SAN is a sequence of GeneralName where a DNS
    # entry is tag 0x82 followed by a one-byte length and ASCII.
    $extension = $Certificate.Extensions |
        Where-Object { $_.Oid.Value -eq '2.5.29.17' } |
        Select-Object -First 1

    if (-not $extension) { return @() }

    $bytes = $extension.RawData
    $names = @()

    for ($i = 0; $i -lt $bytes.Length - 1; $i++) {
        if ($bytes[$i] -ne 0x82) { continue }

        $length = $bytes[$i + 1]
        if ($length -eq 0 -or ($i + 2 + $length) -gt $bytes.Length) { continue }

        $candidate = [System.Text.Encoding]::ASCII.GetString($bytes, $i + 2, $length)
        if ($candidate -match '^[a-zA-Z0-9]([a-zA-Z0-9.-]*[a-zA-Z0-9])?$') {
            $names += $candidate
        }
    }

    return $names | Select-Object -Unique
}

$existing = Get-ChildItem Cert:\CurrentUser\My |
    Where-Object { $_.HasPrivateKey -and $_.Subject -eq "CN=$($DnsName[0])" } |
    Sort-Object NotAfter -Descending |
    Select-Object -First 1

$missing = @()
if ($existing) {
    $present = Get-SubjectNames $existing
    $missing = $DnsName | Where-Object { $_ -notin $present }
}

if (-not $existing -or $missing.Count -gt 0) {
    if ($existing) {
        Write-Host "The existing certificate does not cover: $($missing -join ', '). Replacing it." -ForegroundColor Yellow
    }

    Write-Host "Creating a self-signed certificate for $($DnsName -join ', ')..." -ForegroundColor Cyan
    $existing = New-SelfSignedCertificate `
        -DnsName $DnsName `
        -FriendlyName "Cantera development ($($DnsName -join ', '))" `
        -CertStoreLocation 'Cert:\CurrentUser\My' `
        -KeyExportPolicy Exportable `
        -KeyLength 2048 `
        -HashAlgorithm sha256 `
        -NotAfter (Get-Date).AddYears(2)
}

$secure = ConvertTo-SecureString -String $Password -Force -AsPlainText
$pfx = Join-Path $certs "$($DnsName[0]).pfx"
Export-PfxCertificate -Cert $existing -FilePath $pfx -Password $secure | Out-Null
Write-Host "Exported $pfx"

$cer = Join-Path $certs "$($DnsName[0]).cer"
Export-Certificate -Cert $existing -FilePath $cer | Out-Null
Import-Certificate -FilePath $cer -CertStoreLocation 'Cert:\CurrentUser\Root' | Out-Null
Write-Host "Trusted the certificate for the current user."

# PEM for the tools that do not read a Windows store: curl --cacert on Linux, nginx, certbot.
$base64 = [Convert]::ToBase64String($existing.RawData, [Base64FormattingOptions]::InsertLineBreaks)
$pem = Join-Path $certs "$($DnsName[0]).pem"
"-----BEGIN CERTIFICATE-----`n$base64`n-----END CERTIFICATE-----" | Set-Content -Encoding ascii $pem
Write-Host "Exported $pem"

Write-Host ''
Write-Host "Covers: $((Get-SubjectNames $existing) -join ', ')"
Write-Host "Thumbprint: $($existing.Thumbprint)"
Write-Host ''
Write-Host 'Open https://localhost once the API is running. No hosts entry needed.'
Write-Host 'Firefox keeps its own trust store: set security.enterprise_roots.enabled=true in about:config,'
Write-Host "or import $cer under Settings, Privacy & Security, Certificates, Authorities."

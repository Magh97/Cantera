<#
.SYNOPSIS
    Creates the development certificate and trusts it for the current user.

.DESCRIPTION
    The certificate covers the names and the IPs the app is actually reached by: localhost,
    cantera.local and the LAN address of this machine. An IP that is not in the subject
    alternative names produces a name-mismatch warning in every browser, and a warning on
    every page is a warning nobody reads.

    A self-signed certificate is enough on a development host and nowhere else: a client
    install uses its own CA-issued certificate and the operator replaces Tls:CertificatePath.

    Browsers: Edge and Chrome read the Windows store. Firefox keeps its own, and a phone
    trusts nothing — both need the public part installed.

.EXAMPLE
    ./scripts/dev-cert.ps1
    ./scripts/dev-cert.ps1 -IpAddress 127.0.0.1,10.1.12.129
#>
[CmdletBinding()]
param(
    [string[]] $DnsName = @('localhost', 'cantera.local'),
    [string[]] $IpAddress,
    [string] $Password = 'cantera-dev'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$certs = Join-Path $root 'certs'
New-Item -ItemType Directory -Force -Path $certs | Out-Null

if (-not $IpAddress) {
    # 127.0.0.1 plus whatever address the default route leaves by: the one another device on
    # this network will use to reach the machine.
    $IpAddress = @('127.0.0.1')
    $route = Get-NetRoute -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue |
        Sort-Object RouteMetric |
        Select-Object -First 1
    if ($route) {
        $lan = Get-NetIPAddress -InterfaceIndex $route.InterfaceIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue |
            Where-Object { $_.IPAddress -notlike '169.254.*' } |
            Select-Object -First 1 -ExpandProperty IPAddress
        if ($lan) { $IpAddress += $lan }
    }
}

$allNames = @($DnsName) + @($IpAddress)
$friendly = "Cantera development [$($allNames -join ',')]"

$existing = Get-ChildItem Cert:\CurrentUser\My |
    Where-Object { $_.HasPrivateKey -and $_.FriendlyName -eq $friendly } |
    Sort-Object NotAfter -Descending |
    Select-Object -First 1

if (-not $existing) {
    Write-Host "Creating a self-signed certificate for $($allNames -join ', ')..." -ForegroundColor Cyan

    $san = (@($DnsName | ForEach-Object { "DNS=$_" }) + @($IpAddress | ForEach-Object { "IPAddress=$_" })) -join '&'

    $existing = New-SelfSignedCertificate `
        -Subject "CN=$($DnsName[0])" `
        -TextExtension @("2.5.29.17={text}$san") `
        -FriendlyName $friendly `
        -CertStoreLocation 'Cert:\CurrentUser\My' `
        -KeyExportPolicy Exportable `
        -KeyLength 2048 `
        -HashAlgorithm sha256 `
        -NotAfter (Get-Date).AddYears(2)
}

$secure = ConvertTo-SecureString -String $Password -Force -AsPlainText
$base = Join-Path $certs 'cantera.local'

Export-PfxCertificate -Cert $existing -FilePath "$base.pfx" -Password $secure | Out-Null
Export-Certificate -Cert $existing -FilePath "$base.cer" | Out-Null
Import-Certificate -FilePath "$base.cer" -CertStoreLocation 'Cert:\CurrentUser\Root' | Out-Null

# PEM for the tools that do not read a Windows store: curl --cacert on Linux, nginx, a phone
# that only accepts a file.
$base64 = [Convert]::ToBase64String($existing.RawData, [Base64FormattingOptions]::InsertLineBreaks)
"-----BEGIN CERTIFICATE-----`n$base64`n-----END CERTIFICATE-----" | Set-Content -Encoding ascii "$base.pem"

Write-Host ''
Write-Host "Covers: $($allNames -join ', ')"
Write-Host "Thumbprint: $($existing.Thumbprint)"
Write-Host "Files: $base.pfx · $base.cer · $base.pem"
Write-Host ''
Write-Host 'Open https://localhost once the API is running. No hosts entry needed.'
Write-Host "From another device on this network: https://$($IpAddress[-1]) with $base.cer installed."
Write-Host 'Firefox: security.enterprise_roots.enabled=true in about:config, or import the .cer.'

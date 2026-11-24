<#
.SYNOPSIS
    Creates the development certificate for cantera.local and trusts it for the current user.

.DESCRIPTION
    A self-signed certificate is enough on a development host and nowhere else: a
    client install uses its own CA-issued certificate and the operator replaces
    Tls:CertificatePath. The private key stays under certs/, which git ignores.

    Run this once per machine, then add the host entry as an administrator:
        notepad C:\Windows\System32\drivers\etc\hosts
        127.0.0.1 cantera.local

.EXAMPLE
    ./scripts/dev-cert.ps1
    ./scripts/dev-cert.ps1 -DnsName cantera.local -Password cantera-dev
#>
[CmdletBinding()]
param(
    [string] $DnsName = 'cantera.local',
    [string] $Password = 'cantera-dev'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$certs = Join-Path $root 'certs'
New-Item -ItemType Directory -Force -Path $certs | Out-Null

$existing = Get-ChildItem Cert:\CurrentUser\My |
    Where-Object { $_.Subject -eq "CN=$DnsName" -and $_.HasPrivateKey } |
    Sort-Object NotAfter -Descending |
    Select-Object -First 1

if ($null -eq $existing) {
    Write-Host "Creating a self-signed certificate for $DnsName..." -ForegroundColor Cyan
    $existing = New-SelfSignedCertificate `
        -DnsName $DnsName `
        -FriendlyName "Cantera development ($DnsName)" `
        -CertStoreLocation 'Cert:\CurrentUser\My' `
        -KeyExportPolicy Exportable `
        -KeyLength 2048 `
        -HashAlgorithm sha256 `
        -NotAfter (Get-Date).AddYears(2)
}

$secure = ConvertTo-SecureString -String $Password -Force -AsPlainText
$pfx = Join-Path $certs "$DnsName.pfx"
Export-PfxCertificate -Cert $existing -FilePath $pfx -Password $secure | Out-Null
Write-Host "Exported $pfx"

$cer = Join-Path $certs "$DnsName.cer"
Export-Certificate -Cert $existing -FilePath $cer | Out-Null
Import-Certificate -FilePath $cer -CertStoreLocation 'Cert:\CurrentUser\Root' | Out-Null
Write-Host "Trusted the certificate for the current user."

Write-Host ''
Write-Host "Thumbprint: $($existing.Thumbprint)"
Write-Host 'If cantera.local does not resolve yet, add this line to the hosts file as an administrator:'
Write-Host '    127.0.0.1 cantera.local'

<#
.SYNOPSIS
    Authenticode code-signing helper for BladeControl production & local builds.
.DESCRIPTION
    Supports four signing modes:
      - TrustedSigning : Microsoft Azure Trusted Signing (signtool.exe + Azure.CodeSigning.Dlib.dll + RFC 3161 timestamp)
      - CertStore      : Public CA certificate / USB hardware token in Cert:\CurrentUser\My or LocalMachine\My (with RFC 3161 timestamp)
      - Pfx            : Commercial CA .pfx file (with RFC 3161 timestamp)
      - DevSelfSigned  : Local RSA-2048 SHA-256 development certificate (certs\BladeControlCodeSign.pfx)
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string[]]$FilePath,

    [ValidateSet('DevSelfSigned', 'TrustedSigning', 'CertStore', 'Pfx')]
    [string]$SignMode = 'DevSelfSigned',

    [string]$Description = 'BladeControl Hardware Control Suite',
    [string]$DescriptionUrl = 'https://github.com/ssecor4069/BladeControl',
    [string]$TimestampUrl = '',

    # TrustedSigning parameters
    [string]$TrustedSigningMetadataPath = '',
    [string]$TrustedSigningDlibPath = '',

    # CertStore parameters
    [string]$CertThumbprint = '',
    [string]$CertSubjectName = '',

    # Pfx parameters
    [string]$PfxPath = '',
    [string]$PfxPassword = '',

    # Local dev certificate output directory
    [string]$CertsDir = '',
    [string]$DistDir = ''
)

$ErrorActionPreference = 'Stop'

$scriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot   = Split-Path -Parent $scriptRoot
if ([string]::IsNullOrWhiteSpace($CertsDir)) { $CertsDir = Join-Path $repoRoot 'certs' }
if ([string]::IsNullOrWhiteSpace($DistDir))  { $DistDir  = Join-Path $repoRoot 'dist' }
New-Item -ItemType Directory -Force -Path $CertsDir | Out-Null
New-Item -ItemType Directory -Force -Path $DistDir  | Out-Null

function Find-SignTool {
    $cmd = Get-Command 'signtool.exe' -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }

    $kitRoots = @(
        'C:\Program Files (x86)\Windows Kits\10\bin',
        'C:\Program Files\Windows Kits\10\bin'
    )
    foreach ($kr in $kitRoots) {
        if (Test-Path $kr) {
            $found = Get-ChildItem -Path $kr -Filter 'signtool.exe' -Recurse -ErrorAction SilentlyContinue |
                Where-Object { $_.FullName -match '\\x64\\' } |
                Sort-Object FullName -Descending |
                Select-Object -First 1
            if ($found) { return $found.FullName }
        }
    }
    return $null
}

function Find-TrustedSigningDlib {
    param([string]$HintPath)
    if (-not [string]::IsNullOrWhiteSpace($HintPath) -and (Test-Path $HintPath)) { return $HintPath }
    if (-not [string]::IsNullOrWhiteSpace($env:AZURE_CODESIGNING_DLIB) -and (Test-Path $env:AZURE_CODESIGNING_DLIB)) {
        return $env:AZURE_CODESIGNING_DLIB
    }

    $searchRoots = @(
        (Join-Path $repoRoot 'tools'),
        (Join-Path $env:USERPROFILE '.nuget\packages\microsoft.trusted.signing.client'),
        (Join-Path $env:LOCALAPPDATA 'Microsoft\MicrosoftArtifactSigningClientTools')
    )
    foreach ($sr in $searchRoots) {
        if (Test-Path $sr) {
            $found = Get-ChildItem -Path $sr -Filter 'Azure.CodeSigning.Dlib.dll' -Recurse -ErrorAction SilentlyContinue |
                Where-Object { $_.FullName -match 'x64' } |
                Sort-Object FullName -Descending |
                Select-Object -First 1
            if ($found) { return $found.FullName }
        }
    }
    return $null
}

function Get-OrCreateDevCert {
    $devPfx = Join-Path $CertsDir 'BladeControlCodeSign.pfx'
    $devCer = Join-Path $DistDir  'BladeControlCodeSign.cer'
    $devPwd = 'BladeControl-Local-Sign-2026'
    $flags  = [System.Security.Cryptography.X509Certificates.X509KeyStorageFlags]::Exportable

    $expectedSubject = 'CN=Ssecor, O=Ssecor, C=US'
    if (Test-Path $devPfx) {
        $existing = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($devPfx, $devPwd, $flags)
        if ($existing.HasPrivateKey -and $existing.NotAfter -gt (Get-Date).AddDays(30) -and $existing.Subject -eq $expectedSubject) {
            if (-not (Test-Path $devCer)) {
                [System.IO.File]::WriteAllBytes($devCer, $existing.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Cert))
            }
            return $existing
        }
    }

    Write-Host '[Sign] Generating local 2048-bit RSA SHA-256 Code-Signing Certificate (CN=Ssecor)...' -ForegroundColor Cyan
    $certReqType = [Type]::GetType('System.Security.Cryptography.X509Certificates.CertificateRequest, System.Security.Cryptography.X509Certificates', $false)
    if ($null -ne $certReqType) {
        $rsa = [System.Security.Cryptography.RSA]::Create(2048)
        $dn  = New-Object System.Security.Cryptography.X500DistinguishedName $expectedSubject
        $req = New-Object System.Security.Cryptography.X509Certificates.CertificateRequest(
            $dn, $rsa,
            [System.Security.Cryptography.HashAlgorithmName]::SHA256,
            [System.Security.Cryptography.RSASignaturePadding]::Pkcs1)
        $req.CertificateExtensions.Add((New-Object System.Security.Cryptography.X509Certificates.X509BasicConstraintsExtension($false, $false, 0, $true)))
        $req.CertificateExtensions.Add((New-Object System.Security.Cryptography.X509Certificates.X509KeyUsageExtension([System.Security.Cryptography.X509Certificates.X509KeyUsageFlags]::DigitalSignature, $true)))
        $oids = New-Object System.Security.Cryptography.OidCollection
        $oids.Add((New-Object System.Security.Cryptography.Oid '1.3.6.1.5.5.7.3.3')) | Out-Null
        $req.CertificateExtensions.Add((New-Object System.Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension($oids, $true)))
        $now = [DateTimeOffset]::UtcNow
        $created = $req.CreateSelfSigned($now.AddMinutes(-5), $now.AddYears(5))
        [System.IO.File]::WriteAllBytes($devPfx, $created.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Pfx, $devPwd))
        [System.IO.File]::WriteAllBytes($devCer, $created.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Cert))
        return New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($devPfx, $devPwd, $flags)
    }

    $created = New-SelfSignedCertificate `
        -Type CodeSigningCert `
        -Subject $expectedSubject `
        -KeyAlgorithm RSA `
        -KeyLength 2048 `
        -HashAlgorithm SHA256 `
        -KeyExportPolicy Exportable `
        -CertStoreLocation 'Cert:\CurrentUser\My' `
        -NotBefore (Get-Date).AddMinutes(-5) `
        -NotAfter (Get-Date).AddYears(5)
    try {
        [System.IO.File]::WriteAllBytes($devPfx, $created.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Pfx, $devPwd))
        [System.IO.File]::WriteAllBytes($devCer, $created.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Cert))
    } finally {
        Remove-Item -Path ("Cert:\CurrentUser\My\" + $created.Thumbprint) -Force -ErrorAction SilentlyContinue
    }
    return New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($devPfx, $devPwd, $flags)
}

function Invoke-SignFile {
    param([string]$TargetPath)

    if (-not (Test-Path $TargetPath)) {
        throw "Target file to sign not found: $TargetPath"
    }

    switch ($SignMode) {
        'TrustedSigning' {
            $signtool = Find-SignTool
            if (-not $signtool) {
                throw "signtool.exe not found. Install Windows 10/11 SDK (Signing Tools for Desktop Apps) or run in GitHub Actions."
            }
            $dlib = Find-TrustedSigningDlib -HintPath $TrustedSigningDlibPath
            if (-not $dlib) {
                throw "Azure.CodeSigning.Dlib.dll not found. Install Microsoft.Trusted.Signing.Client NuGet package or set -TrustedSigningDlibPath."
            }
            $meta = if (-not [string]::IsNullOrWhiteSpace($TrustedSigningMetadataPath)) {
                $TrustedSigningMetadataPath
            } else {
                Join-Path $CertsDir 'trusted-signing.metadata.json'
            }
            if (-not (Test-Path $meta)) {
                throw "Trusted Signing metadata not found at $meta. Copy certs\trusted-signing.metadata.json.template to certs\trusted-signing.metadata.json and fill in your Azure Trusted Signing account."
            }
            $tsUrl = if ([string]::IsNullOrWhiteSpace($TimestampUrl)) { 'http://timestamp.acs.microsoft.com' } else { $TimestampUrl }

            Write-Host ("  [TrustedSigning] Signing " + (Split-Path -Leaf $TargetPath) + "...") -ForegroundColor Cyan
            $stArgs = @(
                'sign', '/v', '/fd', 'SHA256',
                '/tr', $tsUrl, '/td', 'SHA256',
                '/d', $Description, '/du', $DescriptionUrl,
                '/dlib', $dlib, '/dmdf', $meta,
                $TargetPath
            )
            & $signtool @stArgs
            if ($LASTEXITCODE -ne 0) {
                throw "Azure Trusted Signing failed for $TargetPath (signtool exit $LASTEXITCODE)."
            }
        }

        'CertStore' {
            $tsUrl = if ([string]::IsNullOrWhiteSpace($TimestampUrl)) { 'http://timestamp.digicert.com' } else { $TimestampUrl }
            $signtool = Find-SignTool
            if ($signtool) {
                $stArgs = @('sign', '/v', '/fd', 'SHA256', '/tr', $tsUrl, '/td', 'SHA256', '/d', $Description, '/du', $DescriptionUrl)
                if (-not [string]::IsNullOrWhiteSpace($CertThumbprint)) {
                    $stArgs += @('/sha1', $CertThumbprint.Trim())
                } elseif (-not [string]::IsNullOrWhiteSpace($CertSubjectName)) {
                    $stArgs += @('/n', $CertSubjectName)
                } else {
                    $stArgs += @('/a')
                }
                $stArgs += $TargetPath
                Write-Host ("  [CertStore/signtool] Signing " + (Split-Path -Leaf $TargetPath) + "...") -ForegroundColor Cyan
                & $signtool @stArgs
                if ($LASTEXITCODE -ne 0) {
                    throw "signtool CertStore signing failed for $TargetPath (exit $LASTEXITCODE)."
                }
            } else {
                # Fallback to PowerShell Set-AuthenticodeSignature using CurrentUser\My
                $storeCerts = Get-ChildItem -Path Cert:\CurrentUser\My -CodeSigningCert
                $cert = $null
                if (-not [string]::IsNullOrWhiteSpace($CertThumbprint)) {
                    $cert = $storeCerts | Where-Object { $_.Thumbprint -eq $CertThumbprint.Trim() } | Select-Object -First 1
                } elseif (-not [string]::IsNullOrWhiteSpace($CertSubjectName)) {
                    $cert = $storeCerts | Where-Object { $_.Subject -like "*$CertSubjectName*" } | Select-Object -First 1
                } else {
                    $cert = $storeCerts | Sort-Object NotAfter -Descending | Select-Object -First 1
                }
                if (-not $cert) {
                    throw "No matching Code Signing certificate found in Cert:\CurrentUser\My."
                }
                Write-Host ("  [CertStore/PS] Signing " + (Split-Path -Leaf $TargetPath) + " with " + $cert.Subject + "...") -ForegroundColor Cyan
                $sig = Set-AuthenticodeSignature -FilePath $TargetPath -Certificate $cert -HashAlgorithm SHA256 -TimestampServer $tsUrl
                if ($null -eq $sig -or $null -eq $sig.SignerCertificate) {
                    throw "Authenticode signing failed for $TargetPath (Status: $($sig.Status))."
                }
            }
        }

        'Pfx' {
            if ([string]::IsNullOrWhiteSpace($PfxPath) -or -not (Test-Path $PfxPath)) {
                throw "PFX file not found: $PfxPath"
            }
            $tsUrl = if ([string]::IsNullOrWhiteSpace($TimestampUrl)) { 'http://timestamp.digicert.com' } else { $TimestampUrl }
            $signtool = Find-SignTool
            if ($signtool) {
                $stArgs = @('sign', '/v', '/fd', 'SHA256', '/tr', $tsUrl, '/td', 'SHA256', '/f', $PfxPath, '/d', $Description, '/du', $DescriptionUrl)
                if (-not [string]::IsNullOrWhiteSpace($PfxPassword)) {
                    $stArgs += @('/p', $PfxPassword)
                }
                $stArgs += $TargetPath
                Write-Host ("  [Pfx/signtool] Signing " + (Split-Path -Leaf $TargetPath) + "...") -ForegroundColor Cyan
                & $signtool @stArgs
                if ($LASTEXITCODE -ne 0) {
                    throw "signtool PFX signing failed for $TargetPath (exit $LASTEXITCODE)."
                }
            } else {
                $flags = [System.Security.Cryptography.X509Certificates.X509KeyStorageFlags]::Exportable
                $cert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($PfxPath, $PfxPassword, $flags)
                Write-Host ("  [Pfx/PS] Signing " + (Split-Path -Leaf $TargetPath) + "...") -ForegroundColor Cyan
                $sig = Set-AuthenticodeSignature -FilePath $TargetPath -Certificate $cert -HashAlgorithm SHA256 -TimestampServer $tsUrl
                if ($null -eq $sig -or $null -eq $sig.SignerCertificate) {
                    throw "PFX Authenticode signing failed for $TargetPath (Status: $($sig.Status))."
                }
            }
        }

        'DevSelfSigned' {
            $devCert = Get-OrCreateDevCert
            $sig = Set-AuthenticodeSignature -FilePath $TargetPath -Certificate $devCert -HashAlgorithm SHA256
            if ($null -eq $sig -or $null -eq $sig.SignerCertificate) {
                throw "DevSelfSigned Authenticode signing failed for $TargetPath (Status: $($sig.Status))."
            }
        }
    }

    return (Get-AuthenticodeSignature -FilePath $TargetPath)
}

$results = @()
foreach ($fp in $FilePath) {
    $results += Invoke-SignFile -TargetPath $fp
}
return $results

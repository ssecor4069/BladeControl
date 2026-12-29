<#
.SYNOPSIS
    Builds and Authenticode-signs BladeControl.exe, standard x64 MSI installer, and BladeControlSetup.exe.
.EXAMPLE
    .\build.ps1
    Builds with local dev self-signed cert (certs\BladeControlCodeSign.pfx).
.EXAMPLE
    .\build.ps1 -SignMode TrustedSigning
    Builds and signs with Microsoft Azure Trusted Signing + RFC 3161 timestamp (public SmartScreen trust).
.EXAMPLE
    .\build.ps1 -SignMode CertStore -CertThumbprint "<YOUR_CA_CERT_THUMBPRINT>"
    Builds and signs using a Commercial CA cert / USB hardware token in Cert:\CurrentUser\My.
.EXAMPLE
    .\build.ps1 -SignMode Pfx -PfxPath "C:\path\to\codesign.pfx" -PfxPassword "<pwd>"
    Builds and signs using a Commercial CA PFX certificate + RFC 3161 timestamp.
#>
[CmdletBinding()]
param(
    [ValidateSet('DevSelfSigned', 'TrustedSigning', 'CertStore', 'Pfx')]
    [string]$SignMode = 'DevSelfSigned',

    [string]$Version = '1.1.0',
    [string]$TimestampUrl = '',
    [string]$TrustedSigningMetadataPath = '',
    [string]$TrustedSigningDlibPath = '',
    [string]$CertThumbprint = '',
    [string]$CertSubjectName = '',
    [string]$PfxPath = '',
    [string]$PfxPassword = '',

    [switch]$SkipAppCompile,
    [switch]$SkipMsi,
    [switch]$SkipSigning,
    [switch]$PrepareDefenderKit,
    [switch]$PackagePublicRelease,
    [string]$ReleaseBaseUrl = ''
)

$ErrorActionPreference = 'Stop'

$root  = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist  = Join-Path $root 'dist'
$certs = Join-Path $root 'certs'
New-Item -ItemType Directory -Force -Path $dist  | Out-Null
New-Item -ItemType Directory -Force -Path $certs | Out-Null

$fw  = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
$wpf = Join-Path $fw 'WPF'

if (-not (Test-Path $csc)) {
    throw "C# compiler not found at $csc"
}

$signScript     = Join-Path $root 'scripts\Sign-Release.ps1'
$msiScript      = Join-Path $root 'installer\Build-BladeControlMsi.ps1'
$defenderScript = Join-Path $root 'scripts\Prepare-DefenderSubmission.ps1'
$packageScript  = Join-Path $root 'scripts\Package-PublicRelease.ps1'

$appExe        = Join-Path $dist 'BladeControl.exe'
$msiFile       = Join-Path $dist ("BladeControl-$Version-x64.msi")
$setupExe      = Join-Path $dist 'BladeControlSetup.exe'
$ico           = Join-Path $root 'assets\BladeControl.ico'
$readme        = Join-Path $root 'README.md'
$appManifest   = Join-Path $root 'manifests\BladeControl.manifest'
$setupManifest = Join-Path $root 'manifests\BladeControlSetup.manifest'

function Invoke-ProjectSign {
    param([string[]]$Paths)
    $signParams = @{
        FilePath = $Paths
        SignMode = $SignMode
        CertsDir = $certs
        DistDir  = $dist
    }
    if (-not [string]::IsNullOrWhiteSpace($TimestampUrl))               { $signParams['TimestampUrl'] = $TimestampUrl }
    if (-not [string]::IsNullOrWhiteSpace($TrustedSigningMetadataPath)) { $signParams['TrustedSigningMetadataPath'] = $TrustedSigningMetadataPath }
    if (-not [string]::IsNullOrWhiteSpace($TrustedSigningDlibPath))     { $signParams['TrustedSigningDlibPath'] = $TrustedSigningDlibPath }
    if (-not [string]::IsNullOrWhiteSpace($CertThumbprint))             { $signParams['CertThumbprint'] = $CertThumbprint }
    if (-not [string]::IsNullOrWhiteSpace($CertSubjectName))            { $signParams['CertSubjectName'] = $CertSubjectName }
    if (-not [string]::IsNullOrWhiteSpace($PfxPath))                    { $signParams['PfxPath'] = $PfxPath }
    if (-not [string]::IsNullOrWhiteSpace($PfxPassword))                { $signParams['PfxPassword'] = $PfxPassword }

    return (& $signScript @signParams)
}

if (-not $SkipAppCompile) {
    Write-Host '[1/6] Compiling BladeControl.exe (x64, .NET Framework 4.8 WPF, /warn:4)...' -ForegroundColor Cyan
    $appSources = Get-ChildItem -Path (Join-Path $root 'src') -Filter '*.cs' -Recurse | ForEach-Object { $_.FullName }
    $appArgs = @(
        '/nologo',
        '/target:winexe',
        '/platform:x64',
        '/optimize+',
        '/warn:4',
        '/utf8output',
        "/out:$appExe",
        "/win32icon:$ico",
        "/win32manifest:$appManifest",
        "/reference:$wpf\PresentationFramework.dll",
        "/reference:$wpf\PresentationCore.dll",
        "/reference:$wpf\WindowsBase.dll",
        "/reference:$fw\System.Xaml.dll",
        "/reference:$fw\System.Windows.Forms.dll",
        "/reference:$fw\System.Drawing.dll",
        "/reference:$fw\System.Management.dll",
        "/reference:$fw\System.Web.Extensions.dll",
        "/reference:$fw\System.Core.dll",
        "/reference:$fw\System.Xml.dll"
    ) + $appSources

    & $csc @appArgs
    if ($LASTEXITCODE -ne 0) { throw "BladeControl.exe compilation failed (exit $LASTEXITCODE)." }
}

if (-not $SkipSigning) {
    Write-Host ("[2/6] Signing BladeControl.exe (Mode=" + $SignMode + ", SHA-256)...") -ForegroundColor Cyan
    Invoke-ProjectSign -Paths @($appExe) | Out-Null
}

if (-not $SkipMsi) {
    Write-Host ("[3/6] Building Standard Windows Installer MSI (" + (Split-Path -Leaf $msiFile) + ")...") -ForegroundColor Cyan
    & $msiScript -Version $Version -AppExePath $appExe -IconPath $ico -ReadmePath $readme -OutputMsiPath $msiFile
}

Write-Host '[4/6] Compiling BladeControlSetup.exe (x64, embedding signed BladeControl.exe)...' -ForegroundColor Cyan
$setupSources = Get-ChildItem -Path (Join-Path $root 'installer') -Filter '*.cs' -Recurse | ForEach-Object { $_.FullName }
$setupArgs = @(
    '/nologo',
    '/target:winexe',
    '/platform:x64',
    '/optimize+',
    '/warn:4',
    '/utf8output',
    "/out:$setupExe",
    "/win32icon:$ico",
    "/win32manifest:$setupManifest",
    "/reference:$wpf\PresentationFramework.dll",
    "/reference:$wpf\PresentationCore.dll",
    "/reference:$wpf\WindowsBase.dll",
    "/reference:$fw\System.Xaml.dll",
    "/reference:$fw\System.Windows.Forms.dll",
    "/reference:$fw\System.Drawing.dll",
    "/resource:$appExe,BladeControl.exe",
    "/resource:$ico,BladeControl.ico",
    "/resource:$readme,README.md"
) + $setupSources

& $csc @setupArgs
if ($LASTEXITCODE -ne 0) { throw "BladeControlSetup.exe compilation failed (exit $LASTEXITCODE)." }

if (-not $SkipSigning) {
    $toSign = @($setupExe)
    if (-not $SkipMsi -and (Test-Path $msiFile)) { $toSign = @($msiFile, $setupExe) }
    Write-Host ("[5/6] Signing Installers (" + (($toSign | ForEach-Object { Split-Path -Leaf $_ }) -join ', ') + ")...") -ForegroundColor Cyan
    Invoke-ProjectSign -Paths $toSign | Out-Null
}

Write-Host '[6/6] Writing SHA256SUMS.txt manifest...' -ForegroundColor Cyan
$manifestEntries = @()
$artifactList = @($appExe)
if (-not $SkipMsi -and (Test-Path $msiFile)) { $artifactList += $msiFile }
$artifactList += $setupExe
$cerPath = Join-Path $dist 'BladeControlCodeSign.cer'
if ($SignMode -eq 'DevSelfSigned' -and (Test-Path $cerPath)) { $artifactList += $cerPath }

foreach ($art in $artifactList) {
    $h = (Get-FileHash $art -Algorithm SHA256).Hash
    $manifestEntries += ("{0}  {1}" -f $h, (Split-Path -Leaf $art))
}
$sumsPath = Join-Path $dist 'SHA256SUMS.txt'
$manifestEntries | Set-Content -Path $sumsPath -Encoding ASCII

if ($PrepareDefenderKit -and (Test-Path $defenderScript)) {
    & $defenderScript -Version $Version
}

if ($PackagePublicRelease -and (Test-Path $packageScript)) {
    & $packageScript -Version $Version -ReleaseBaseUrl $ReleaseBaseUrl
}

Write-Host ''
Write-Host ("BladeControl v$Version Build Succeeded! (SignMode=$SignMode)") -ForegroundColor Green
foreach ($art in $artifactList) {
    $fi = Get-Item $art
    $sigText = ''
    if ($fi.Extension -in @('.exe', '.msi')) {
        $sig = Get-AuthenticodeSignature -FilePath $art
        $ts  = if ($sig.TimeStamperCertificate) { 'Timestamped' } else { 'NoTimestamp' }
        $tp  = if ($sig.SignerCertificate) { $sig.SignerCertificate.Thumbprint } else { 'Unsigned' }
        $sigText = " | Sig=$($sig.Status) ($ts, $tp)"
    }
    Write-Host ("  {0,-28}: {1,9:N0} bytes{2}" -f $fi.Name, $fi.Length, $sigText)
}
Write-Host ("  {0,-28}: {1}" -f 'SHA256SUMS.txt', $sumsPath)

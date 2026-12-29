<#
.SYNOPSIS
    Runs a local Windows Defender scan, audits Authenticode trust & timestamps, and packages
    a ready-to-upload Microsoft Defender Security Intelligence pre-submission bundle.
.DESCRIPTION
    Microsoft Security Intelligence Portal:
      https://www.microsoft.com/en-us/wdsi/filesubmission
    Choose: "Software developer" -> upload the generated ZIP -> "Incorrectly detected / Clean software verification".
#>
[CmdletBinding()]
param(
    [string]$Version = '1.1.0',
    [switch]$RequireTrustedSignature,
    [switch]$SkipLocalDefenderScan
)

$ErrorActionPreference = 'Stop'

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot  = Split-Path -Parent $scriptDir
$distDir   = Join-Path $repoRoot 'dist'

$appExe   = Join-Path $distDir 'BladeControl.exe'
$msiFile  = Join-Path $distDir ("BladeControl-$Version-x64.msi")
$setupExe = Join-Path $distDir 'BladeControlSetup.exe'
$sumsFile = Join-Path $distDir 'SHA256SUMS.txt'
$zipOut   = Join-Path $distDir ("BladeControl-$Version-DefenderSubmission.zip")

$targets = @($appExe, $msiFile, $setupExe) | Where-Object { Test-Path $_ }
if ($targets.Count -eq 0) {
    throw "No release artifacts found in $distDir. Run .\build.ps1 first."
}

Write-Host '=== 1. AUTHENTICODE & PUBLIC TRUST AUDIT ===' -ForegroundColor Cyan
$allTrusted = $true
$auditLines = New-Object System.Collections.Generic.List[string]

foreach ($t in $targets) {
    $name = Split-Path -Leaf $t
    $sig  = Get-AuthenticodeSignature -FilePath $t
    $hash = (Get-FileHash -Path $t -Algorithm SHA256).Hash
    $subj = if ($sig.SignerCertificate) { $sig.SignerCertificate.Subject } else { 'UNSIGNED' }
    $iss  = if ($sig.SignerCertificate) { $sig.SignerCertificate.Issuer } else { 'NONE' }
    $tp   = if ($sig.SignerCertificate) { $sig.SignerCertificate.Thumbprint } else { 'NONE' }
    $ts   = if ($sig.TimeStamperCertificate) { $sig.TimeStamperCertificate.Subject } else { 'NONE (RFC 3161 timestamp recommended for public CA certs)' }
    $isSelfSigned = ($sig.SignerCertificate -ne $null -and $sig.SignerCertificate.Subject -eq $sig.SignerCertificate.Issuer)
    $isPublicValid = ($sig.Status -eq 'Valid' -and -not $isSelfSigned)
    if (-not $isPublicValid) { $allTrusted = $false }

    $trustBadge = if ($isPublicValid) { 'PUBLIC-CA-TRUSTED' } elseif ($isSelfSigned) { 'LOCAL-SELF-SIGNED (needs CA/TrustedSigning for public release)' } else { "STATUS=$($sig.Status)" }
    Write-Host ("  {0,-28}: {1}" -f $name, $trustBadge)
    Write-Host ("    Subject   : $subj")
    Write-Host ("    Issuer    : $iss")
    Write-Host ("    Thumbprint: $tp")
    Write-Host ("    Timestamp : $ts")
    Write-Host ("    SHA-256   : $hash")

    $auditLines.Add("$name")
    $auditLines.Add("  Trust     : $trustBadge")
    $auditLines.Add("  Subject   : $subj")
    $auditLines.Add("  Issuer    : $iss")
    $auditLines.Add("  Thumbprint: $tp")
    $auditLines.Add("  Timestamp : $ts")
    $auditLines.Add("  SHA-256   : $hash")
    $auditLines.Add("")
}

if ($RequireTrustedSignature -and -not $allTrusted) {
    throw "One or more artifacts are NOT signed with a publicly trusted CA certificate. Sign with Azure Trusted Signing or a public CA before public submission."
}

Write-Host ''
Write-Host '=== 2. LOCAL WINDOWS DEFENDER (MpCmdRun.exe) SCAN ===' -ForegroundColor Cyan
$defenderScanSummary = 'Skipped'
if (-not $SkipLocalDefenderScan) {
    $mp = Get-ChildItem 'C:\ProgramData\Microsoft\Windows Defender\Platform' -Filter 'MpCmdRun.exe' -Recurse -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
    if (-not $mp -and (Test-Path 'C:\Program Files\Windows Defender\MpCmdRun.exe')) {
        $mp = 'C:\Program Files\Windows Defender\MpCmdRun.exe'
    }

    if ($mp) {
        Write-Host ("  Engine CLI: $mp")
        $scanFailed = $false
        $scanDetails = New-Object System.Collections.Generic.List[string]
        foreach ($t in $targets) {
            $name = Split-Path -Leaf $t
            try {
                $out = & $mp -Scan -ScanType 3 -File $t -DisableRemediation 2>&1
                $ec = $LASTEXITCODE
                $txt = ($out | Out-String).Trim()
                if ($ec -eq 0) {
                    Write-Host ("  [CLEAN] $name (exit 0)") -ForegroundColor Green
                    $scanDetails.Add("$name : CLEAN (exit 0)")
                } elseif ($ec -eq 2) {
                    Write-Host ("  [THREAT DETECTED] $name (exit 2): $txt") -ForegroundColor Red
                    $scanDetails.Add("$name : THREAT DETECTED (exit 2)")
                    $scanFailed = $true
                } else {
                    Write-Host ("  [INFO] $name scan unavailable in restricted environment (exit $ec): $($txt.Split([Environment]::NewLine)[0])") -ForegroundColor Yellow
                    $scanDetails.Add("$name : Scan skipped/restricted (exit $ec)")
                }
            } catch {
                Write-Host ("  [INFO] Defender CLI could not run on $name : $($_.Exception.Message)") -ForegroundColor Yellow
                $scanDetails.Add("$name : $($_.Exception.Message)")
            }
        }
        $defenderScanSummary = ($scanDetails -join '; ')
        if ($scanFailed) {
            throw "Local Windows Defender reported a threat on a build artifact!"
        }
    } else {
        Write-Host '  MpCmdRun.exe not found on this machine.' -ForegroundColor Yellow
        $defenderScanSummary = 'MpCmdRun.exe not found'
    }
}

Write-Host ''
Write-Host '=== 3. PACKAGING MICROSOFT DEFENDER PRE-SUBMISSION BUNDLE ===' -ForegroundColor Cyan
$stageDir = Join-Path $env:TEMP ("BladeControlDefender_" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force -Path $stageDir | Out-Null

try {
    foreach ($t in $targets) { Copy-Item -Path $t -Destination $stageDir -Force }
    if (Test-Path $sumsFile) { Copy-Item -Path $sumsFile -Destination $stageDir -Force }

    $infoLines = @(
        "BladeControl v$Version - Microsoft Defender Security Intelligence Pre-Submission Package"
        "========================================================================================"
        "Submission URL : https://www.microsoft.com/en-us/wdsi/filesubmission"
        "Submitter Role : Software developer"
        "Product Name   : BladeControl"
        "Version        : $Version"
        "Architecture   : Windows x64 (.NET Framework 4.8 WPF)"
        "Installer Type : Standard Windows Installer MSI (BladeControl-$Version-x64.msi) + Setup EXE"
        "Category       : Laptop Hardware Control Utility (Thermal, GPU, Display, Audio, RGB)"
        "Generated UTC  : $((Get-Date).ToUniversalTime().ToString('u'))"
        "Defender Scan  : $defenderScanSummary"
        ""
        "Recommended Form Notes for Microsoft Security Intelligence:"
        "  'BladeControl is a legitimate Windows x64 hardware control utility for Razer Blade"
        "   and compatible laptops (fan/thermal profiles, GPU power, display refresh rate,"
        "   audio spatial/EQ configuration via standard Windows Core Audio/COM APIs)."
        "   Submitting signed release binaries for clean allow-listing prior to public release.'"
        ""
        "Included Artifacts & Cryptographic Signatures:"
        "----------------------------------------------"
    ) + $auditLines.ToArray()

    $infoPath = Join-Path $stageDir 'SUBMISSION_INFO.txt'
    $infoLines | Set-Content -Path $infoPath -Encoding UTF8

    if (Test-Path $zipOut) { Remove-Item $zipOut -Force }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory($stageDir, $zipOut, [System.IO.Compression.CompressionLevel]::Optimal, $false)

    $zipHash = (Get-FileHash -Path $zipOut -Algorithm SHA256).Hash
    Write-Host ("  Bundle created : $zipOut ({0:N0} bytes)" -f (Get-Item $zipOut).Length) -ForegroundColor Green
    Write-Host ("  Bundle SHA-256 : $zipHash")
    Write-Host ''
    Write-Host 'Next step for public zero-SmartScreen distribution:' -ForegroundColor Yellow
    if (-not $allTrusted) {
        Write-Host '  1. Re-build with a publicly trusted cert: .\build.ps1 -SignMode TrustedSigning -PrepareDefenderKit'
        Write-Host '     (or -SignMode CertStore / -SignMode Pfx with your CA code-signing certificate).'
    }
    Write-Host '  2. Upload the signed ZIP at https://www.microsoft.com/en-us/wdsi/filesubmission (choose "Software developer").'
} finally {
    if (Test-Path $stageDir) { Remove-Item $stageDir -Recurse -Force -ErrorAction SilentlyContinue }
}

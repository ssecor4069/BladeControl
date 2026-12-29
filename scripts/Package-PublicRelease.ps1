<#
.SYNOPSIS
    Assembles a clean, ready-to-upload public redistribution directory (dist\release\).
.DESCRIPTION
    Packages ONLY end-user public artifacts (never includes self-signed .cer, .pfx, or local trust scripts):
      - BladeControl-<Version>-x64.msi           (primary standard Windows Installer)
      - BladeControl-<Version>-Portable-x64.zip  (no-install portable edition + LICENSE + NOTICE + README + CHANGELOG)
      - BladeControlSetup.exe                    (alternative GUI setup)
      - update-manifest.json                     (ready for HTTPS update hosting, with real SHA-256)
      - SHA256SUMS.txt                           (public release artifact checksums only)
#>
[CmdletBinding()]
param(
    [string]$Version = '1.1.0',
    [string]$ReleaseBaseUrl = ''
)

$ErrorActionPreference = 'Stop'

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot  = Split-Path -Parent $scriptDir
$distDir   = Join-Path $repoRoot 'dist'
$relDir    = Join-Path $distDir 'release'

$appExe    = Join-Path $distDir 'BladeControl.exe'
$msiFile   = Join-Path $distDir ("BladeControl-$Version-x64.msi")
$setupExe  = Join-Path $distDir 'BladeControlSetup.exe'
$readme    = Join-Path $repoRoot 'README.md'
$license   = Join-Path $repoRoot 'LICENSE'
$notice    = Join-Path $repoRoot 'NOTICE.md'
$changelog = Join-Path $repoRoot 'CHANGELOG.md'

foreach ($req in @($appExe, $msiFile, $setupExe, $readme, $license, $notice, $changelog)) {
    if (-not (Test-Path $req)) { throw "Required public release input not found: $req" }
}

if (Test-Path $relDir) { Remove-Item -Path $relDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $relDir | Out-Null

# 1. Copy primary MSI & Setup EXE into clean dist\release\
$relMsi   = Join-Path $relDir ("BladeControl-$Version-x64.msi")
$relSetup = Join-Path $relDir 'BladeControlSetup.exe'
Copy-Item -Path $msiFile  -Destination $relMsi   -Force
Copy-Item -Path $setupExe -Destination $relSetup -Force

# 2. Build clean Portable ZIP edition (zero install required)
$portableZip = Join-Path $relDir ("BladeControl-$Version-Portable-x64.zip")
$stage = Join-Path $env:TEMP ("BladeControlPortable_" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force -Path $stage | Out-Null
try {
    Copy-Item -Path $appExe    -Destination $stage -Force
    Copy-Item -Path $readme    -Destination $stage -Force
    Copy-Item -Path $license   -Destination $stage -Force
    Copy-Item -Path $notice    -Destination $stage -Force
    Copy-Item -Path $changelog -Destination $stage -Force

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $portableZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
} finally {
    if (Test-Path $stage) { Remove-Item -Path $stage -Recurse -Force -ErrorAction SilentlyContinue }
}

# 3. Generate public SHA256SUMS.txt (strictly public end-user files - NO dev .cer or scripts!)
$publicFiles = @($relMsi, $portableZip, $relSetup)
$sumLines = @()
foreach ($pf in $publicFiles) {
    $h = (Get-FileHash -Path $pf -Algorithm SHA256).Hash.ToLowerInvariant()
    $sumLines += ("{0}  {1}" -f $h, (Split-Path -Leaf $pf))
}
$relSums = Join-Path $relDir 'SHA256SUMS.txt'
$sumLines | Set-Content -Path $relSums -Encoding ASCII

# 4. Generate update-manifest.json matching UpdateService.cs schema
$msiHash = (Get-FileHash -Path $relMsi -Algorithm SHA256).Hash.ToLowerInvariant()
$msiUrl  = if ([string]::IsNullOrWhiteSpace($ReleaseBaseUrl)) {
    "BladeControl-$Version-x64.msi"
} else {
    $ReleaseBaseUrl.TrimEnd('/') + "/BladeControl-$Version-x64.msi"
}
$manifestObj = [ordered]@{
    version      = $Version
    releaseDate  = (Get-Date).ToUniversalTime().ToString('yyyy-MM-dd')
    channel      = 'Stable'
    downloadUrl  = $msiUrl
    sha256       = $msiHash
    sizeBytes    = (Get-Item $relMsi).Length
    releaseNotes = "BladeControl v$Version - 41-model Razer laptop auto-detection, hardware-adaptive UI, live VSSrv.exe THX/Windows Spatial Audio studio, and standard x64 MSI installer."
}
$manifestPath = Join-Path $relDir 'update-manifest.json'
($manifestObj | ConvertTo-Json -Depth 4) | Set-Content -Path $manifestPath -Encoding UTF8

Write-Host ''
Write-Host ("Public Redistribution Bundle Ready: $relDir") -ForegroundColor Green
foreach ($f in @($relMsi, $portableZip, $relSetup, $manifestPath, $relSums)) {
    $fi = Get-Item $f
    Write-Host ("  {0,-38}: {1,9:N0} bytes" -f $fi.Name, $fi.Length)
}

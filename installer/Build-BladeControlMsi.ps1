<#
.SYNOPSIS
    Zero-dependency native Windows Installer (.msi) builder for BladeControl.
.DESCRIPTION
    Uses Windows built-in makecab.exe and WindowsInstaller.Installer COM (msi.dll)
    to generate a spec-compliant x64 per-user MSI package (no WiX required) with an
    embedded compressed CAB stream, Start Menu & Desktop shortcuts, ARP metadata/icon,
    and automatic UpgradeCode major-upgrade support.
#>
[CmdletBinding()]
param(
    [string]$Version = '1.1.0',
    [string]$AppExePath = '',
    [string]$IconPath = '',
    [string]$ReadmePath = '',
    [string]$LicensePath = '',
    [string]$NoticePath = '',
    [string]$OutputMsiPath = ''
)

$ErrorActionPreference = 'Stop'

$installerDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot     = Split-Path -Parent $installerDir
$distDir      = Join-Path $repoRoot 'dist'
New-Item -ItemType Directory -Force -Path $distDir | Out-Null

if ([string]::IsNullOrWhiteSpace($AppExePath))    { $AppExePath    = Join-Path $distDir 'BladeControl.exe' }
if ([string]::IsNullOrWhiteSpace($IconPath))      { $IconPath      = Join-Path $repoRoot 'assets\BladeControl.ico' }
if ([string]::IsNullOrWhiteSpace($ReadmePath))    { $ReadmePath    = Join-Path $repoRoot 'README.md' }
if ([string]::IsNullOrWhiteSpace($LicensePath))   { $LicensePath   = Join-Path $repoRoot 'LICENSE' }
if ([string]::IsNullOrWhiteSpace($NoticePath))    { $NoticePath    = Join-Path $repoRoot 'NOTICE.md' }
if ([string]::IsNullOrWhiteSpace($OutputMsiPath)) { $OutputMsiPath = Join-Path $distDir ("BladeControl-$Version-x64.msi") }

foreach ($req in @($AppExePath, $IconPath, $ReadmePath, $LicensePath, $NoticePath)) {
    if (-not (Test-Path $req)) { throw "Required MSI input file not found: $req" }
}

$workDir = Join-Path $env:TEMP ("BladeControlMsi_" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force -Path $workDir | Out-Null

try {
    # 1. Build compressed CAB using native Windows makecab.exe
    #    File keys in CAB MUST match the MSI File.File primary key column!
    $cabPath = Join-Path $workDir 'BladeControl.cab'
    $ddfPath = Join-Path $workDir 'BladeControl.ddf'

    $ddfLines = @(
        '.OPTION EXPLICIT'
        '.Set CabinetNameTemplate=BladeControl.cab'
        ".Set DiskDirectory1=$workDir"
        '.Set Cabinet=on'
        '.Set Compress=on'
        '.Set CompressionType=MSZIP'
        '.Set MaxDiskSize=0'
        "`"$AppExePath`" FileAppExe"
        "`"$IconPath`" FileAppIco"
        "`"$ReadmePath`" FileReadme"
        "`"$LicensePath`" FileLicense"
        "`"$NoticePath`" FileNotice"
    )
    Set-Content -Path $ddfPath -Value $ddfLines -Encoding ASCII

    Write-Host '[MSI] Compressing payload into embedded BladeControl.cab...' -ForegroundColor Cyan
    $cabOut = & makecab.exe /V0 /F $ddfPath 2>&1
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $cabPath)) {
        throw "makecab.exe failed (exit $LASTEXITCODE): $cabOut"
    }

    # 2. Create MSI database via native WindowsInstaller.Installer COM API
    if (Test-Path $OutputMsiPath) { Remove-Item $OutputMsiPath -Force }
    Write-Host ("[MSI] Building native x64 Windows Installer database: " + (Split-Path -Leaf $OutputMsiPath)) -ForegroundColor Cyan

    $msi = New-Object -ComObject WindowsInstaller.Installer
    # msiOpenDatabaseModeCreateDirect = 4
    $db = $msi.OpenDatabase($OutputMsiPath, 4)

    function Invoke-MsiSql([string]$sql) {
        $view = $db.OpenView($sql)
        $view.Execute()
        $view.Close()
        [void][System.Runtime.InteropServices.Marshal]::FinalReleaseComObject($view)
        $view = $null
    }

    # Create standard MSI schema tables
    Invoke-MsiSql "CREATE TABLE ``Property`` (``Property`` CHAR(72) NOT NULL, ``Value`` LONGCHAR NOT NULL PRIMARY KEY ``Property``)"
    Invoke-MsiSql "CREATE TABLE ``Directory`` (``Directory`` CHAR(72) NOT NULL, ``Directory_Parent`` CHAR(72), ``DefaultDir`` CHAR(255) NOT NULL PRIMARY KEY ``Directory``)"
    Invoke-MsiSql "CREATE TABLE ``Feature`` (``Feature`` CHAR(38) NOT NULL, ``Feature_Parent`` CHAR(38), ``Title`` CHAR(64), ``Description`` CHAR(255), ``Display`` SHORT, ``Level`` SHORT NOT NULL, ``Directory_`` CHAR(72), ``Attributes`` SHORT NOT NULL PRIMARY KEY ``Feature``)"
    Invoke-MsiSql "CREATE TABLE ``Component`` (``Component`` CHAR(72) NOT NULL, ``ComponentId`` CHAR(38), ``Directory_`` CHAR(72) NOT NULL, ``Attributes`` SHORT NOT NULL, ``Condition`` CHAR(255), ``KeyPath`` CHAR(72) PRIMARY KEY ``Component``)"
    Invoke-MsiSql "CREATE TABLE ``FeatureComponents`` (``Feature_`` CHAR(38) NOT NULL, ``Component_`` CHAR(72) NOT NULL PRIMARY KEY ``Feature_``, ``Component_``)"
    Invoke-MsiSql "CREATE TABLE ``File`` (``File`` CHAR(72) NOT NULL, ``Component_`` CHAR(72) NOT NULL, ``FileName`` CHAR(255) NOT NULL, ``FileSize`` LONG NOT NULL, ``Version`` CHAR(72), ``Language`` CHAR(20), ``Attributes`` SHORT, ``Sequence`` SHORT NOT NULL PRIMARY KEY ``File``)"
    Invoke-MsiSql "CREATE TABLE ``Media`` (``DiskId`` SHORT NOT NULL, ``LastSequence`` SHORT NOT NULL, ``DiskPrompt`` CHAR(64), ``Cabinet`` CHAR(255), ``VolumeLabel`` CHAR(32), ``Source`` CHAR(72) PRIMARY KEY ``DiskId``)"
    Invoke-MsiSql "CREATE TABLE ``Icon`` (``Name`` CHAR(72) NOT NULL, ``Data`` OBJECT NOT NULL PRIMARY KEY ``Name``)"
    Invoke-MsiSql "CREATE TABLE ``Registry`` (``Registry`` CHAR(72) NOT NULL, ``Root`` SHORT NOT NULL, ``Key`` CHAR(255) NOT NULL, ``Name`` CHAR(255), ``Value`` LONGCHAR, ``Component_`` CHAR(72) NOT NULL PRIMARY KEY ``Registry``)"
    Invoke-MsiSql "CREATE TABLE ``Shortcut`` (``Shortcut`` CHAR(72) NOT NULL, ``Directory_`` CHAR(72) NOT NULL, ``Name`` CHAR(128) NOT NULL, ``Component_`` CHAR(72) NOT NULL, ``Target`` CHAR(72) NOT NULL, ``Arguments`` CHAR(255), ``Description`` CHAR(255), ``Hotkey`` SHORT, ``Icon_`` CHAR(72), ``IconIndex`` SHORT, ``ShowCmd`` SHORT, ``WkDir`` CHAR(72) PRIMARY KEY ``Shortcut``)"
    Invoke-MsiSql "CREATE TABLE ``RemoveFile`` (``FileKey`` CHAR(72) NOT NULL, ``Component_`` CHAR(72) NOT NULL, ``FileName`` CHAR(255), ``DirProperty`` CHAR(72) NOT NULL, ``InstallMode`` SHORT NOT NULL PRIMARY KEY ``FileKey``)"
    Invoke-MsiSql "CREATE TABLE ``Upgrade`` (``UpgradeCode`` CHAR(38) NOT NULL, ``VersionMin`` CHAR(20), ``VersionMax`` CHAR(20), ``Language`` CHAR(255), ``Attributes`` LONG NOT NULL, ``Remove`` CHAR(255), ``ActionProperty`` CHAR(72) NOT NULL PRIMARY KEY ``UpgradeCode``, ``VersionMin``, ``VersionMax``, ``Language``, ``Attributes``)"
    Invoke-MsiSql "CREATE TABLE ``LaunchCondition`` (``Condition`` CHAR(255) NOT NULL, ``Description`` CHAR(255) NOT NULL PRIMARY KEY ``Condition``)"
    Invoke-MsiSql "CREATE TABLE ``InstallExecuteSequence`` (``Action`` CHAR(72) NOT NULL, ``Condition`` CHAR(255), ``Sequence`` SHORT PRIMARY KEY ``Action``)"
    Invoke-MsiSql "CREATE TABLE ``InstallUISequence`` (``Action`` CHAR(72) NOT NULL, ``Condition`` CHAR(255), ``Sequence`` SHORT PRIMARY KEY ``Action``)"
    Invoke-MsiSql "CREATE TABLE ``AdminExecuteSequence`` (``Action`` CHAR(72) NOT NULL, ``Condition`` CHAR(255), ``Sequence`` SHORT PRIMARY KEY ``Action``)"
    Invoke-MsiSql "CREATE TABLE ``AdminUISequence`` (``Action`` CHAR(72) NOT NULL, ``Condition`` CHAR(255), ``Sequence`` SHORT PRIMARY KEY ``Action``)"

    # Deterministic UpgradeCode (constant across versions) & fresh ProductCode/PackageCode
    $upgradeCode = '{B24C6E10-7A3D-4F29-8E91-9A01C7B24D55}'
    $productCode = ('{' + [Guid]::NewGuid().ToString().ToUpperInvariant() + '}')
    $packageCode = ('{' + [Guid]::NewGuid().ToString().ToUpperInvariant() + '}')

    # Populate Property table (strict per-user LUA-compliant install -> zero UAC prompt on install & uninstall!)
    $props = @(
        @('ProductCode',            $productCode),
        @('UpgradeCode',            $upgradeCode),
        @('ProductName',            'BladeControl'),
        @('ProductVersion',         $Version),
        @('Manufacturer',           'Ssecor'),
        @('ProductLanguage',        '1033'),
        @('ALLUSERS',               '2'),
        @('MSIINSTALLPERUSER',      '1'),
        @('ARPNOMODIFY',            '1'),
        @('ARPNOREPAIR',            '1'),
        @('ARPPRODUCTICON',         'BladeControlIcon.exe'),
        @('ARPURLINFOABOUT',        'https://github.com/bladecontrol/bladecontrol'),
        @('ARPCOMMENTS',            'Hardware Control Suite for Razer Blade & Compatible Windows Laptops'),
        @('SecureCustomProperties', 'OLDERVERSIONFOUND;NEWERVERSIONFOUND')
    )
    foreach ($p in $props) {
        $k = $p[0].Replace("'", "''")
        $v = $p[1].Replace("'", "''")
        Invoke-MsiSql "INSERT INTO ``Property`` (``Property``, ``Value``) VALUES ('$k', '$v')"
    }

    # Directory hierarchy (built-in standard folders use DefaultDir = '.')
    Invoke-MsiSql "INSERT INTO ``Directory`` (``Directory``, ``Directory_Parent``, ``DefaultDir``) VALUES ('TARGETDIR', NULL, 'SourceDir')"
    Invoke-MsiSql "INSERT INTO ``Directory`` (``Directory``, ``Directory_Parent``, ``DefaultDir``) VALUES ('LocalAppDataFolder', 'TARGETDIR', '.')"
    Invoke-MsiSql "INSERT INTO ``Directory`` (``Directory``, ``Directory_Parent``, ``DefaultDir``) VALUES ('INSTALLDIR', 'LocalAppDataFolder', 'BLADEC~1|BladeControl')"
    Invoke-MsiSql "INSERT INTO ``Directory`` (``Directory``, ``Directory_Parent``, ``DefaultDir``) VALUES ('ProgramMenuFolder', 'TARGETDIR', '.')"
    Invoke-MsiSql "INSERT INTO ``Directory`` (``Directory``, ``Directory_Parent``, ``DefaultDir``) VALUES ('AppMenuFolder', 'ProgramMenuFolder', 'BLADEC~1|BladeControl')"
    Invoke-MsiSql "INSERT INTO ``Directory`` (``Directory``, ``Directory_Parent``, ``DefaultDir``) VALUES ('DesktopFolder', 'TARGETDIR', '.')"

    # Feature
    Invoke-MsiSql "INSERT INTO ``Feature`` (``Feature``, ``Feature_Parent``, ``Title``, ``Description``, ``Display``, ``Level``, ``Directory_``, ``Attributes``) VALUES ('MainFeature', NULL, 'BladeControl', 'BladeControl Hardware Control Suite and shortcuts', 1, 1, 'INSTALLDIR', 0)"

    # Components (260 = 256 [64-bit] + 4 [RegistryKeyPath] — ICE38/ICE43 clean for per-user installs)
    Invoke-MsiSql "INSERT INTO ``Component`` (``Component``, ``ComponentId``, ``Directory_``, ``Attributes``, ``Condition``, ``KeyPath``) VALUES ('CmpAppExe', '{D1A10001-7A3D-4F29-8E91-9A01C7B24D55}', 'INSTALLDIR', 260, NULL, 'RegAppInstalled')"
    Invoke-MsiSql "INSERT INTO ``Component`` (``Component``, ``ComponentId``, ``Directory_``, ``Attributes``, ``Condition``, ``KeyPath``) VALUES ('CmpStartMenu', '{D1A10002-7A3D-4F29-8E91-9A01C7B24D55}', 'AppMenuFolder', 260, NULL, 'RegStartShortcut')"
    Invoke-MsiSql "INSERT INTO ``Component`` (``Component``, ``ComponentId``, ``Directory_``, ``Attributes``, ``Condition``, ``KeyPath``) VALUES ('CmpDesktop', '{D1A10003-7A3D-4F29-8E91-9A01C7B24D55}', 'DesktopFolder', 260, NULL, 'RegDesktopShortcut')"

    Invoke-MsiSql "INSERT INTO ``FeatureComponents`` (``Feature_``, ``Component_``) VALUES ('MainFeature', 'CmpAppExe')"
    Invoke-MsiSql "INSERT INTO ``FeatureComponents`` (``Feature_``, ``Component_``) VALUES ('MainFeature', 'CmpStartMenu')"
    Invoke-MsiSql "INSERT INTO ``FeatureComponents`` (``Feature_``, ``Component_``) VALUES ('MainFeature', 'CmpDesktop')"

    # Files (16384 = msidbFileAttributesCompressed)
    $appSize    = (Get-Item $AppExePath).Length
    $appFileVer = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($AppExePath).FileVersion
    if ([string]::IsNullOrWhiteSpace($appFileVer)) { $appFileVer = "$Version.0" }
    $icoSize     = (Get-Item $IconPath).Length
    $readmeSize  = (Get-Item $ReadmePath).Length
    $licenseSize = (Get-Item $LicensePath).Length
    $noticeSize  = (Get-Item $NoticePath).Length

    Invoke-MsiSql "INSERT INTO ``File`` (``File``, ``Component_``, ``FileName``, ``FileSize``, ``Version``, ``Language``, ``Attributes``, ``Sequence``) VALUES ('FileAppExe', 'CmpAppExe', 'BLADEC~1.EXE|BladeControl.exe', $appSize, '$appFileVer', '0', 16384, 1)"
    Invoke-MsiSql "INSERT INTO ``File`` (``File``, ``Component_``, ``FileName``, ``FileSize``, ``Version``, ``Language``, ``Attributes``, ``Sequence``) VALUES ('FileAppIco', 'CmpAppExe', 'BLADEC~1.ICO|BladeControl.ico', $icoSize, NULL, NULL, 16384, 2)"
    Invoke-MsiSql "INSERT INTO ``File`` (``File``, ``Component_``, ``FileName``, ``FileSize``, ``Version``, ``Language``, ``Attributes``, ``Sequence``) VALUES ('FileReadme', 'CmpAppExe', 'README.md', $readmeSize, NULL, NULL, 16384, 3)"
    Invoke-MsiSql "INSERT INTO ``File`` (``File``, ``Component_``, ``FileName``, ``FileSize``, ``Version``, ``Language``, ``Attributes``, ``Sequence``) VALUES ('FileLicense', 'CmpAppExe', 'LICENSE', $licenseSize, NULL, NULL, 16384, 4)"
    Invoke-MsiSql "INSERT INTO ``File`` (``File``, ``Component_``, ``FileName``, ``FileSize``, ``Version``, ``Language``, ``Attributes``, ``Sequence``) VALUES ('FileNotice', 'CmpAppExe', 'NOTICE.md', $noticeSize, NULL, NULL, 16384, 5)"

    # Media pointing to embedded CAB stream (#BladeControl.cab)
    Invoke-MsiSql "INSERT INTO ``Media`` (``DiskId``, ``LastSequence``, ``DiskPrompt``, ``Cabinet``, ``VolumeLabel``, ``Source``) VALUES (1, 5, NULL, '#BladeControl.cab', NULL, NULL)"

    # Embed BladeControl.cab into _Streams table
    $streamView = $db.OpenView("INSERT INTO ``_Streams`` (``Name``, ``Data``) VALUES (?, ?)")
    $streamRec  = $msi.CreateRecord(2)
    $streamRec.StringData(1) = 'BladeControl.cab'
    $streamRec.SetStream(2, $cabPath)
    $streamView.Execute($streamRec)
    $streamView.Close()
    [void][System.Runtime.InteropServices.Marshal]::FinalReleaseComObject($streamRec)
    [void][System.Runtime.InteropServices.Marshal]::FinalReleaseComObject($streamView)
    $streamRec = $null; $streamView = $null

    # Embed Icon binary into Icon table
    $iconView = $db.OpenView("INSERT INTO ``Icon`` (``Name``, ``Data``) VALUES (?, ?)")
    $iconRec  = $msi.CreateRecord(2)
    $iconRec.StringData(1) = 'BladeControlIcon.exe'
    $iconRec.SetStream(2, $IconPath)
    $iconView.Execute($iconRec)
    $iconView.Close()
    [void][System.Runtime.InteropServices.Marshal]::FinalReleaseComObject($iconRec)
    [void][System.Runtime.InteropServices.Marshal]::FinalReleaseComObject($iconView)
    $iconRec = $null; $iconView = $null

    # HKCU Registry KeyPaths (Root=1 -> HKEY_CURRENT_USER)
    Invoke-MsiSql "INSERT INTO ``Registry`` (``Registry``, ``Root``, ``Key``, ``Name``, ``Value``, ``Component_``) VALUES ('RegAppInstalled', 1, 'Software\BladeControl', 'InstalledVersion', '$Version', 'CmpAppExe')"
    Invoke-MsiSql "INSERT INTO ``Registry`` (``Registry``, ``Root``, ``Key``, ``Name``, ``Value``, ``Component_``) VALUES ('RegStartShortcut', 1, 'Software\BladeControl', 'StartMenuShortcut', '#1', 'CmpStartMenu')"
    Invoke-MsiSql "INSERT INTO ``Registry`` (``Registry``, ``Root``, ``Key``, ``Name``, ``Value``, ``Component_``) VALUES ('RegDesktopShortcut', 1, 'Software\BladeControl', 'DesktopShortcut', '#1', 'CmpDesktop')"

    # Shortcuts
    Invoke-MsiSql "INSERT INTO ``Shortcut`` (``Shortcut``, ``Directory_``, ``Name``, ``Component_``, ``Target``, ``Arguments``, ``Description``, ``Hotkey``, ``Icon_``, ``IconIndex``, ``ShowCmd``, ``WkDir``) VALUES ('ScStartMenu', 'AppMenuFolder', 'BLADEC~1|BladeControl', 'CmpStartMenu', '[#FileAppExe]', NULL, 'BladeControl Hardware Control Suite', NULL, 'BladeControlIcon.exe', 0, 1, 'INSTALLDIR')"
    Invoke-MsiSql "INSERT INTO ``Shortcut`` (``Shortcut``, ``Directory_``, ``Name``, ``Component_``, ``Target``, ``Arguments``, ``Description``, ``Hotkey``, ``Icon_``, ``IconIndex``, ``ShowCmd``, ``WkDir``) VALUES ('ScDesktop', 'DesktopFolder', 'BLADEC~1|BladeControl', 'CmpDesktop', '[#FileAppExe]', NULL, 'BladeControl Hardware Control Suite', NULL, 'BladeControlIcon.exe', 0, 1, 'INSTALLDIR')"

    # Remove empty folders on uninstall (InstallMode = 2)
    Invoke-MsiSql "INSERT INTO ``RemoveFile`` (``FileKey``, ``Component_``, ``FileName``, ``DirProperty``, ``InstallMode``) VALUES ('RmStartMenuDir', 'CmpStartMenu', NULL, 'AppMenuFolder', 2)"
    Invoke-MsiSql "INSERT INTO ``RemoveFile`` (``FileKey``, ``Component_``, ``FileName``, ``DirProperty``, ``InstallMode``) VALUES ('RmInstallDir', 'CmpAppExe', NULL, 'INSTALLDIR', 2)"

    # Major upgrade rules & downgrade prevention (257 = VersionMinInclusive + MigrateFeatures; 2 = OnlyDetect)
    Invoke-MsiSql "INSERT INTO ``Upgrade`` (``UpgradeCode``, ``VersionMin``, ``VersionMax``, ``Language``, ``Attributes``, ``Remove``, ``ActionProperty``) VALUES ('$upgradeCode', '0.0.0', '$Version', NULL, 257, NULL, 'OLDERVERSIONFOUND')"
    Invoke-MsiSql "INSERT INTO ``Upgrade`` (``UpgradeCode``, ``VersionMin``, ``VersionMax``, ``Language``, ``Attributes``, ``Remove``, ``ActionProperty``) VALUES ('$upgradeCode', '$Version', NULL, NULL, 2, NULL, 'NEWERVERSIONFOUND')"
    Invoke-MsiSql "INSERT INTO ``LaunchCondition`` (``Condition``, ``Description``) VALUES ('Installed OR NOT NEWERVERSIONFOUND', 'A newer version of BladeControl is already installed.')"

    # Standard InstallExecuteSequence
    $execSeq = @(
        @('FindRelatedProducts',   $null, 100),
        @('LaunchConditions',      $null, 200),
        @('ValidateProductID',     $null, 700),
        @('CostInitialize',        $null, 800),
        @('FileCost',              $null, 900),
        @('CostFinalize',          $null, 1000),
        @('InstallValidate',       $null, 1400),
        @('InstallInitialize',     $null, 1500),
        @('RemoveExistingProducts',$null, 1525),
        @('ProcessComponents',     $null, 1600),
        @('UnpublishFeatures',     $null, 1800),
        @('RemoveRegistryValues',  $null, 2600),
        @('RemoveShortcuts',       $null, 3200),
        @('RemoveFiles',           $null, 3500),
        @('InstallFiles',          $null, 4000),
        @('CreateShortcuts',       $null, 4500),
        @('WriteRegistryValues',   $null, 5000),
        @('RegisterUser',          $null, 6000),
        @('RegisterProduct',       $null, 6100),
        @('PublishFeatures',       $null, 6300),
        @('PublishProduct',        $null, 6400),
        @('InstallFinalize',       $null, 6600)
    )
    foreach ($s in $execSeq) {
        Invoke-MsiSql "INSERT INTO ``InstallExecuteSequence`` (``Action``, ``Condition``, ``Sequence``) VALUES ('$($s[0])', NULL, $($s[2]))"
    }

    # Standard InstallUISequence
    $uiSeq = @(
        @('FindRelatedProducts', 100),
        @('LaunchConditions',    200),
        @('CostInitialize',      800),
        @('FileCost',            900),
        @('CostFinalize',        1000),
        @('ExecuteAction',       1300)
    )
    foreach ($s in $uiSeq) {
        Invoke-MsiSql "INSERT INTO ``InstallUISequence`` (``Action``, ``Condition``, ``Sequence``) VALUES ('$($s[0])', NULL, $($s[1]))"
    }

    # AdminExecuteSequence & AdminUISequence (enables msiexec /a administrative extraction & verification)
    $adminSeq = @(
        @('CostInitialize',      800),
        @('FileCost',            900),
        @('CostFinalize',        1000),
        @('InstallValidate',     1400),
        @('InstallInitialize',   1500),
        @('InstallAdminPackage', 3900),
        @('InstallFiles',        4000),
        @('InstallFinalize',     6600)
    )
    foreach ($s in $adminSeq) {
        Invoke-MsiSql "INSERT INTO ``AdminExecuteSequence`` (``Action``, ``Condition``, ``Sequence``) VALUES ('$($s[0])', NULL, $($s[1]))"
    }
    foreach ($s in @(@('CostInitialize',800),@('FileCost',900),@('CostFinalize',1000),@('ExecuteAction',1300))) {
        Invoke-MsiSql "INSERT INTO ``AdminUISequence`` (``Action``, ``Condition``, ``Sequence``) VALUES ('$($s[0])', NULL, $($s[1]))"
    }

    # Summary Information Stream (x64;1033, Schema 200, WordCount 10 = 2 [Compressed Internal CAB] | 8 [LUA Per-User No-UAC])
    $si = $db.SummaryInformation(20)
    $si.Property(1)  = 1252
    $si.Property(2)  = "BladeControl $Version Installation Database"
    $si.Property(3)  = 'BladeControl Hardware Control Suite'
    $si.Property(4)  = 'Ssecor'
    $si.Property(5)  = 'Installer,BladeControl,Hardware,Audio,Thermal'
    $si.Property(6)  = "Standard Windows Installer x64 MSI package for BladeControl v$Version"
    $si.Property(7)  = 'x64;1033'
    $si.Property(9)  = $packageCode
    $si.Property(14) = 200
    $si.Property(15) = 10
    $si.Property(18) = 'BladeControl Native MSI Builder'
    $si.Property(19) = 2
    $si.Persist()

    $db.Commit()
    [void][System.Runtime.InteropServices.Marshal]::FinalReleaseComObject($si)
    [void][System.Runtime.InteropServices.Marshal]::FinalReleaseComObject($db)
    [void][System.Runtime.InteropServices.Marshal]::FinalReleaseComObject($msi)
    $si = $null; $db = $null; $msi = $null
    [GC]::Collect()
    [GC]::WaitForPendingFinalizers()
    [GC]::Collect()

    Write-Host ("  [MSI] Built: $OutputMsiPath ({0:N0} bytes)" -f (Get-Item $OutputMsiPath).Length) -ForegroundColor Green
} finally {
    if (Test-Path $workDir) { Remove-Item $workDir -Recurse -Force -ErrorAction SilentlyContinue }
}

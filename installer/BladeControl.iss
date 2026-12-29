; Standard Inno Setup 6 installer script for BladeControl v1.1.0 (x64)
; Build with Inno Setup 6:
;   ISCC.exe /DSignToolCmd="signtool sign /fd SHA256 /tr http://timestamp.acs.microsoft.com /td SHA256 $f" installer\BladeControl.iss

#define MyAppName      "BladeControl"
#define MyAppVersion   "1.1.0"
#define MyAppPublisher "Ssecor"
#define MyAppURL       "https://github.com/bladecontrol/bladecontrol"
#define MyAppExeName   "BladeControl.exe"

[Setup]
AppId={{B24C6E10-7A3D-4F29-8E91-9A01C7B24D55}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=BladeControl-{#MyAppVersion}-InnoSetup-x64
SetupIconFile=..\assets\BladeControl.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
#ifdef SignToolCmd
SignTool=BladeSign $f
SignedUninstaller=yes
#endif

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "autostart"; Description: "Launch {#MyAppName} minimized when Windows starts"; GroupDescription: "Startup:"

[Files]
Source: "..\dist\BladeControl.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\assets\BladeControl.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\NOTICE.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#MyAppName}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\BladeControl.ico"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\BladeControl.ico"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "BladeControl"; ValueData: """{app}\{#MyAppExeName}"" --minimized"; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

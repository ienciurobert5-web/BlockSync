
#define MyAppName "BlockSync"
#define MyAppVersion "1.0.0"
#define MyAppExeName "BlockSync.exe"

[Setup]
AppId={{B71F9C32-8E42-4A56-9D31-BC2F81A640E7}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=BlockSync
DefaultDirName={autopf}\BlockSync
DefaultGroupName=BlockSync
UninstallDisplayIcon={app}\{#MyAppExeName}
SetupIconFile=Assets\BlockSync.ico
OutputDir=installer-output
OutputBaseFilename=BlockSync-Setup
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=admin
WizardStyle=modern
Compression=lzma2
SolidCompression=yes

[Tasks]
Name: "autostart"; Description: "Start BlockSync automatically when I sign in to Windows"; GroupDescription: "Startup options:"; Flags: checkedonce

[Files]
Source: "publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\BlockSync"; Filename: "{app}\BlockSync.exe"
Name: "{userstartup}\BlockSync"; Filename: "{app}\BlockSync.exe"; Tasks: autostart

[Run]
Filename: "{app}\BlockSync.exe"; Description: "Launch BlockSync now"; Flags: nowait postinstall skipifsilent

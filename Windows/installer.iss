; Inno Setup script for DevSweep on Windows. Installs for the current user
; only (no administrator rights), into %LOCALAPPDATA%\Programs\DevSweep.
; Built by scripts\package-windows-app.ps1; the version comes from there.
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\dist\DevSweep-app"
#endif

[Setup]
AppId={{6F1D2B8E-5C1A-4E57-9B0F-3D6A9C2E7B41}
AppName=DevSweep
AppVersion={#AppVersion}
AppPublisher=DevSweep
AppPublisherURL=https://github.com/karuneshpalekar/DevSweep
DefaultDirName={localappdata}\Programs\DevSweep
DefaultGroupName=DevSweep
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=DevSweep-{#AppVersion}-windows-x64-setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\DevSweep.exe

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{userprograms}\DevSweep"; Filename: "{app}\DevSweep.exe"

[Run]
Filename: "{app}\DevSweep.exe"; Description: "Open DevSweep"; Flags: nowait postinstall skipifsilent

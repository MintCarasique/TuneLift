; Build: ISCC /DAppVersion=1.0.0 /DSourceExe=C:\path\TuneLift.exe installer\TuneLift.iss
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceExe
  #define SourceExe "..\publish\TuneLift.exe"
#endif

[Setup]
; Never change AppId: Windows uses it to recognise updates.
AppId={{7C0B1B0E-5D0A-4C57-9C2B-0E6C6B7F3A51}
AppName=TuneLift
AppVersion={#AppVersion}
AppPublisher=MintCarasique
AppPublisherURL=https://github.com/MintCarasique/TuneLift
DefaultDirName={autopf}\TuneLift
DisableProgramGroupPage=yes
; Installs for the current user without administrator rights; the user can choose "for all users".
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\dist
OutputBaseFilename=TuneLift-{#AppVersion}-win-x64-setup
SetupIconFile=..\src\TuneLift\Assets\TuneLift.ico
UninstallDisplayIcon={app}\TuneLift.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "{#SourceExe}"; DestDir: "{app}"; DestName: "TuneLift.exe"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\TuneLift"; Filename: "{app}\TuneLift.exe"
Name: "{autodesktop}\TuneLift"; Filename: "{app}\TuneLift.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\TuneLift.exe"; Description: "{cm:LaunchProgram,TuneLift}"; Flags: nowait postinstall skipifsilent

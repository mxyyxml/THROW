; MacroHub installer (Inno Setup 6). Built by CI after dotnet publish; expects dist\MacroHub.exe.
; Settings live in %LocalAppData%\MacroHub, so they survive updates and uninstalling.
#define AppVersion GetEnv("MACROHUB_VERSION")
#if AppVersion == ""
  #define AppVersion "0.0.0"
#endif

[Setup]
AppId={{8C3B1E2A-5D74-4C9B-9E1F-4B2A6D7C9E10}
AppName=MacroHub
AppVersion={#AppVersion}
AppVerName=MacroHub {#AppVersion}
AppPublisher=MacroHub
AppPublisherURL=https://github.com/mxyyxml/THROW
DefaultDirName={autopf}\MacroHub
DefaultGroupName=MacroHub
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
OutputDir=..\dist
OutputBaseFilename=MacroHub-Setup
SetupIconFile=..\app\MacroHub\Assets\MacroHub.ico
UninstallDisplayIcon={app}\MacroHub.exe
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
CloseApplications=yes

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\dist\MacroHub.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\RELEASE_NOTES.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\MacroHub"; Filename: "{app}\MacroHub.exe"
Name: "{group}\Uninstall MacroHub"; Filename: "{uninstallexe}"
Name: "{autodesktop}\MacroHub"; Filename: "{app}\MacroHub.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\MacroHub.exe"; Description: "{cm:LaunchProgram,MacroHub}"; Flags: nowait postinstall skipifsilent
; silent installs come from the in-app updater: start the new version again
Filename: "{app}\MacroHub.exe"; Flags: nowait runasoriginaluser; Check: WizardSilent

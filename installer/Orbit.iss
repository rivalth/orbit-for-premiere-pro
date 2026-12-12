; Inno Setup script for Orbit for Premiere Pro (Windows installer).
; Saved as UTF-8 with BOM so the Turkish messages below compile correctly.
;
; Built by .github/workflows/release.yml. To build locally on Windows:
;   iscc /DAppVersion=0.1.0 /DSourceDir=..\out\stage installer\Orbit.iss
;
; SourceDir must contain:
;   helper\Orbit.exe        (published .NET helper, plus any side files)
;   plugin\Orbit.ccx        (optional, the packaged UXP plugin)
;   panel\manifest.json     (optional, the same plugin unpacked for UXP Developer Tool)

#ifndef AppVersion
  #define AppVersion "0.0.0-dev"
#endif
#ifndef SourceDir
  #define SourceDir "..\out\stage"
#endif
#ifndef OutputDir
  #define OutputDir "..\out\dist"
#endif

#define AppName "Orbit for Premiere Pro"
#define AppExe "Orbit.exe"
#define AppPublisher "Orbit for Premiere Pro contributors"
#define AppUrl "https://github.com/rivalth/orbit-for-premiere-pro"

[Setup]
; Never change AppId: it lets upgrades replace older installs.
AppId={{C701C760-B77B-47AC-92E6-C45E7D873B1E}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
AppUpdatesURL={#AppUrl}/releases
; Per-user install, no admin prompt. Users may still choose "all users".
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
DefaultDirName={autopf}\Orbit
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
LicenseFile=..\LICENSE
OutputDir={#OutputDir}
OutputBaseFilename=OrbitSetup-{#AppVersion}-win-x64
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
; Close a running helper before upgrading, restart it afterwards.
CloseApplications=yes
RestartApplications=yes
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\assets\orbit.ico

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"

[CustomMessages]
english.AutoStart=Start Orbit when I sign in to Windows
turkish.AutoStart=Windows'ta oturum açınca Orbit'i başlat
english.StartupGroup=Startup:
turkish.StartupGroup=Başlangıç:
english.InstallPanel=Install the Premiere Pro panel (needs the Creative Cloud app)
turkish.InstallPanel=Premiere Pro panelini kur (Creative Cloud uygulaması gerekir)

[Tasks]
Name: "autostart"; Description: "{cm:AutoStart}"; GroupDescription: "{cm:StartupGroup}"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\helper\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#SourceDir}\plugin\Orbit.ccx"; DestDir: "{app}\plugin"; Flags: ignoreversion skipifsourcedoesntexist
; Unpacked panel: UXP Developer Tool > Add Plugin > {app}\panel\manifest.json
Source: "{#SourceDir}\panel\*"; DestDir: "{app}\panel"; Flags: ignoreversion recursesubdirs createallsubdirs skipifsourcedoesntexist

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Orbit"; ValueData: """{app}\{#AppExe}"" --tray"; Flags: uninsdeletevalue; Tasks: autostart

[Run]
; Orbit.exe --install-panel runs Creative Cloud's plugin installer (UPIA) on plugin\Orbit.ccx
; and shows whether it worked. Simply opening the .ccx failed silently for testers.
Filename: "{app}\{#AppExe}"; Parameters: "--install-panel"; Description: "{cm:InstallPanel}"; Flags: postinstall skipifsilent waituntilterminated runasoriginaluser
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[UninstallRun]
Filename: "{cmd}"; Parameters: "/C taskkill /IM {#AppExe} /F"; Flags: runhidden; RunOnceId: "KillOrbit"

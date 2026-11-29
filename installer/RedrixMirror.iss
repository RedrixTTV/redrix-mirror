; ============================================================================
;  RedrixMirror - Inno Setup Skript (v1.0)
;  Screen Mirror Tool for capture cards (HDR -> SDR tonemapping).
;
;  Per-user installation (NO administrator / UAC needed) - installs into
;  %LOCALAPPDATA%\Programs\RedrixMirror. The exe and its config live together in one
;  writable folder (the app writes mirror_config.json / app_settings.json / mirror.log
;  next to it). Uninstalling removes the folder completely.
;
;  Build:  "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" RedrixMirror.iss
; ============================================================================

#define MyAppName "Redrix Mirror"
; Folder name on disk - no spaces, matches install.ps1 and the registry autostart value.
#define MyAppDirName "RedrixMirror"
#define MyAppVersion "1.21.0"
#define MyAppPublisher "Redrix"
#define MyAppURL "https://github.com/RedrixTTV/redrix-mirror"
#define MyAppExeName "RedrixMirror.exe"
; Project root relative to the .iss (which lives in installer\) - portable, no absolute build path.
#define SrcDir SourcePath + ".."

[Setup]
; Unique app ID (fixed - do NOT change it, or an update will not recognise the old install).
; New AppId for the rebrand: a 1.4.0 RitschyMirror install stays separate and is
; uninstalled from Windows Settings; it is not upgraded in place.
AppId={{5E1B7C92-3A64-4D08-9F2B-7C6A1E4D8B30}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
VersionInfoVersion={#MyAppVersion}
VersionInfoCompany={#MyAppPublisher}
VersionInfoProductName={#MyAppName}
VersionInfoDescription={#MyAppName} Setup

DefaultDirName={localappdata}\Programs\{#MyAppDirName}
DisableProgramGroupPage=yes
DefaultGroupName={#MyAppName}
AllowNoIcons=yes

; Per-user: no admin rights, no UAC prompt.
PrivilegesRequired=lowest

; 64-bit only (self-contained win-x64 Build).
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

; Laufende App vor (De-)Installation per Restart Manager schliessen.
CloseApplications=yes
RestartApplications=no

OutputDir={#SrcDir}\installer\out
OutputBaseFilename=Redrix-Mirror-Setup-{#MyAppVersion}
SetupIconFile={#SrcDir}\assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}

WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "autostart"; Description: "{cm:AutoStartProgram,{#MyAppName}}"; GroupDescription: "{cm:AutoStartProgramGroupDescription}"

[Files]
Source: "{#SrcDir}\publish\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
; Only lay down the default config if there is none yet (an update does NOT overwrite user settings).
Source: "{#SrcDir}\installer\default_config\mirror_config.json"; DestDir: "{app}"; Flags: onlyifdoesntexist

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Comment: "Screen Mirror Tool"
Name: "{group}\{#MyAppName} Settings"; Filename: "{app}\{#MyAppExeName}"; Parameters: "--settings"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
; Autostart uses the SAME HKCU\Run value that the Settings checkbox manages, so there is only
; ONE mechanism (no double autostart) and the checkbox always reflects reality.
; The value NAME must stay in step with SettingsForm.RunValue, so it is MyAppDirName
; ("RedrixMirror") and not the display name ("Redrix Mirror") - a space here would give the
; installer and the checkbox two separate entries.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; \
  ValueName: "{#MyAppDirName}"; ValueData: """{app}\{#MyAppExeName}"""; Tasks: autostart; \
  Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; Remove the files the program created (config/settings/log) and the folder itself.
Type: filesandordirs; Name: "{app}"

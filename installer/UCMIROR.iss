; UCMIROR (Universal Capture Mirror) installer (Inno Setup 6)
; Built by build.bat after "dotnet publish" has filled ..\publish

#define AppName "UCMIROR"
#define AppFullName "Universal Capture Mirror"
#ifndef AppVersion
  #define AppVersion "1.24.0"
#endif
#define AppExe "UCMIROR.exe"
#define AppPublisher "Redrix"
#define AppURL "https://github.com/RedrixTTV/redrix-mirror"
; Never change this GUID: it is how a new installer recognises an existing install.
#define AppGuid "495461F9-B579-4BC6-A8F2-9A6F4EF0D1FB"
; Before 1.24.0 this app was called Redrix Mirror. Setup removes those installs - the Program
; Files one (1.22.0-1.23.0) and the per-user one (up to 1.21.0) - so only UCMIROR is left.
; Their settings are copied over by the app itself on its first start.
#define OldGuid "A0275220-C650-42A8-8D21-A1528BF3225D"
#define OldPerUserGuid "5E1B7C92-3A64-4D08-9F2B-7C6A1E4D8B30"
#define OldExe "RedrixMirror.exe"
; Same Run value the app's "Start UCMIROR when I sign in" setting writes.
#define RunKey "Software\Microsoft\Windows\CurrentVersion\Run"
#define RunValue "UCMIROR"
#define OldRunValue "RedrixMirror"

[Setup]
AppId={{{#AppGuid}}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppURL}
AppSupportURL={#AppURL}
AppUpdatesURL={#AppURL}
; The "Select Destination Location" page lets you install anywhere.
DefaultDirName={autopf}\{#AppName}
; First install: you choose the folder. Updates: the same AppId finds the existing install,
; reuses its folder, shortcuts and options, and skips those pages.
DisableDirPage=auto
DisableProgramGroupPage=auto
UsePreviousAppDir=yes
UsePreviousTasks=yes
UsePreviousPrivileges=yes
VersionInfoVersion={#AppVersion}
VersionInfoCompany={#AppPublisher}
VersionInfoProductName={#AppName}
VersionInfoDescription={#AppName} ({#AppFullName}) Setup
DefaultGroupName={#AppName}
AllowNoIcons=yes
; Asks "install for all users (admin) or just me (no admin)".
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
; Setup closes the running app before replacing it, and reopens it after an update.
AppMutex=UCMIROR.SingleInstance.Mutex
CloseApplications=force
RestartApplications=yes
SetupIconFile=..\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
OutputDir=..\dist
OutputBaseFilename={#AppName}-{#AppVersion}-Setup

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon";   Description: "Create a &desktop shortcut";              GroupDescription: "Shortcuts:"
Name: "startmenuicon"; Description: "Create a &Start menu shortcut";           GroupDescription: "Shortcuts:"
Name: "startup";       Description: "Start {#AppName} when you &sign in (in the tray)"; GroupDescription: "Startup:"; Flags: unchecked

[Files]
; The app. mirror_config.json is left out here: the starting config below is the one an install uses.
Source: "..\publish\*"; Excludes: "mirror_config.json"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; Starting settings for a first run (copied into %LocalAppData%\UCMIROR the first time the
; app starts, if you have no settings there yet). Never overwritten on an update.
Source: "default_config\mirror_config.json"; DestDir: "{app}"; Flags: onlyifdoesntexist

[Icons]
Name: "{group}\{#AppName}";           Filename: "{app}\{#AppExe}"; Tasks: startmenuicon
Name: "{group}\{#AppName} Settings";  Filename: "{app}\{#AppExe}"; Parameters: "--settings"; Tasks: startmenuicon
Name: "{group}\Uninstall {#AppName}"; Filename: "{uninstallexe}"; Tasks: startmenuicon
Name: "{autodesktop}\{#AppName}";     Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; Same value the app's "Start UCMIROR when I sign in" setting uses, so the two stay in step.
Root: HKCU; Subkey: "{#RunKey}"; ValueType: string; ValueName: "{#RunValue}"; \
  ValueData: """{app}\{#AppExe}"""; Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{app}\{#AppExe}"; Description: "Launch {#AppName} now"; Flags: nowait postinstall skipifsilent

[Code]
var
  // Whether the app was set to start at sign-in before this setup ran - by an earlier
  // installer or by the app's own setting. The Run value is the one source of truth for it.
  StartedAtSignIn: Boolean;
  StartupTaskSynced: Boolean;

function InitializeSetup: Boolean;
var
  Installed: String;
begin
  Result := True;
  // Under either name: a Redrix Mirror that started at sign-in carries on doing so as UCMIROR.
  StartedAtSignIn := RegValueExists(HKCU, '{#RunKey}', '{#RunValue}') or
                     RegValueExists(HKCU, '{#RunKey}', '{#OldRunValue}');
  if RegQueryStringValue(HKLM, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{{#AppGuid}}_is1', 'DisplayVersion', Installed) or
     RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{{#AppGuid}}_is1', 'DisplayVersion', Installed) then
  begin
    if (Installed = '{#AppVersion}') and (not WizardSilent) then
      Result := MsgBox('{#AppName} {#AppVersion} is already installed. Reinstall it?', mbConfirmation, MB_YESNO) = IDYES;
  end;
end;

// The startup option shows what is actually set right now, whichever way it was set, rather
// than what was ticked at the last install.
procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID = wpSelectTasks) and (not StartupTaskSynced) then
  begin
    StartupTaskSynced := True;
    if StartedAtSignIn then WizardSelectTasks('startup') else WizardSelectTasks('!startup');
  end;
end;

// Silently run one old install's uninstaller, if that install is there.
procedure RemoveOld(Root: Integer; Guid: String);
var
  Uninstaller: String;
  ResultCode: Integer;
begin
  if RegQueryStringValue(Root, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{' + Guid + '}_is1', 'UninstallString', Uninstaller) then
  begin
    Uninstaller := RemoveQuotes(Uninstaller);
    if FileExists(Uninstaller) then
      Exec(Uninstaller, '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  end;
end;

// Remove Redrix Mirror (this app's old name), so the two never run side by side. Its
// uninstallers remove only the program folder and shortcuts; its settings in
// %LocalAppData%\RedrixMirror are kept, and the app copies them over on its first start.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  Result := '';
  // A running Redrix Mirror would hold its files open; it is being replaced, so close it.
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#OldExe}', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  RemoveOld(HKLM, '{#OldGuid}');
  RemoveOld(HKCU, '{#OldGuid}');
  RemoveOld(HKCU, '{#OldPerUserGuid}');
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep <> ssPostInstall then Exit;
  // The old name's entry is never wanted any more; the new one below takes its place.
  RegDeleteValue(HKCU, '{#RunKey}', '{#OldRunValue}');
  if WizardSilent then
  begin
    // No tasks page was shown: keep start-at-sign-in exactly as it was before setup ran, now
    // pointing at this install (an older copy's entry may have been removed with it above).
    if StartedAtSignIn then
      RegWriteStringValue(HKCU, '{#RunKey}', '{#RunValue}', '"' + ExpandConstant('{app}\{#AppExe}') + '"')
    else
      RegDeleteValue(HKCU, '{#RunKey}', '{#RunValue}');
  end
  else if not WizardIsTaskSelected('startup') then
    // Unticked: make sure no entry is left - including one pointing at a removed older copy.
    RegDeleteValue(HKCU, '{#RunKey}', '{#RunValue}');
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
  begin
    // The app may have added itself to startup from its own settings.
    RegDeleteValue(HKCU, '{#RunKey}', '{#RunValue}');
    if (not UninstallSilent) and
       (MsgBox('Also delete your {#AppName} settings and log?', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES) then
      DelTree(ExpandConstant('{localappdata}\{#AppName}'), True, True, True);
  end;
end;

; Redrix Mirror installer (Inno Setup 6)
; Built by build.bat after "dotnet publish" has filled ..\publish

#define AppName "Redrix Mirror"
#ifndef AppVersion
  #define AppVersion "1.22.0"
#endif
#define AppExe "RedrixMirror.exe"
#define AppPublisher "Redrix"
#define AppURL "https://github.com/RedrixTTV/redrix-mirror"
; Never change this GUID: it is how a new installer recognises an existing install.
#define AppGuid "A0275220-C650-42A8-8D21-A1528BF3225D"
; The per-user installer used up to v1.21.0 (in %LocalAppData%\Programs\RedrixMirror). Setup
; removes that copy when installing here, so there is only ever one Redrix Mirror installed.
#define OldPerUserGuid "5E1B7C92-3A64-4D08-9F2B-7C6A1E4D8B30"
; Same Run value the app's "Start Redrix Mirror when I sign in" setting writes.
#define RunKey "Software\Microsoft\Windows\CurrentVersion\Run"
#define RunValue "RedrixMirror"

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
VersionInfoDescription={#AppName} Setup
DefaultGroupName={#AppName}
AllowNoIcons=yes
; Asks "install for all users (admin) or just me (no admin)".
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
; Setup closes the running app before replacing it, and reopens it after an update.
AppMutex=RedrixMirror.SingleInstance.Mutex
CloseApplications=force
RestartApplications=yes
SetupIconFile=..\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
OutputDir=..\dist
OutputBaseFilename=RedrixMirror-Setup-{#AppVersion}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon";   Description: "Create a &desktop shortcut";              GroupDescription: "Shortcuts:"
Name: "startmenuicon"; Description: "Create a &Start menu shortcut";           GroupDescription: "Shortcuts:"
Name: "startup";       Description: "Start {#AppName} when you &sign in (in the tray)"; GroupDescription: "Startup:"; Flags: unchecked

[Files]
; The app. mirror_config.json is left out here: the starting config below is the one an install uses.
Source: "..\publish\*"; Excludes: "mirror_config.json"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; Starting settings for a first run (copied into %LocalAppData%\RedrixMirror the first time the
; app starts, if you have no settings there yet). Never overwritten on an update.
Source: "default_config\mirror_config.json"; DestDir: "{app}"; Flags: onlyifdoesntexist

[Icons]
Name: "{group}\{#AppName}";           Filename: "{app}\{#AppExe}"; Tasks: startmenuicon
Name: "{group}\{#AppName} Settings";  Filename: "{app}\{#AppExe}"; Parameters: "--settings"; Tasks: startmenuicon
Name: "{group}\Uninstall {#AppName}"; Filename: "{uninstallexe}"; Tasks: startmenuicon
Name: "{autodesktop}\{#AppName}";     Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; Same value the app's "Start Redrix Mirror when I sign in" setting uses, so the two stay in step.
Root: HKCU; Subkey: "{#RunKey}"; ValueType: string; ValueName: "{#RunValue}"; \
  ValueData: """{app}\{#AppExe}"""; Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{app}\{#AppExe}"; Description: "Launch {#AppName} now"; Flags: nowait postinstall skipifsilent

[Code]
var
  // Whether Redrix Mirror was set to start at sign-in before this setup ran - by an earlier
  // installer or by the app's own setting. The Run value is the one source of truth for it.
  StartedAtSignIn: Boolean;
  StartupTaskSynced: Boolean;

function InitializeSetup: Boolean;
var
  Installed: String;
begin
  Result := True;
  StartedAtSignIn := RegValueExists(HKCU, '{#RunKey}', '{#RunValue}');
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

// Remove the per-user copy older versions installed, so the two never run side by side. Its
// uninstaller removes only that program folder and its shortcuts; settings in
// %LocalAppData%\RedrixMirror are not touched.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Uninstaller: String;
  ResultCode: Integer;
begin
  Result := '';
  if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{{#OldPerUserGuid}}_is1', 'UninstallString', Uninstaller) then
  begin
    Uninstaller := RemoveQuotes(Uninstaller);
    if FileExists(Uninstaller) then
      Exec(Uninstaller, '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep <> ssPostInstall then Exit;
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
       (MsgBox('Also delete your Redrix Mirror settings and log?', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES) then
      DelTree(ExpandConstant('{localappdata}\RedrixMirror'), True, True, True);
  end;
end;

; Builds ProjectTracker-Setup.exe. Installs for this user only, so it needs no administrator rights.
; iscc /DMyVersion=1.2.0 /DMyExe=C:\path\ProjectTracker.exe /DMyOut=C:\path setup.iss
[Setup]
AppId={{6F1B0E52-5C1C-4B7E-9B7E-2D8B7A4E1C11}
AppName=Project Tracker
AppVersion={#MyVersion}
AppVerName=Project Tracker {#MyVersion}
AppPublisher=daily-t0m
VersionInfoVersion={#MyVersion}
DefaultDirName={localappdata}\Programs\Project Tracker
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
CloseApplications=no
Compression=none
WizardStyle=modern
SetupIconFile=..\App\Icon.ico
UninstallDisplayIcon={app}\ProjectTracker.exe
UninstallDisplayName=Project Tracker
OutputDir={#MyOut}
OutputBaseFilename=ProjectTracker-Setup

[Tasks]
Name: desktopicon; Description: "Put an icon on the desktop"; Flags: unchecked

[Files]
Source: "{#MyExe}"; DestDir: "{app}"; DestName: "ProjectTracker.exe"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\Project Tracker"; Filename: "{app}\ProjectTracker.exe"
Name: "{userdesktop}\Project Tracker"; Filename: "{app}\ProjectTracker.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "ProjectTracker"; Flags: uninsdeletevalue dontcreatekey

[Run]
Filename: "{app}\ProjectTracker.exe"; Description: "Open Project Tracker"; Flags: nowait postinstall

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM ProjectTracker.exe"; Flags: runhidden; RunOnceId: "Close"

[UninstallDelete]
Type: files; Name: "{app}\ProjectTracker.previous.exe"

[Code]
{ The CPU temperature reader sits outside this user's folder, so taking it away needs Windows' approval. }
procedure CurUninstallStepChanged(Step: TUninstallStep);
var Code: Integer;
begin
  if (Step = usUninstall) and RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\ProjectTrackerCpu') then
    ShellExec('runas', ExpandConstant('{app}\ProjectTracker.exe'), '--cpu-reader-remove', '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

function Exe: String; begin Result := ExpandConstant('{app}\ProjectTracker.exe'); end;
function Previous: String; begin Result := ExpandConstant('{app}\ProjectTracker.previous.exe'); end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var Code: Integer;
begin
  Result := '';
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM ProjectTracker.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(800);
  if FileExists(Exe) then FileCopy(Exe, Previous, False);
end;

{ The new version has to open its window once, unseen. If it can't, the old version goes back. }
procedure CurStepChanged(CurStep: TSetupStep);
var Code: Integer;
begin
  if CurStep <> ssPostInstall then Exit;
  if Exec(Exe, '--selftest', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0) then Exit;
  if FileExists(Previous) then begin
    FileCopy(Previous, Exe, False);
    SuppressibleMsgBox('The new version did not start, so the old one was put back.', mbError, MB_OK, IDOK);
  end else
    SuppressibleMsgBox('Project Tracker did not start on this PC.', mbError, MB_OK, IDOK);
end;

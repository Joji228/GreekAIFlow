; The setup of Greek AI Flow (Inno Setup 6). It installs for the user alone (no administrator), into a folder they can
; change, with a Start menu entry and an entry in Windows' Installed apps. Built by .github/workflows/windows.yml:
;   ISCC /DAppVersion=1.2.3 /DPackage=<folder with GreekAIFlow-1.2.3.exe> installer\GreekAIFlow.iss
; Greek.isl is Inno Setup's user-contributed Greek translation (its header names the authors).

[Setup]
; Never change the AppId: the app finds itself by it (Setup.cs), and a new setup upgrades the old one through it.
AppId={{B6629F79-BA3A-4746-8E2F-6C2731C60AA7}
AppName=Greek AI Flow
AppVersion={#AppVersion}
AppVerName=Greek AI Flow {#AppVersion}
AppPublisher=Joji228
AppPublisherURL=https://github.com/Joji228/GreekAIFlow
AppSupportURL=https://github.com/Joji228/GreekAIFlow/issues
VersionInfoVersion={#AppVersion}
PrivilegesRequired=lowest
; In this mode {autopf} is %LocalAppData%\Programs. A folder picked elsewhere gets "Greek AI Flow" added to it.
DefaultDirName={autopf}\Greek AI Flow
DisableProgramGroupPage=yes
; nothing left to confirm after the folder and the shortcut: that page's button says Install
DisableReadyPage=yes
; no language question when Windows is Greek or English: the app follows Windows' language too
ShowLanguageDialog=auto
SetupMutex=GreekAIFlowSetup
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..
OutputBaseFilename=GreekAIFlow-Setup
SetupIconFile=..\src\GreekAIFlow.App\app.ico
UninstallDisplayIcon={app}\GreekAIFlow.exe
UninstallDisplayName=Greek AI Flow
Compression=lzma2/max
SolidCompression=yes
; dark like the app, in the app's own background colour (Canvas: Bg)
WizardStyle=modern dark hidebevels
WizardBackColor=#211c18
WizardImageBackColor=#211c18
WizardSmallImageBackColor=#211c18
WizardImageFile=wizard-side.png
WizardSmallImageFile=wizard-mark.png
; the running app is closed by the code below, by asking it
CloseApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "el"; MessagesFile: "Greek.isl"

[Messages]
; the one question of the uninstall: it takes everything with it
en.ConfirmUninstall=Remove %1?%n%nThis also deletes your settings, word lists and downloaded models.
el.ConfirmUninstall=Να αφαιρεθεί το %1;%n%nΔιαγράφονται και οι ρυθμίσεις, οι λίστες λέξεων και τα μοντέλα που κατεβάσατε.

; the last page before the copying has an Install button, not a Next
en.SelectTasksLabel2=Choose any extras, then click Install.
el.SelectTasksLabel2=Διαλέξτε ό,τι επιπλέον θέλετε και πατήστε Εγκατάσταση.
; it lives by the clock, with no window of its own to find
en.FinishedLabel=Greek AI Flow is installed. You will find it by the clock: the ρ icon.
el.FinishedLabel=Το Greek AI Flow εγκαταστάθηκε. Θα το βρείτε δίπλα στο ρολόι: το εικονίδιο ρ.
en.FinishedLabelNoIcons=Greek AI Flow is installed. You will find it by the clock: the ρ icon.
el.FinishedLabelNoIcons=Το Greek AI Flow εγκαταστάθηκε. Θα το βρείτε δίπλα στο ρολόι: το εικονίδιο ρ.

[CustomMessages]
en.OpenApp=Open Greek AI Flow
el.OpenApp=Άνοιγμα του Greek AI Flow
en.DesktopShortcut=Put a shortcut on the desktop
el.DesktopShortcut=Συντόμευση στην επιφάνεια εργασίας
en.StillRunning=Greek AI Flow is still running. Close it (right-click the ρ by the clock, Exit) and try again.
el.StillRunning=Το Greek AI Flow τρέχει ακόμα. Κλείστε το (δεξί κλικ στο ρ δίπλα στο ρολόι, Έξοδος) και δοκιμάστε ξανά.
en.NoProgramFilesTitle=Choose another folder
el.NoProgramFilesTitle=Διαλέξτε άλλον φάκελο
en.NoProgramFiles=Program Files and Windows are not possible: every update there would need an administrator.
el.NoProgramFiles=Όχι μέσα στο Program Files ή στα Windows: εκεί κάθε ενημέρωση θα ζητούσε διαχειριστή.

[Tasks]
Name: "desktop"; Description: "{cm:DesktopShortcut}"; Flags: unchecked

[Files]
Source: "{#Package}\GreekAIFlow-{#AppVersion}.exe"; DestDir: "{app}"; DestName: "GreekAIFlow.exe"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Greek AI Flow"; Filename: "{app}\GreekAIFlow.exe"
Name: "{autodesktop}\Greek AI Flow"; Filename: "{app}\GreekAIFlow.exe"; Tasks: desktop

[Run]
Filename: "{app}\GreekAIFlow.exe"; Parameters: "--welcome"; Description: "{cm:OpenApp}"; Flags: nowait postinstall skipifsilent
; an update started by the app itself (it passes /update=1) brings it back
Filename: "{app}\GreekAIFlow.exe"; Parameters: "--updated"; Flags: nowait; Check: IsUpdate

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

function IsUpdate: Boolean;
begin
  Result := ExpandConstant('{param:update|0}') = '1';
end;

// Asks a running copy to close, as Exit in its menu would, and waits for it (its mutex goes when it has ended).
function CloseApp: Boolean;
var
  Window: HWND;
  I: Integer;
begin
  Window := FindWindowByClassName('GreekAIFlow.Tray');
  if Window <> 0 then
    PostMessage(Window, 16, 0, 0);   // WM_CLOSE
  for I := 1 to 150 do
  begin
    if not CheckForMutexes('GreekAIFlow') then
      Break;
    Sleep(100);
  end;
  Result := not CheckForMutexes('GreekAIFlow');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if not CloseApp then
    Result := CustomMessage('StillRunning');
end;

function Under(Folder, Root: String): Boolean;
begin
  Result := Pos(Lowercase(AddBackslash(Root)), Lowercase(AddBackslash(Folder))) = 1;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID = wpSelectDir) and (Under(WizardDirValue, ExpandConstant('{commonpf64}')) or
     Under(WizardDirValue, ExpandConstant('{commonpf32}')) or Under(WizardDirValue, ExpandConstant('{win}'))) then
  begin
    SuppressibleTaskDialogMsgBox(CustomMessage('NoProgramFilesTitle'), CustomMessage('NoProgramFiles'),
      mbInformation, MB_OK, [], 0, IDOK);
    Result := False;
  end;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpSelectTasks then
    WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall);
end;

// Everything the app made: settings, word lists, logs, downloaded and added models, downloaded updates.
procedure DeleteData;
begin
  DelTree(ExpandConstant('{userappdata}\GreekAIFlow'), True, True, True);
  DelTree(ExpandConstant('{localappdata}\GreekAIFlow'), True, True, True);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    // one run as administrator cannot be asked to close from here: then the person closes it
    while not CloseApp do
      if SuppressibleMsgBox(CustomMessage('StillRunning'), mbError, MB_RETRYCANCEL, IDCANCEL) <> IDRETRY then
        Break;
    RegDeleteValue(HKCU, RunKey, 'GreekAIFlow');   // "start with Windows"
    DeleteData;
  end
  else if CurUninstallStep = usPostUninstall then
    DeleteData;   // whatever was still held a moment ago
end;

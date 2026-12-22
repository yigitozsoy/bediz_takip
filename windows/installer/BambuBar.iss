; bediz for Windows: the installer (ledger P5.1, O10). Inno Setup 6.7 or later, per user, no admin: installs to
; %LOCALAPPDATA%\Programs\bediz. One installer per architecture, built from the install image CI stages in
; build\windows\<rid>\ (dotnet publish + ffmpeg\ + Rainmeter\ + Skins\ + LICENSE.txt + THIRD-PARTY-NOTICES.txt):
;
;   ISCC /DAppVersion=3.0 /DArch=x64 /DSourceDir=<repo>\build\windows\win-x64 /DOutputDir=<repo>\build\installer BambuBar.iss
;
; AppVersion comes from windows\tools\version.ps1 (project.yml's MARKETING_VERSION, the one version line). Arch is x64
; or arm64; both carry the x64 Rainmeter, which runs under emulation on ARM64 (D9).
;
; Silent updates: /VERYSILENT /SUPPRESSMSGBOXES /NORESTART. A running bediz from this folder, and the Rainmeter
; it started from Rainmeter\, are stopped before the files are replaced; after a silent install the app is started
; again (with --background when it had been started with it, i.e. at sign-in), after an interactive one the last
; page offers to open it.
; Uninstall stops both, removes the bediz:// and AppUserModelID keys, the sign-in (Run) entry and the .rmskin
; association our Rainmeter registers, and keeps the user's data (%APPDATA%\bediz, %LOCALAPPDATA%\bediz,
; the access codes in Credential Manager) unless the user says so, or /PURGE=1 on a silent uninstall.
;
; beta → bediz (tamga family): bediz was called beta, installed in %LOCALAPPDATA%\Programs\BetaMonitor as beta.exe.
; The AppId stays, so this installs over it: the old copy (and its Rainmeter) is stopped, its folder removed after the
; install, its shortcuts, betamonitor:// link, AppUserModelID and sign-in entry replaced by bediz's. The app itself
; renames the data folders (Platform\LegacyData.cs) and reads beta's saved access codes (Platform\CredentialStore.cs).
;
; Signing (ledger section 9, not yet): sign bediz.exe in the image first, then pass a sign tool named "bediz" and define
; SignTool, and Inno signs the installer and its uninstaller:
;   ISCC "/Sbediz=signtool sign /fd SHA256 /f <pfx> /p <password> /tr http://timestamp.digicert.com /td SHA256 $f" /DSignTool=bediz ...

#ifndef AppVersion
  #error Pass /DAppVersion=X.Y (windows\tools\version.ps1)
#endif
#ifndef Arch
  #error Pass /DArch=x64 or /DArch=arm64
#endif
#ifndef SourceDir
  #error Pass /DSourceDir=<the install image, build\windows\win-x64 or win-arm64>
#endif
#ifndef OutputDir
  #define OutputDir "..\..\build\installer"
#endif

#if Arch == "x64"
  #define Architectures "x64os"
#elif Arch == "arm64"
  #define Architectures "arm64"
#else
  #error Arch must be x64 or arm64
#endif

; The same as Brand.AppUserModelId: the Start menu shortcut carries it so Windows ties the shortcut, the
; taskbar button and the toasts together (P3.7).
#define AppUserModelId "tamga.bediz"
; What beta (and its Beta Monitor test build) registered, cleaned up on the way in.
#define LegacyAppUserModelId "BetaMonitor.App"
#define LegacyScheme "betamonitor"

[Setup]
; Never change AppId: updates find the installed copy by it. (It is beta's: bediz installs over beta, beside Bambu Bar.)
AppId={{40AB2714-4329-4530-81BD-5ECDC7D268D0}
AppName=bediz
AppVersion={#AppVersion}
AppVerName=bediz {#AppVersion}
AppPublisher=tamga
AppPublisherURL=https://github.com/yigitozsoy/bediz_takip
AppSupportURL=https://github.com/yigitozsoy/bediz_takip/issues
AppUpdatesURL=https://github.com/yigitozsoy/bediz_takip/releases
AppCopyright=bediz, based on Bambu Bar (C) 2026 NINA LABS, LLC. MIT License.
VersionInfoVersion={#AppVersion}.0
VersionInfoProductName=bediz
VersionInfoDescription=bediz Setup
VersionInfoCompany=tamga
PrivilegesRequired=lowest
DefaultDirName={autopf}\bediz
; beta's folder (Programs\BetaMonitor) must not be reused: the new one is always Programs\bediz, the old is removed.
UsePreviousAppDir=no
UsePreviousGroup=no
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
ArchitecturesAllowed={#Architectures}
ArchitecturesInstallIn64BitMode={#Architectures}
MinVersion=10.0.18362
; We stop our own processes (PrepareToInstall); Restart Manager would only ask about others.
CloseApplications=no
RestartIfNeededByRun=no
WizardStyle=modern dynamic windows11 hidebevels
; Plain, as kamug: white, or YouTube black when Windows is dark, with the logo's letter alone
; (windows\branding\make_logo.py draws art\*.png); Inno picks the size for the screen's scale.
WizardBackColor=#ffffff
WizardBackColorDynamicDark=#0f0f0f
WizardImageBackColor=#ffffff
WizardImageBackColorDynamicDark=#0f0f0f
WizardSmallImageBackColor=#ffffff
WizardSmallImageBackColorDynamicDark=#0f0f0f
WizardImageFile=art\large-light-*.png
WizardImageFileDynamicDark=art\large-dark-*.png
WizardSmallImageFile=art\small-light-*.png
WizardSmallImageFileDynamicDark=art\small-dark-*.png
DisableWelcomePage=no
; Windows' own language, Turkish or English, without asking.
ShowLanguageDialog=auto
SetupIconFile=..\src\BambuBar.Windows\Assets\bediz.ico
UninstallDisplayIcon={app}\bediz.exe
UninstallDisplayName=bediz
OutputDir={#OutputDir}
; "-windows-<arch>" stays in the name: the update feed (AppcastWriter) tells the two installers apart by it.
OutputBaseFilename=bediz-setup-{#AppVersion}-windows-{#Arch}
Compression=lzma2/max
SolidCompression=yes
#ifdef SignTool
SignTool={#SignTool}
SignedUninstaller=yes
#endif

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"

[Messages]
tr.WelcomeLabel1=bediz
tr.WelcomeLabel2=Bambu Lab yazıcıların Windows tepsisinde: baskının ilerlemesi, kamera, filament ve uyarılar.%n%nSürüm {#AppVersion}. Yalnızca senin için kurulur, yönetici izni gerekmez.
tr.FinishedHeadingLabel=bediz hazır
tr.FinishedLabel=bediz saatin yanındaki tepside durur. Simgesi gizlendiyse oradaki ^ işaretine tıklayıp görev çubuğuna sürükle.
tr.FinishedLabelNoIcons=bediz saatin yanındaki tepside durur. Simgesi gizlendiyse oradaki ^ işaretine tıklayıp görev çubuğuna sürükle.
; The welcome page is the only one before the files go in: its button installs, without a "click Next" line.
tr.ButtonNext=&Kur
tr.ClickNext=
en.WelcomeLabel1=bediz
en.WelcomeLabel2=Your Bambu Lab printers in the Windows tray: the print's progress, the camera, filament and alerts.%n%nVersion {#AppVersion}. Installs just for you; no administrator needed.
en.FinishedHeadingLabel=bediz is ready
en.FinishedLabel=bediz lives in the tray, by the clock. If Windows tucked its icon away, click ^ there and drag it onto the taskbar.
en.FinishedLabelNoIcons=bediz lives in the tray, by the clock. If Windows tucked its icon away, click ^ there and drag it onto the taskbar.
; The welcome page is the only one before the files go in: its button installs, without a "click Next" line.
en.ButtonNext=&Install
en.ClickNext=

[CustomMessages]
tr.RemoveUserData=bediz ayarları, baskı geçmişi ve widget'lar da bu bilgisayardan silinsin mi?%n%nYazıcı erişim kodları Windows Kimlik Bilgisi Yöneticisi'nde kalır.
en.RemoveUserData=Also remove your bediz settings, print history and widgets from this PC?%n%nPrinter access codes stay in Windows Credential Manager.

[InstallDelete]
; Folders the image owns wholesale: an update replaces them instead of leaving old files behind.
Type: filesandordirs; Name: "{app}\Assets"
Type: filesandordirs; Name: "{app}\ffmpeg"
Type: filesandordirs; Name: "{app}\Rainmeter"
Type: filesandordirs; Name: "{app}\Skins"
; The old names' Start menu shortcuts: beta, and its first test build Beta Monitor.
Type: files; Name: "{autoprograms}\beta.lnk"
Type: files; Name: "{autoprograms}\Beta Monitor.lnk"
Type: files; Name: "{autodesktop}\beta.lnk"

[Files]
Source: "{#SourceDir}\*"; Excludes: "*.pdb"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\bediz"; Filename: "{app}\bediz.exe"; AppUserModelID: "{#AppUserModelId}"

[Registry]
; bediz:// links (widget clicks, toasts), as Platform\Registration.cs writes them too.
Root: HKCU; Subkey: "Software\Classes\bediz"; ValueType: string; ValueName: ""; ValueData: "URL:bediz"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\bediz"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\bediz\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\bediz.exe"",0"
Root: HKCU; Subkey: "Software\Classes\bediz\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\bediz.exe"" ""%1"""
; The AppUserModelID's name and icon for toasts, as Notifications\AppIdentity.cs writes them too.
Root: HKCU; Subkey: "Software\Classes\AppUserModelId\{#AppUserModelId}"; ValueType: string; ValueName: "DisplayName"; ValueData: "bediz"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\AppUserModelId\{#AppUserModelId}"; ValueType: string; ValueName: "IconUri"; ValueData: "{app}\AppIcon.png"

[Run]
; After a silent update: back as it was (the tray only when it had been started that way).
Filename: "{app}\bediz.exe"; Parameters: "{code:RelaunchParameters}"; Flags: nowait; Check: RelaunchAfterSilentInstall
Filename: "{app}\bediz.exe"; Description: "{cm:LaunchProgram,bediz}"; Flags: postinstall nowait skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  StartupApprovedKey = 'Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run';
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{40AB2714-4329-4530-81BD-5ECDC7D268D0}_is1';

var
  WasRunning: Boolean;
  WasInTray: Boolean;
  { Where beta (or an earlier bediz) was installed, from the uninstall entry; '' when nothing was. }
  OldAppDir: String;

{ Ends every process called Name whose executable is inside Folder (with its trailing backslash), so a copy or a
  Rainmeter run from anywhere else is left alone. Returns how many; InTray is set when one was started with
  --background. }
function StopProcesses(const Name, Folder: String; var InTray: Boolean): Integer;
var
  Locator, Service, Items, Item: Variant;
  I: Integer;
  Path, Line: String;
begin
  Result := 0;
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Service := Locator.ConnectServer('.', 'root\CIMV2');
    Items := Service.ExecQuery('SELECT ProcessId, ExecutablePath, CommandLine FROM Win32_Process WHERE Name = ''' + Name + '''');
    for I := 0 to Items.Count - 1 do
    begin
      Item := Items.ItemIndex(I);
      if not VarIsNull(Item.ExecutablePath) then
      begin
        Path := Item.ExecutablePath;
        if CompareText(Copy(Path, 1, Length(Folder)), Folder) = 0 then
        begin
          if not VarIsNull(Item.CommandLine) then
          begin
            Line := Item.CommandLine;
            if Pos('--background', Line) > 0 then InTray := True;
          end;
          Log('Stopping ' + Path);
          Item.Terminate(0);
          Result := Result + 1;
        end;
      end;
    end;
  except
    Log('Could not list or stop ' + Name + ': ' + GetExceptionMessage);
  end;
end;

{ The app first (it would restart its Rainmeter), then its Rainmeter, for one install folder. }
function StopProcessesIn(Folder: String; var InTray: Boolean): Boolean;
var
  Ignored: Boolean;
begin
  Folder := AddBackslash(Folder);
  Result := StopProcesses('bediz.exe', Folder, InTray) > 0;
  if StopProcesses('beta.exe', Folder, InTray) > 0 then Result := True;
  if StopProcesses('BetaMonitor.exe', Folder, InTray) > 0 then Result := True;
  if StopProcesses('Rainmeter.exe', Folder + 'Rainmeter\', Ignored) > 0 then Result := True;
end;

{ This install's folder and, on the update from beta, the old one. }
function StopOurProcesses(var InTray: Boolean): Boolean;
begin
  Result := StopProcessesIn(ExpandConstant('{app}'), InTray);
  if (OldAppDir <> '') and StopProcessesIn(OldAppDir, InTray) then Result := True;
  if Result then Sleep(1000);
end;

function SameFolder(const A, B: String): Boolean;
begin
  Result := CompareText(RemoveBackslashUnlessRoot(A), RemoveBackslashUnlessRoot(B)) = 0;
end;

{ The previous install's folder: HKCU for a per-user install (this one), HKLM if one was ever made for all users. }
function InitializeSetup: Boolean;
begin
  OldAppDir := '';
  if not RegQueryStringValue(HKCU, UninstallKey, 'Inno Setup: App Path', OldAppDir) then
    if not RegQueryStringValue(HKLM, UninstallKey, 'Inno Setup: App Path', OldAppDir) then
      OldAppDir := '';
  if OldAppDir <> '' then Log('Previous install: ' + OldAppDir);
  Result := True;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  WasInTray := False;
  WasRunning := StopOurProcesses(WasInTray);
  Result := '';
end;

{ Our Rainmeter registers .rmskin for this user when nothing else has (it runs with its settings outside its own
  folder): remove that only when it points into Folder's Rainmeter. }
procedure RemoveRmskinAssociation(const Folder: String);
var
  Command, Rainmeter: String;
begin
  Rainmeter := Lowercase(AddBackslash(Folder) + 'Rainmeter\');
  if RegQueryStringValue(HKCU, 'Software\Classes\Rainmeter.SkinInstaller\shell\open\command', '', Command) and
     (Pos(Rainmeter, Lowercase(Command)) > 0) then
  begin
    RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\Rainmeter.SkinInstaller');
    if RegQueryStringValue(HKCU, 'Software\Classes\.rmskin', '', Command) and (Command = 'Rainmeter.SkinInstaller') then
      RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\.rmskin');
  end;
end;

{ Opening at sign-in under an old name ('beta', or the test build's 'Beta Monitor'): carried over to 'bediz' with
  Task Manager's on/off state for it, then the old entries go. }
procedure MoveSignInEntry(const OldName: String);
var
  Command: String;
  State: AnsiString;
begin
  if RegQueryStringValue(HKCU, RunKey, OldName, Command) then
  begin
    if not RegValueExists(HKCU, RunKey, 'bediz') then
      RegWriteStringValue(HKCU, RunKey, 'bediz', '"' + ExpandConstant('{app}') + '\bediz.exe" --background');
    if RegQueryBinaryValue(HKCU, StartupApprovedKey, OldName, State) and not RegValueExists(HKCU, StartupApprovedKey, 'bediz') then
      RegWriteBinaryValue(HKCU, StartupApprovedKey, 'bediz', State);
    RegDeleteValue(HKCU, RunKey, OldName);
    Log('Moved the sign-in entry ' + OldName + ' to bediz');
  end;
  RegDeleteValue(HKCU, StartupApprovedKey, OldName);
end;

{ A key under HKCU\Software\Classes whose open command runs one of beta's exes: ours to remove. }
procedure RemoveLegacyClass(const Name: String);
var
  Command: String;
begin
  if RegQueryStringValue(HKCU, 'Software\Classes\' + Name + '\shell\open\command', '', Command) and
     ((Pos('\beta.exe', Lowercase(Command)) > 0) or (Pos('\betamonitor.exe', Lowercase(Command)) > 0)) then
  begin
    RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\' + Name);
    Log('Removed Software\Classes\' + Name);
  end;
end;

{ An App Paths entry for one of beta's exes that points into its old folder. }
procedure RemoveLegacyAppPath(const Exe: String);
var
  Path: String;
begin
  if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\App Paths\' + Exe, '', Path) and
     (OldAppDir <> '') and (Pos(Lowercase(AddBackslash(OldAppDir)), Lowercase(Path)) > 0) then
    RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Microsoft\Windows\CurrentVersion\App Paths\' + Exe);
end;

{ beta's install folder, after bediz is in its own: removed only when it isn't this one and still has beta's exe.
  Named BetaMonitor (the only folder beta's installer used): all of it. Anywhere else (a /DIR= install): only the
  files beta's installer put there. }
procedure RemoveOldInstall;
var
  Folder: String;
begin
  if (OldAppDir = '') or SameFolder(OldAppDir, ExpandConstant('{app}')) or not DirExists(OldAppDir) then Exit;
  Folder := AddBackslash(OldAppDir);
  if not (FileExists(Folder + 'beta.exe') or FileExists(Folder + 'BetaMonitor.exe')) then
  begin
    Log('Previous folder has no beta.exe, left alone: ' + OldAppDir);
    Exit;
  end;
  RemoveRmskinAssociation(OldAppDir);
  if CompareText(ExtractFileName(RemoveBackslashUnlessRoot(OldAppDir)), 'BetaMonitor') = 0 then
  begin
    if DelTree(OldAppDir, True, True, True) then Log('Removed the previous folder ' + OldAppDir)
    else Log('Could not remove all of the previous folder ' + OldAppDir);
  end
  else
  begin
    DeleteFile(Folder + 'beta.exe');
    DeleteFile(Folder + 'BetaMonitor.exe');
    DeleteFile(Folder + 'unins000.exe');
    DeleteFile(Folder + 'unins000.dat');
    DelTree(Folder + 'Assets', True, True, True);
    DelTree(Folder + 'ffmpeg', True, True, True);
    DelTree(Folder + 'Rainmeter', True, True, True);
    DelTree(Folder + 'Skins', True, True, True);
    Log('Removed beta''s own files from ' + OldAppDir);
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    MoveSignInEntry('beta');
    MoveSignInEntry('Beta Monitor');
    RemoveLegacyClass('{#LegacyScheme}');
    RemoveLegacyClass('Applications\beta.exe');
    RemoveLegacyClass('Applications\BetaMonitor.exe');
    RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\AppUserModelId\{#LegacyAppUserModelId}');
    RemoveLegacyAppPath('beta.exe');
    RemoveLegacyAppPath('BetaMonitor.exe');
    RemoveOldInstall;
  end;
end;

{ The app's own updater quits before the installer gets this far and passes /RELAUNCH=1 so it comes back. }
function RelaunchAfterSilentInstall: Boolean;
begin
  Result := WizardSilent and (WasRunning or (ExpandConstant('{param:RELAUNCH|0}') = '1'));
end;

function RelaunchParameters(Param: String): String;
begin
  if WasInTray then Result := '--background' else Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Ignored, Purge: Boolean;
begin
  if CurUninstallStep = usUninstall then
  begin
    StopProcessesIn(ExpandConstant('{app}'), Ignored);
    Sleep(500);
    { Opening at sign-in (Platform\Registration.cs) and Task Manager's on/off state for it, and beta's if left. }
    RegDeleteValue(HKCU, RunKey, 'bediz');
    RegDeleteValue(HKCU, StartupApprovedKey, 'bediz');
    RegDeleteValue(HKCU, RunKey, 'beta');
    RegDeleteValue(HKCU, StartupApprovedKey, 'beta');
    RemoveRmskinAssociation(ExpandConstant('{app}'));
  end;
  if CurUninstallStep = usPostUninstall then
  begin
    if UninstallSilent then
      Purge := ExpandConstant('{param:PURGE|0}') = '1'
    else
      Purge := MsgBox(CustomMessage('RemoveUserData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES;
    if Purge then
    begin
      DelTree(ExpandConstant('{userappdata}\bediz'), True, True, True);
      DelTree(ExpandConstant('{localappdata}\bediz'), True, True, True);
      { beta's, if the app never ran after the update to move them. }
      DelTree(ExpandConstant('{userappdata}\BetaMonitor'), True, True, True);
      DelTree(ExpandConstant('{localappdata}\BetaMonitor'), True, True, True);
    end;
  end;
end;

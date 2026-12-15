; FoveaHUB installer (Inno Setup 6).
; Build: run build.ps1 in the repository root (publishes, then compiles this script).

#define AppName "FoveaHUB"
#define LegacyName "GameOverlay"
#ifndef AppVersion
  #define AppVersion "2.1.0"
#endif
#define PublishDir "..\publish"

[Setup]
; Same AppId as GameOverlay 1.x: installing FoveaHUB replaces the old entry instead of adding a second one.
AppId={{7C1E0B7A-4E52-4C0B-9A39-2F1B5C6D8E41}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=psz
DefaultDirName={autopf}\{#AppName}
UsePreviousAppDir=no
DefaultGroupName={#AppName}
UsePreviousGroup=no
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19045
OutputDir=Output
OutputBaseFilename=FoveaHUB-Setup-{#AppVersion}
SetupIconFile=..\src\FoveaHUB\Assets\app.ico
UninstallDisplayIcon={app}\FoveaHUB.exe
UninstallDisplayName={#AppName}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
ShowLanguageDialog=no
LanguageDetectionMethod=uilanguage

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "hu"; MessagesFile: "compiler:Languages\Hungarian.isl"

[CustomMessages]
en.TaskStatus=Creating the startup task...
hu.TaskStatus=Indítási feladat létrehozása...
en.LaunchNow=Start FoveaHUB now
hu.LaunchNow=A FoveaHUB indítása most
en.UninstallLink=Uninstall FoveaHUB
hu.UninstallLink=A FoveaHUB eltávolítása
en.PawnIOAsk=CPU temperature and power need the PawnIO driver (signed, open source, used by LibreHardwareMonitor).%n%nInstall it now with winget? Without it the CPU °C and W fields show "--", everything else works.
hu.PawnIOAsk=A CPU hőfok és fogyasztás méréséhez a PawnIO driver kell (aláírt, nyílt forrású, a LibreHardwareMonitor ezt használja).%n%nTelepítsem most winget-tel? Nélküle a CPU °C és W mező "--" lesz, minden más működik.
en.PawnIOFailed=Installing PawnIO failed (%1). Later, by hand: winget install namazso.PawnIO
hu.PawnIOFailed=A PawnIO telepítése nem sikerült (%1). Később kézzel: winget install namazso.PawnIO
en.DeleteData=Delete the settings and the recorded sessions too?
hu.DeleteData=Törlöd a beállításokat és a rögzített munkameneteket is?

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\THIRD_PARTY_NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\FoveaHUB.exe"
Name: "{group}\{cm:UninstallLink}"; Filename: "{uninstallexe}"

[Run]
; Scheduled task: start at logon with highest privileges (no UAC prompt).
Filename: "{app}\FoveaHUB.exe"; Parameters: "--install-task"; Flags: runhidden waituntilterminated; StatusMsg: "{cm:TaskStatus}"
; Start it as the signed-in user; the app hands over to the elevated task by itself.
Filename: "{app}\FoveaHUB.exe"; Description: "{cm:LaunchNow}"; Flags: postinstall nowait skipifsilent runasoriginaluser

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM FoveaHUB.exe /T"; Flags: runhidden waituntilterminated; RunOnceId: "KillApp"
Filename: "{app}\FoveaHUB.exe"; Parameters: "--remove-task"; Flags: runhidden waituntilterminated; RunOnceId: "RemoveTask"

[Code]
function PawnIOInstalled: Boolean;
var
  Code: Integer;
begin
  Result := Exec(ExpandConstant('{sys}\sc.exe'), 'query PawnIO', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  { A running copy (elevated, from the task) would lock its files: stop the new and the old name. }
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM FoveaHUB.exe /T', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#LegacyName}.exe /T', '', SW_HIDE, ewWaitUntilTerminated, Code);
  { GameOverlay 1.x: its logon task would start the old exe again. }
  Exec(ExpandConstant('{sys}\schtasks.exe'), '/delete /tn {#LegacyName} /f', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Result := '';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
begin
  if CurStep = ssPostInstall then
  begin
    { The old program folder. Settings in %APPDATA% are copied over by the app at its first start. }
    if DirExists(ExpandConstant('{autopf}\{#LegacyName}')) then
      DelTree(ExpandConstant('{autopf}\{#LegacyName}'), True, True, True);
    if DirExists(ExpandConstant('{commonprograms}\{#LegacyName}')) then
      DelTree(ExpandConstant('{commonprograms}\{#LegacyName}'), True, True, True);

    if not PawnIOInstalled then
      if SuppressibleMsgBox(CustomMessage('PawnIOAsk'), mbConfirmation, MB_YESNO, IDNO) = IDYES then
        if not Exec('winget.exe', 'install --id namazso.PawnIO -e --silent --accept-source-agreements --accept-package-agreements',
                    '', SW_SHOW, ewWaitUntilTerminated, Code) or (Code <> 0) then
          SuppressibleMsgBox(FmtMessage(CustomMessage('PawnIOFailed'), [IntToStr(Code)]), mbError, MB_OK, IDOK);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Dir, Legacy: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    Dir := ExpandConstant('{userappdata}\{#AppName}');
    Legacy := ExpandConstant('{userappdata}\{#LegacyName}');
    if DirExists(Dir) or DirExists(Legacy) then
      if SuppressibleMsgBox(CustomMessage('DeleteData') + #13#10 + Dir, mbConfirmation, MB_YESNO, IDNO) = IDYES then
      begin
        DelTree(Dir, True, True, True);
        DelTree(Legacy, True, True, True);
      end;
  end;
end;

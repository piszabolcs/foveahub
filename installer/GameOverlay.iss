; GameOverlay installer (Inno Setup 6).
; Build: run build.ps1 in the repository root (publishes, then compiles this script).

#define AppName "GameOverlay"
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#define PublishDir "..\publish"

[Setup]
AppId={{7C1E0B7A-4E52-4C0B-9A39-2F1B5C6D8E41}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=psz
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19045
OutputDir=Output
OutputBaseFilename=GameOverlay-Setup-{#AppVersion}
SetupIconFile=..\src\GameOverlay\Assets\app.ico
UninstallDisplayIcon={app}\GameOverlay.exe
UninstallDisplayName={#AppName}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
LicenseFile=
ShowLanguageDialog=no

[Languages]
Name: "hu"; MessagesFile: "compiler:Languages\Hungarian.isl"

[Tasks]
Name: "desktopicon"; Description: "Parancsikon az asztalon"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\THIRD_PARTY_NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\GameOverlay.exe"
Name: "{group}\{#AppName} eltávolítása"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\GameOverlay.exe"; Tasks: desktopicon

[Run]
; Scheduled task: start at logon with highest privileges (no UAC prompt).
Filename: "{app}\GameOverlay.exe"; Parameters: "--install-task"; Flags: runhidden waituntilterminated; StatusMsg: "Indítási feladat létrehozása..."
; Start it as the signed-in user; the app hands over to the elevated task by itself.
Filename: "{app}\GameOverlay.exe"; Description: "GameOverlay indítása most"; Flags: postinstall nowait skipifsilent runasoriginaluser

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM GameOverlay.exe /T"; Flags: runhidden waituntilterminated; RunOnceId: "KillApp"
Filename: "{app}\GameOverlay.exe"; Parameters: "--remove-task"; Flags: runhidden waituntilterminated; RunOnceId: "RemoveTask"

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
  { An older version may be running (elevated, from the task): stop it so files can be replaced. }
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM GameOverlay.exe /T', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Result := '';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
begin
  if (CurStep = ssPostInstall) and not PawnIOInstalled then
  begin
    if SuppressibleMsgBox('A CPU hőfok és fogyasztás méréséhez a PawnIO driver kell (aláírt, nyílt forrású, a LibreHardwareMonitor ezt használja).' + #13#10#13#10 +
        'Telepítsem most winget-tel? Nélküle a CPU °C és W mező "--" lesz, minden más működik.',
        mbConfirmation, MB_YESNO, IDNO) = IDYES then
    begin
      if not Exec('winget.exe', 'install --id namazso.PawnIO -e --silent --accept-source-agreements --accept-package-agreements',
                  '', SW_SHOW, ewWaitUntilTerminated, Code) or (Code <> 0) then
        SuppressibleMsgBox('A PawnIO telepítése nem sikerült (' + IntToStr(Code) + '). Később kézzel: winget install namazso.PawnIO',
          mbError, MB_OK, IDOK);
    end;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
    if DirExists(ExpandConstant('{userappdata}\GameOverlay')) then
      if SuppressibleMsgBox('Törlöd a beállításokat és a rögzített munkameneteket is?' + #13#10 + ExpandConstant('{userappdata}\GameOverlay'),
          mbConfirmation, MB_YESNO, IDNO) = IDYES then
        DelTree(ExpandConstant('{userappdata}\GameOverlay'), True, True, True);
end;

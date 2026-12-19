; MaxaRemote installer (Inno Setup 6 or 7). Built by build.ps1:
;   ISCC.exe /DAppVersion=0.1.0 /DDistDir=..\dist\MaxaRemote /O..\dist installer\MaxaRemote.iss
; Installs the window, the service and the screen helper into Program Files, registers the Windows service
; "MaxaRemote" (automatic start, restart after a crash) and makes shortcuts. An upgrade keeps the paired computers.
; Quiet update (from the service): MaxaRemote-Setup.exe /VERYSILENT /SUPPRESSMSGBOXES /UPDATE=1 – keeps all settings.
; Access from other computers stays OFF until it is switched on in the program on this computer.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef DistDir
  #define DistDir "..\dist\MaxaRemote"
#endif

[Setup]
AppId={{78925882-4DF8-45C7-85D0-5364617A867E}
AppName=MaxaRemote
AppVersion={#AppVersion}
AppVerName=MaxaRemote {#AppVersion}
AppPublisher=MaxaSoft
AppPublisherURL=https://maxasoft.app/windows/maxaremote/
AppSupportURL=https://maxasoft.app/windows/maxaremote/
AppCopyright=© 2026 MaxaSoft
VersionInfoVersion={#AppVersion}
VersionInfoCompany=MaxaSoft
#ifdef Sign
; build.ps1 -Sign: the installer and the uninstaller are signed with Certum Open Source (tools\sign.ps1).
SignTool=mrsign
SignedUninstaller=yes
#endif
DefaultDirName={autopf}\MaxaRemote
DefaultGroupName=MaxaRemote
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputBaseFilename=MaxaRemote-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ShowLanguageDialog=yes
CloseApplications=yes
SetupIconFile=maxaremote.ico
UninstallDisplayIcon={app}\MaxaRemote.exe
UninstallDisplayName=MaxaRemote

[Languages]
; English first (default), Bulgarian as a choice. The language chosen here becomes the program's language.
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "bg"; MessagesFile: "compiler:Languages\Bulgarian.isl"

[CustomMessages]
en.NeedDotNet=MaxaRemote needs the Microsoft .NET 10 Desktop Runtime (x64), which is not installed on this computer.%n%nOpen the Microsoft download page now? Install „.NET Desktop Runtime 10“ (x64) and then run this setup again.
bg.NeedDotNet=MaxaRemote има нужда от Microsoft .NET 10 Desktop Runtime (x64), който не е инсталиран на този компютър.%n%nДа отворя ли страницата на Microsoft за изтегляне? Инсталирайте „.NET Desktop Runtime 10“ (x64) и пуснете тази инсталация отново.
en.ServiceFailed=The MaxaRemote service could not be registered or started (code %1). Other computers cannot connect to this one until it does (connecting from here to others still works).
bg.ServiceFailed=Услугата MaxaRemote не можа да се регистрира или пусне (код %1). Други компютри няма да могат да се свързват с този, докато това не се оправи (връзките оттук към другите работят).
en.StartApp=Open MaxaRemote
bg.StartApp=Отвори MaxaRemote
en.RemoveData=Remove the settings of MaxaRemote as well?%n%nThis deletes the certificate of this computer, the paired computers, the access setting and your list of computers. Choose „No“ to keep them for a later reinstall (then nothing has to be paired again).
bg.RemoveData=Да махна ли и настройките на MaxaRemote?%n%nТова изтрива сертификата на този компютър, сдвоените компютри, настройката за достъп и вашия списък с компютри. Изберете „Не“, за да ги запазите за следващо инсталиране (тогава нищо не трябва да се сдвоява отново).

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[InstallDelete]
; Only the copy of the setup of this version stays (the way back of the next update).
Type: files; Name: "{commonappdata}\MaxaRemote\update\installed\MaxaRemote-Setup-*"

[Files]
Source: "{#DistDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs
; A copy of this setup: the way back if a later update does not start (automatic rollback).
Source: "{srcexe}"; DestDir: "{commonappdata}\MaxaRemote\update\installed"; DestName: "MaxaRemote-Setup-{#AppVersion}.exe"; Flags: external ignoreversion

[Icons]
Name: "{autoprograms}\MaxaRemote"; Filename: "{app}\MaxaRemote.exe"
Name: "{autodesktop}\MaxaRemote"; Filename: "{app}\MaxaRemote.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\MaxaRemote.exe"; Description: "{cm:StartApp}"; Flags: postinstall nowait skipifsilent shellexec

[UninstallRun]
Filename: "{sys}\sc.exe"; Parameters: "stop MaxaRemote"; Flags: runhidden waituntilterminated; RunOnceId: "StopService"
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM MaxaRemote.Screen.exe"; Flags: runhidden waituntilterminated; RunOnceId: "StopScreenHelper"
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM MaxaRemote.exe"; Flags: runhidden waituntilterminated; RunOnceId: "StopWindow"
Filename: "{sys}\timeout.exe"; Parameters: "/t 3 /nobreak"; Flags: runhidden waituntilterminated; RunOnceId: "WaitService"
Filename: "{sys}\sc.exe"; Parameters: "delete MaxaRemote"; Flags: runhidden waituntilterminated; RunOnceId: "DeleteService"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""MaxaRemote"""; Flags: runhidden waituntilterminated; RunOnceId: "DeleteFirewallRule"

[Code]
const
  ServiceName = 'MaxaRemote';

function HasDesktopRuntime10: Boolean;
var
  FindRec: TFindRec;
begin
  Result := False;
  if FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\10.*'), FindRec) then
  try
    repeat
      if FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY <> 0 then Result := True;
    until Result or not FindNext(FindRec);
  finally
    FindClose(FindRec);
  end;
end;

function InitializeSetup: Boolean;
var
  Code: Integer;
begin
  Result := HasDesktopRuntime10;
  if not Result then
    if SuppressibleMsgBox(CustomMessage('NeedDotNet'), mbConfirmation, MB_YESNO, IDNO) = IDYES then
      ShellExec('open', 'https://dotnet.microsoft.com/download/dotnet/10.0', '', '', SW_SHOWNORMAL, ewNoWait, Code);
end;

function Sc(const Params: String): Integer;
begin
  if not Exec(ExpandConstant('{sys}\sc.exe'), Params, '', SW_HIDE, ewWaitUntilTerminated, Result) then
    Result := -1;
end;

var
  ServiceStoppedBySetup: Boolean;

// Before files are copied: stop the service (an upgrade must replace its files)
// and a screen helper of a session that is still open (it would keep its file locked).
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Result := '';
  if Sc('stop ' + ServiceName) = 0 then
  begin
    ServiceStoppedBySetup := True;
    Sleep(3000);
  end;
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM MaxaRemote.Screen.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  // A MaxaRemote window open in another session (e.g. on the screen while setup runs over SSH or from
  // another user) keeps MaxaRemote.Core.dll locked, and Restart Manager cannot close it across sessions:
  // the upgrade would roll back. The window keeps nothing unsaved, so it is closed here.
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM MaxaRemote.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(500);
end;

// Whatever happened (failure, rollback, cancel): a service this setup stopped is started again.
procedure DeinitializeSetup;
var
  Code: Integer;
begin
  if ServiceStoppedBySetup then
  begin
    Code := Sc('start ' + ServiceName);
    Log('Service start after setup: ' + IntToStr(Code));
  end;
end;

// The program starts in the language chosen in the setup. Only on a first install:
// an existing settings.json (an upgrade) is never touched.
procedure WriteFirstSettings;
var
  Dir, FileName: String;
begin
  Dir := ExpandConstant('{commonappdata}\MaxaRemote');
  FileName := Dir + '\settings.json';
  if FileExists(FileName) then Exit;
  ForceDirectories(Dir);
  SaveStringToFile(FileName, '{ "Language": "' + ActiveLanguage + '" }', False);
end;

procedure RegisterService;
var
  BinPath: String;
  Code: Integer;
begin
  // The path is quoted inside the value, so a path with spaces cannot be misread.
  BinPath := 'binPath= "\"' + ExpandConstant('{app}') + '\MaxaRemote.Service.exe\""';
  Code := Sc('create ' + ServiceName + ' ' + BinPath + ' start= auto DisplayName= "MaxaRemote"');
  if Code = 1073 then // already exists (upgrade or test install): point it here
    Code := Sc('config ' + ServiceName + ' ' + BinPath + ' start= auto DisplayName= "MaxaRemote"');
  Sc('description ' + ServiceName + ' "MaxaSoft remote desktop: lets paired computers see and use this screen (off until switched on)."');
  Sc('failure ' + ServiceName + ' reset= 86400 actions= restart/60000/restart/60000/restart/300000');
  if Code = 0 then Code := Sc('start ' + ServiceName);
  if (Code <> 0) and (Code <> 1056) then // 1056 = already running
    SuppressibleMsgBox(FmtMessage(CustomMessage('ServiceFailed'), [IntToStr(Code)]), mbError, MB_OK, IDOK);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    WriteFirstSettings;
    RegisterService;
  end;
end;

// After the program is removed: ask whether its settings go too (decision of 12.12.2026).
// "No" is the default, and a silent uninstall (/SILENT, /VERYSILENT) always keeps them.
// {localappdata} is the user who runs the uninstaller (the window's certificate and list).
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usPostUninstall) and not UninstallSilent then
    if MsgBox(CustomMessage('RemoveData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
    begin
      DelTree(ExpandConstant('{commonappdata}\MaxaRemote'), True, True, True);
      DelTree(ExpandConstant('{localappdata}\MaxaRemote'), True, True, True);
      Log('Settings removed at the user''s request');
    end;
end;

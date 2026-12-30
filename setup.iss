[Setup]
AppId=WorkBuddyCompactCounter.Native
AppName=WorkBuddy Compact Counter
AppVersion=1.0.0
AppPublisher=WorkBuddy Compact Counter contributors
AppPublisherURL=https://github.com/loveqiqi98-source/workbuddy-compact-counter
AppSupportURL=https://github.com/loveqiqi98-source/workbuddy-compact-counter/issues
DefaultDirName={localappdata}\Programs\WorkBuddyCompactCounter
PrivilegesRequired=lowest
MinVersion=10.0.17763
ArchitecturesAllowed=x64compatible
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
DisableWelcomePage=yes
DisableFinishedPage=yes
UsePreviousAppDir=no
UsePreviousTasks=no
OutputDir=dist
OutputBaseFilename=WorkBuddyCompactCounter-Setup
UninstallDisplayIcon={app}\WorkBuddyCompactCounter.exe
CreateUninstallRegKey=not IsTest
CloseApplications=no
RestartApplications=no
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
SetupMutex=Local\WorkBuddyCompactCounter.Setup
SetupIconFile=dist\counter.ico

[Files]
Source: "dist\WorkBuddyCompactCounter.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "config.json"; DestDir: "{app}"; Flags: onlyifdoesntexist uninsneveruninstall
Source: "README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "LICENSE-Codex-Counter.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\WorkBuddy 压缩计数器"; Filename: "{app}\WorkBuddyCompactCounter.exe"; WorkingDir: "{app}"; Check: not IsTest
Name: "{userstartup}\WorkBuddy Compact Counter"; Filename: "{app}\WorkBuddyCompactCounter.exe"; Parameters: "--startup"; WorkingDir: "{app}"; Check: not IsTest

[InstallDelete]
Type: files; Name: "{userstartup}\WorkBuddy Compact Counter.cmd"; Check: IsLegacyShortcut

[Run]
Filename: "{app}\WorkBuddyCompactCounter.exe"; WorkingDir: "{app}"; Flags: nowait skipifsilent; Check: not IsTest

[Code]
function IsTest: Boolean;
begin
  Result := ExpandConstant('{param:ISOLATED|0}') = '1';
end;

function IsLegacyShortcut: Boolean;
var
  S: AnsiString;
begin
  Result := False;
  if IsTest then exit;
  if LoadStringFromFile(ExpandConstant('{userstartup}\WorkBuddy Compact Counter.cmd'), S) then
    Result := Pos('workbuddycompactcounter.py',Lowercase(String(S))) > 0;
end;

function OpenEvent(Access: Cardinal; Inherit: Boolean; Name: string): THandle;
  external 'OpenEventW@kernel32.dll stdcall';
function SetEventSignal(Event: THandle): Boolean;
  external 'SetEvent@kernel32.dll stdcall';
function CloseEventHandle(Event: THandle): Boolean;
  external 'CloseHandle@kernel32.dll stdcall';

procedure StopNative;
var
  H: THandle;
  I: Integer;
begin
  if IsTest then exit;
  H := OpenEvent(2, False, 'Local\WorkBuddyCompactCounter.Native.Quit');
  if H <> 0 then begin
    SetEventSignal(H);
    CloseEventHandle(H);
    for I := 1 to 50 do begin
      if not CheckForMutexes('Local\WorkBuddyCompactCounter.Native') then break;
      Sleep(100);
    end;
  end;
end;

procedure StopLegacy;
var
  PID: Integer;
  Data: AnsiString;
  Locator, Service, Proc: Variant;
  Script, CmdLine, ProcName: string;
begin
  if IsTest then exit;
  Script := ExpandConstant('{app}\WorkBuddyCompactCounter.py');
  if not FileExists(Script) then exit;
  if not LoadStringFromFile(ExpandConstant('{localappdata}\WorkBuddyCompactCounter\counter.pid'),Data) then exit;
  PID := StrToIntDef(Trim(String(Data)),0);
  if PID <= 0 then exit;
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Service := Locator.ConnectServer('.', 'root\CIMV2');
    Proc := Service.Get('Win32_Process.Handle="'+IntToStr(PID)+'"');
    CmdLine := Proc.CommandLine;
    ProcName := Proc.Name;
    if (Lowercase(ProcName)='pythonw.exe') and
       (Pos('"'+Lowercase(Script)+'"',Lowercase(CmdLine))>0) then
      Proc.Terminate(0);
  except
    Log('Legacy counter absent or unavailable.');
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): string;
begin
  Result := '';
  StopNative;
  StopLegacy;
end;

function InitializeUninstall: Boolean;
begin
  StopNative;
  Result := True;
end;

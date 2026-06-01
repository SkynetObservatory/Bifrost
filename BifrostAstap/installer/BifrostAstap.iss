; BifrostAstap installer
;
; Build with Inno Setup 6 (compile this script via ISCC.exe or the
; Inno Setup IDE). The output installer is written to .\Output\.
;
; Refresh both publish folders before compiling — from the repo root:
;   dotnet publish BifrostAstap\BifrostAstap.csproj -c Release -r win-x64 --self-contained false -o BifrostAstap\publish
;   dotnet publish BifrostDemo\BifrostDemo.csproj   -c Release -r win-x64 --self-contained false -o BifrostDemo\publish

#define MyAppName        "BifrostAstap"
#define MyAppVersion     "1.0.3"
#define MyAppPublisher   "Bifrost"
#define MyAppUrl         "https://skynetobservatory.space/Bifrost/"
#define MyAppExeName     "BifrostAstap.exe"
#define MyDemoExeName    "BifrostDemo.exe"
#define MyPublishDir     "..\publish"
#define MyDemoPublishDir "..\..\BifrostDemo\publish"
#define MyIconFile       "..\..\installer\bifrost.ico"

[Setup]
AppId={{6F4F6E2C-7F8D-4A1F-8F73-2D4A6B1B7F01}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppUrl}
AppSupportURL={#MyAppUrl}
AppUpdatesURL={#MyAppUrl}
AppContact={#MyAppUrl}
AppCopyright=Copyright (C) 2026 {#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir=Output
OutputBaseFilename=BifrostAstap-Setup-{#MyAppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog
SetupIconFile={#MyIconFile}
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName} {#MyAppVersion}

; --- Version-info resource block stamped onto Setup.exe. Defender's
;     ML classifiers downweight binaries whose VS_VERSION_INFO fields
;     are filled in, so leave none blank. ---
VersionInfoVersion={#MyAppVersion}.0
VersionInfoProductVersion={#MyAppVersion}.0
VersionInfoCompany={#MyAppPublisher}
VersionInfoProductName={#MyAppName}
VersionInfoDescription={#MyAppName} Setup
VersionInfoCopyright=Copyright (C) 2026 {#MyAppPublisher}
VersionInfoOriginalFileName=BifrostAstap-Setup-{#MyAppVersion}.exe

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "addtopath";   Description: "Add BifrostAstap to the system PATH"; GroupDescription: "Optional:"; Flags: unchecked
Name: "desktopicon"; Description: "Create a Desktop shortcut for BifrostDemo"; GroupDescription: "Optional:"; Flags: unchecked

[Files]
Source: "{#MyPublishDir}\BifrostAstap.exe";              DestDir: "{app}"; Flags: ignoreversion
Source: "{#MyPublishDir}\BifrostAstap.dll";              DestDir: "{app}"; Flags: ignoreversion
Source: "{#MyPublishDir}\Bifrost.dll";                   DestDir: "{app}"; Flags: ignoreversion
Source: "{#MyPublishDir}\BifrostAstap.deps.json";        DestDir: "{app}"; Flags: ignoreversion
Source: "{#MyPublishDir}\BifrostAstap.runtimeconfig.json"; DestDir: "{app}"; Flags: ignoreversion
Source: "BifrostAstap.config.json";                       DestDir: "{app}"; Flags: onlyifdoesntexist uninsneveruninstall

; BifrostDemo (WinForms harness). Bifrost.dll already installed above —
; skip the copy bundled in the demo publish.
Source: "{#MyDemoPublishDir}\BifrostDemo.exe";               DestDir: "{app}"; Flags: ignoreversion
Source: "{#MyDemoPublishDir}\BifrostDemo.dll";               DestDir: "{app}"; Flags: ignoreversion
Source: "{#MyDemoPublishDir}\BifrostDemo.deps.json";         DestDir: "{app}"; Flags: ignoreversion
Source: "{#MyDemoPublishDir}\BifrostDemo.runtimeconfig.json"; DestDir: "{app}"; Flags: ignoreversion

Source: "AppReadme.txt";                                 DestDir: "{app}"; DestName: "readme.txt"; Flags: ignoreversion isreadme

[Icons]
Name: "{group}\BifrostDemo";            Filename: "{app}\{#MyDemoExeName}"
Name: "{group}\Bifrost readme";         Filename: "{app}\readme.txt"
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\BifrostDemo";      Filename: "{app}\{#MyDemoExeName}"; Tasks: desktopicon

[Dirs]
; Empty Gaia cache folder. The .bif catalog files ship separately —
; the user drops them in here after installing.
Name: "{app}\_gaiaCache"; Permissions: users-modify

[Registry]
Root: HKLM; Subkey: "SYSTEM\CurrentControlSet\Control\Session Manager\Environment"; \
    ValueType: expandsz; ValueName: "Path"; ValueData: "{olddata};{app}"; \
    Check: NeedsAddPath(ExpandConstant('{app}')); \
    Tasks: addtopath

[Code]
const
  DotNetMinMajor      = 8;
  DotNetDownloadPage  = 'https://dotnet.microsoft.com/en-us/download/dotnet/8.0/runtime';

function NeedsAddPath(Param: string): boolean;
var
  OrigPath: string;
begin
  if not RegQueryStringValue(HKEY_LOCAL_MACHINE,
       'SYSTEM\CurrentControlSet\Control\Session Manager\Environment',
       'Path', OrigPath)
  then
  begin
    Result := True;
    exit;
  end;
  Result := Pos(';' + Param + ';', ';' + OrigPath + ';') = 0;
end;

{ Check whether any installed .NET Desktop Runtime is version
  DotNetMinMajor or higher. BifrostDemo is a WinForms app, so we
  require the Windows Desktop variant — that runtime is a superset of
  the base .NET runtime BifrostAstap.exe needs. We scan
    C:\Program Files\dotnet\shared\Microsoft.WindowsDesktop.App
  for sub-folder names like "8.0.10", "9.0.2", etc. }
function IsDotNetInstalled(): Boolean;
var
  Rec: TFindRec;
  BaseDir, Name: string;
  DotPos, Major: Integer;
begin
  Result := False;
  BaseDir := ExpandConstant('{commonpf}\dotnet\shared\Microsoft.WindowsDesktop.App');
  if not DirExists(BaseDir) then Exit;

  if FindFirst(BaseDir + '\*', Rec) then
  try
    repeat
      if (Rec.Attributes and $00000010) <> 0 then  { FILE_ATTRIBUTE_DIRECTORY }
      begin
        Name := Rec.Name;
        if (Name <> '.') and (Name <> '..') then
        begin
          DotPos := Pos('.', Name);
          if DotPos > 0 then
          begin
            Major := StrToIntDef(Copy(Name, 1, DotPos - 1), 0);
            if Major >= DotNetMinMajor then
            begin
              Result := True;
              Exit;
            end;
          end;
        end;
      end;
    until not FindNext(Rec);
  finally
    FindClose(Rec);
  end;
end;

{ If .NET 8+ Desktop Runtime is not present, point the user at the
  Microsoft download page and abort. We intentionally do *not* download
  or run any executable from inside Setup — Defender's ML classifier
  weights "Setup downloads-and-execs an EXE from the internet" very
  heavily as a Wacatac-family signal, so this is the cleanest way to
  keep the installer below the false-positive threshold. }
function InitializeSetup(): Boolean;
var
  Msg: string;
  ErrorCode: Integer;
begin
  if IsDotNetInstalled() then
  begin
    Result := True;
    Exit;
  end;

  Msg :=
    'BifrostAstap requires Microsoft .NET 8 Desktop Runtime (or any later major version, e.g. 9, 10).' + #13#10 +
    'It does not appear to be installed on this computer.' + #13#10 + #13#10 +
    'Click YES to open the official Microsoft download page in your browser.' + #13#10 +
    'After installing the runtime, re-run this Setup.' + #13#10 + #13#10 +
    'Click NO to cancel without opening the browser.';

  if MsgBox(Msg, mbConfirmation, MB_YESNO) = IDYES then
    ShellExec('open', DotNetDownloadPage, '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode);

  Result := False;
end;

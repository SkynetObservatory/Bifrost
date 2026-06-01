; Bifrost bundle installer
;
; Installs:
;   - Bifrost.dll          (the plate-solving library)
;   - BifrostCli.exe       (terminal CLI wrapper, JSON output)
;   - BifrostDemo.exe      (WinForms test/demo UI)
;   - An empty _gaiaCache  folder for the user's Gaia catalog files
;
; The ASTAP-compatible wrapper (BifrostAstap) ships in its own
; installer.
;
; Build prerequisites — run from the repo root before compiling:
;   dotnet publish Bifrost\Cli\BifrostCli.csproj   -c Release -r win-x64 --self-contained false -o Bifrost\Cli\publish
;   dotnet publish BifrostDemo\BifrostDemo.csproj  -c Release -r win-x64 --self-contained false -o BifrostDemo\publish
;
; Then compile with:
;   "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" installer\Bifrost.iss
; Output lands in .\Output\Bifrost_v<version>.exe

#define MyAppName        "Bifrost"
#define MyAppVersion     "1.0.1"
#define MyAppPublisher   "Bifrost"
#define MyAppUrl         "https://skynetobservatory.space/Bifrost/"
#define MyDemoExeName    "BifrostDemo.exe"
#define MyCliExeName     "BifrostCli.exe"
#define MyCliPublishDir  "..\Bifrost\Cli\publish"
#define MyDemoPublishDir "..\BifrostDemo\publish"
#define MyIconFile       "bifrost.ico"

[Setup]
AppId={{B1F2057A-9C3A-4F8E-9B6E-3D4A6B1B7F02}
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
OutputBaseFilename=Bifrost_v{#MyAppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog
SetupIconFile={#MyIconFile}
UninstallDisplayIcon={app}\{#MyDemoExeName}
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
VersionInfoOriginalFileName=Bifrost_v{#MyAppVersion}.exe

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "addclitopath"; Description: "Add BifrostCli to the system PATH"; GroupDescription: "Optional:"; Flags: unchecked
Name: "desktopicon";  Description: "Create a Desktop shortcut for BifrostDemo"; GroupDescription: "Optional:"; Flags: unchecked

[Files]
; Library + CLI (CLI publish carries its own copy of Bifrost.dll which is the
; single authoritative copy for {app}).
Source: "{#MyCliPublishDir}\Bifrost.dll";                  DestDir: "{app}"; Flags: ignoreversion
Source: "{#MyCliPublishDir}\BifrostCli.exe";               DestDir: "{app}"; Flags: ignoreversion
Source: "{#MyCliPublishDir}\BifrostCli.dll";               DestDir: "{app}"; Flags: ignoreversion
Source: "{#MyCliPublishDir}\BifrostCli.deps.json";         DestDir: "{app}"; Flags: ignoreversion
Source: "{#MyCliPublishDir}\BifrostCli.runtimeconfig.json"; DestDir: "{app}"; Flags: ignoreversion

; Demo (skip its bundled Bifrost.dll — same build as the CLI's, already installed).
Source: "{#MyDemoPublishDir}\BifrostDemo.exe";               DestDir: "{app}"; Flags: ignoreversion
Source: "{#MyDemoPublishDir}\BifrostDemo.dll";               DestDir: "{app}"; Flags: ignoreversion
Source: "{#MyDemoPublishDir}\BifrostDemo.deps.json";         DestDir: "{app}"; Flags: ignoreversion
Source: "{#MyDemoPublishDir}\BifrostDemo.runtimeconfig.json"; DestDir: "{app}"; Flags: ignoreversion

; Install-folder readme.
Source: "AppReadme.txt"; DestDir: "{app}"; DestName: "readme.txt"; Flags: ignoreversion isreadme

[Dirs]
; Empty Gaia cache folder. The .bif catalog files ship separately —
; the user drops them in here after installing.
Name: "{app}\_gaiaCache"; Permissions: users-modify

[Icons]
Name: "{group}\BifrostDemo";          Filename: "{app}\{#MyDemoExeName}"
Name: "{group}\Bifrost CLI (cmd)";    Filename: "{cmd}"; Parameters: "/K cd /d ""{app}"""
Name: "{group}\Bifrost readme";       Filename: "{app}\readme.txt"
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\BifrostDemo";    Filename: "{app}\{#MyDemoExeName}"; Tasks: desktopicon

[Registry]
Root: HKLM; Subkey: "SYSTEM\CurrentControlSet\Control\Session Manager\Environment"; \
    ValueType: expandsz; ValueName: "Path"; ValueData: "{olddata};{app}"; \
    Check: NeedsAddPath(ExpandConstant('{app}')); \
    Tasks: addclitopath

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
  require the Windows Desktop variant — that runtime also ships the
  base .NET runtime that BifrostCli needs. We scan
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
    'Bifrost requires Microsoft .NET 8 Desktop Runtime (or any later major version, e.g. 9, 10).' + #13#10 +
    'It does not appear to be installed on this computer.' + #13#10 + #13#10 +
    'Click YES to open the official Microsoft download page in your browser.' + #13#10 +
    'After installing the runtime, re-run this Setup.' + #13#10 + #13#10 +
    'Click NO to cancel without opening the browser.';

  if MsgBox(Msg, mbConfirmation, MB_YESNO) = IDYES then
    ShellExec('open', DotNetDownloadPage, '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode);

  Result := False;
end;

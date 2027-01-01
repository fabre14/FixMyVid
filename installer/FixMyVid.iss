#define MyAppName "Fix My Vid"
#define MyAppVersion "1.5.1"
#define MyAppPublisher "Isaac Fàbregas"
#define MyAppURL "https://github.com/fabre14/FixMyVid"
#define MyAppExeName "FixMyVid.exe"
#define MyAppUserModelId "Fabre14.FixMyVid.Desktop"

#ifdef FrameworkDependent
  #define MyOutputSuffix "-desktop-framework-dependent"
#else
  #define MyOutputSuffix "-desktop"
#endif

[Setup]
AppId={{51A83817-EC79-4B09-A8BF-DC30CE9FA7A5}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
DefaultDirName={localappdata}\Programs\Fix My Vid
DefaultGroupName=Fix My Vid
DisableProgramGroupPage=yes
OutputDir=output
OutputBaseFilename=FixMyVid-Setup-{#MyAppVersion}{#MyOutputSuffix}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\src\FixMyVid.Desktop\FixMyVid.ico
WizardSmallImageFile=assets\FixMyVid-wizard.png
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
UninstallDisplayIcon={app}\{#MyAppExeName}
VersionInfoVersion=1.5.1.0
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription=Fix My Vid desktop media toolkit
VersionInfoProductName={#MyAppName}

[Types]
Name: "desktop"; Description: "Fix My Vid Desktop"

[Components]
Name: "desktop"; Description: "Fix My Vid Desktop"; Types: desktop; Flags: fixed; ExtraDiskSpaceRequired: 8388608

[Files]
Source: "..\LICENSE"; DestDir: "{app}\LICENSES"; DestName: "FixMyVid-MIT.txt"; Components: desktop; Flags: ignoreversion
#ifdef FrameworkDependent
#ifndef DesktopSource
#define DesktopSource "..\bin\Release\net8.0-windows"
#endif
Source: "{#DesktopSource}\*"; DestDir: "{app}"; Components: desktop; Excludes: "*.pdb,win-x64\*,FixMyVid.Legacy\FixMyVid.exe,FixMyVid.Legacy\settings.json"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\docs\THIRD_PARTY_NOTICES.md"; DestDir: "{app}\LICENSES"; Components: desktop; Flags: ignoreversion
#else
Source: "staging\Desktop\*"; DestDir: "{app}"; Components: desktop; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "staging\LICENSES\*"; DestDir: "{app}\LICENSES"; Components: desktop; Flags: ignoreversion recursesubdirs createallsubdirs
#endif

[InstallDelete]
; Remove only the known, superseded app folders from the browser-first package.
Type: filesandordirs; Name: "{app}\Local"
Type: filesandordirs; Name: "{app}\Desktop"

[Icons]
Name: "{group}\Fix My Vid"; Filename: "{app}\{#MyAppExeName}"; AppUserModelID: "{#MyAppUserModelId}"; Components: desktop; Comment: "Local desktop media toolkit"
Name: "{autodesktop}\Fix My Vid"; Filename: "{app}\{#MyAppExeName}"; AppUserModelID: "{#MyAppUserModelId}"; Components: desktop; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"; Flags: unchecked

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Open Fix My Vid"; Flags: nowait postinstall skipifsilent; Components: desktop

[Code]
var
  ExperiencePage: TOutputMsgWizardPage;
#ifdef FrameworkDependent
  PrerequisitesPage: TOutputMsgWizardPage;
#endif

#ifdef FrameworkDependent
function HasDotNet8DesktopRuntime: Boolean;
var
  RuntimeDirectory: String;
  FindRec: TFindRec;
begin
  Result := False;
  RuntimeDirectory := ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App');
  if FindFirst(RuntimeDirectory + '\*', FindRec) then
  try
    repeat
      if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY <> 0) and (Pos('8.', FindRec.Name) = 1) then Result := True;
    until Result or (not FindNext(FindRec));
  finally
    FindClose(FindRec);
  end;
end;

procedure OpenRuntimeDownload;
var
  ErrorCode: Integer;
begin
  ShellExec('open', 'https://dotnet.microsoft.com/download/dotnet/8.0/runtime', '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode);
end;
#endif

procedure InitializeWizard;
begin
  ExperiencePage := CreateOutputMsgPage(
    wpWelcome,
    'A straightforward local desktop app',
    'Choose a folder, choose an outcome, review the plan, and run it.',
    'FIX MY VID DESKTOP' + #13#10 +
    'This installer provides one normal Windows application. There is no browser dashboard, pairing code, background service or separate launcher to manage.' + #13#10 + #13#10 +
    'LOCAL AND TRANSPARENT' + #13#10 +
    'Media analysis and FFmpeg work run on this PC while Fix My Vid is open. Your videos are never uploaded. The app uses the normal Windows folder picker; choose only the folders you want it to read.' + #13#10 + #13#10 +
    'DEPENDENCIES' + #13#10 +
#ifdef FrameworkDependent
    'This lightweight build needs the Windows .NET 8 Desktop Runtime. FFmpeg and FFprobe are required for media work but are not bundled or installed; configure existing tools in Settings or download them from their official sites.'
#else
    'This build carries its own .NET runtime. FFmpeg and FFprobe are required for media work but are not bundled or installed; configure existing tools in Settings or download them from their official sites.'
#endif
  );
#ifdef FrameworkDependent
  PrerequisitesPage := CreateOutputMsgPage(
    ExperiencePage.ID,
    'System requirement',
    'One lightweight Windows dependency.',
    'Windows Desktop Runtime 8 (x64): ' +
    'Fix My Vid uses this standard Microsoft runtime. It is not installed automatically.'
  );
#endif
end;

#ifdef FrameworkDependent
function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID = PrerequisitesPage.ID) and (not HasDotNet8DesktopRuntime) then
  begin
    if MsgBox('Fix My Vid needs the Windows .NET 8 Desktop Runtime before it can start. Open the official Microsoft download page now?', mbInformation, MB_YESNO) = IDYES then OpenRuntimeDownload;
    Result := False;
  end;
end;
#endif

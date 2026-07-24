#define MyAppName "Fix My Vid"
#define MyAppVersion "0.1.4-alpha"
#define MyAppPublisher "Isaac Fabre"
#define MyAppURL "https://github.com/fabre14/FixMyVid"
#define MyAppExeName "FixMyVid.exe"
#define MyLocalLauncherExeName "FixMyVid.LocalLauncher.exe"

#ifdef LocalOnly
  #ifdef FrameworkDependent
    #define MyOutputSuffix "-framework-dependent-local"
  #else
    #define MyOutputSuffix "-local"
  #endif
#elif defined FrameworkDependent
  #define MyOutputSuffix "-framework-dependent"
#else
  #define MyOutputSuffix ""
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
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
UninstallDisplayIcon={app}\Local\{#MyLocalLauncherExeName}
VersionInfoVersion=0.1.0.0
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription=Fix My Vid local-first media toolkit
VersionInfoProductName={#MyAppName}

[Types]
#ifdef LocalOnly
Name: "local"; Description: "Fix My Vid Local — browser-first workspace (recommended)"
#else
Name: "complete"; Description: "Complete — Fix My Vid Local + Desktop app"
Name: "web"; Description: "Fix My Vid Local only — recommended for browser-first use"
Name: "custom"; Description: "Custom installation"; Flags: iscustom
#endif

[Components]
#ifdef LocalOnly
Name: "local"; Description: "Fix My Vid Local"; Types: local; Flags: fixed; ExtraDiskSpaceRequired: 12582912
#else
Name: "local"; Description: "Fix My Vid Local (required for the browser dashboard)"; Types: complete web custom; Flags: fixed; ExtraDiskSpaceRequired: 12582912
Name: "desktop"; Description: "Fix My Vid Desktop application (optional)"; Types: complete custom; ExtraDiskSpaceRequired: 8388608
#endif

[Files]
#ifdef FrameworkDependent
Source: "..\FixMyVid.LocalLauncher\bin\Release\net8.0-windows\*"; DestDir: "{app}\Local"; Components: local; Excludes: "*.pdb,win-x64\*,LocalEngine\win-x64\*"; Flags: ignoreversion recursesubdirs createallsubdirs
#ifndef LocalOnly
Source: "..\bin\Release\net8.0-windows\*"; DestDir: "{app}\Desktop"; Components: desktop; Excludes: "*.pdb,win-x64\*"; Flags: ignoreversion recursesubdirs createallsubdirs
#endif
Source: "..\docs\THIRD_PARTY_NOTICES.md"; DestDir: "{app}\LICENSES"; Components: local; Flags: ignoreversion
#else
Source: "staging\Local\*"; DestDir: "{app}\Local"; Components: local; Flags: ignoreversion recursesubdirs createallsubdirs
#ifndef LocalOnly
Source: "staging\Desktop\*"; DestDir: "{app}\Desktop"; Components: desktop; Flags: ignoreversion recursesubdirs createallsubdirs
#endif
Source: "staging\LICENSES\*"; DestDir: "{app}\LICENSES"; Components: local; Flags: ignoreversion recursesubdirs createallsubdirs
#endif

[Icons]
Name: "{group}\Fix My Vid Local"; Filename: "{app}\Local\{#MyLocalLauncherExeName}"; Components: local; Comment: "Launch the private local web dashboard"
#ifndef LocalOnly
Name: "{group}\Fix My Vid Desktop"; Filename: "{app}\Desktop\{#MyAppExeName}"; Components: desktop; Comment: "Launch the optional Windows desktop application"
#endif
Name: "{autodesktop}\Fix My Vid Local"; Filename: "{app}\Local\{#MyLocalLauncherExeName}"; Components: local; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut for Fix My Vid Local"; GroupDescription: "Shortcuts:"; Flags: unchecked

[Run]
Filename: "{app}\Local\{#MyLocalLauncherExeName}"; Description: "Open Fix My Vid Local now"; Flags: nowait postinstall skipifsilent; Components: local

[Code]
var
  ExperiencePage: TOutputMsgWizardPage;
#ifdef FrameworkDependent
  PrerequisitesPage: TOutputMsgWizardPage;
#endif

#ifdef FrameworkDependent
function HasDotNet8Runtime(const FrameworkName: String): Boolean;
var
  RuntimeDirectory: String;
  FindRec: TFindRec;
begin
  Result := False;
  RuntimeDirectory := ExpandConstant('{commonpf64}\dotnet\shared\') + FrameworkName;

  if FindFirst(RuntimeDirectory + '\*', FindRec) then
  try
    repeat
      if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY <> 0) and
         (Pos('8.', FindRec.Name) = 1) then
      begin
        Result := True;
      end;
    until Result or (not FindNext(FindRec));
  finally
    FindClose(FindRec);
  end;
end;

function MissingRuntimeSummary: String;
var
  HasDesktopRuntime: Boolean;
  HasAspNetRuntime: Boolean;
begin
  HasDesktopRuntime := HasDotNet8Runtime('Microsoft.WindowsDesktop.App');
  HasAspNetRuntime := HasDotNet8Runtime('Microsoft.AspNetCore.App');

  Result := 'Runtime check for this lightweight build:' + #13#10 + #13#10 +
    'Windows Desktop Runtime 8 (x64): ';
  if HasDesktopRuntime then
    Result := Result + 'detected'
  else
    Result := Result + 'missing';

  Result := Result + #13#10 +
    'ASP.NET Core Runtime 8 (x64): ';
  if HasAspNetRuntime then
    Result := Result + 'detected'
  else
    Result := Result + 'missing';

  Result := Result + #13#10 + #13#10 +
    'Fix My Vid Local needs both: the visible launcher uses the Windows Desktop Runtime and its private local engine uses the ASP.NET Core Runtime. ' +
    'Nothing is installed automatically. If either item is missing, the installer will open the official Microsoft download pages and you can run this installer again afterwards.';
end;

function RuntimesAvailable: Boolean;
begin
  Result := HasDotNet8Runtime('Microsoft.WindowsDesktop.App') and
    HasDotNet8Runtime('Microsoft.AspNetCore.App');
end;

procedure OpenRuntimeDownloads;
var
  ErrorCode: Integer;
begin
  if not HasDotNet8Runtime('Microsoft.WindowsDesktop.App') then
    ShellExec('open', 'https://dotnet.microsoft.com/download/dotnet/8.0/runtime', '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode);
  if not HasDotNet8Runtime('Microsoft.AspNetCore.App') then
    ShellExec('open', 'https://dotnet.microsoft.com/download/dotnet/8.0', '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode);
end;
#endif

procedure InitializeWizard;
begin
  ExperiencePage := CreateOutputMsgPage(
    wpWelcome,
    'Choose your Fix My Vid experience',
    'A local-first media toolkit — your videos stay on your PC.',
    'FIX MY VID LOCAL (always installed)' + #13#10 +
    'This is one user-facing app. When you open it, it starts a short-lived private helper and opens the dashboard in your usual browser. ' +
    'The helper is not a Windows service, does not start with Windows and stops completely when you close Fix My Vid Local. ' +
    'It is required for browser-based analysis, conversion, subtitle tools and batch actions. No video is uploaded.' + #13#10 + #13#10 +
#ifdef LocalOnly
    'BROWSER-FIRST ALPHA PACKAGE' + #13#10 +
    'This package contains Fix My Vid Local only. It is the recommended choice when you want the dashboard in your usual browser. ' +
    'The separate Complete package also includes the native Windows desktop interface.' + #13#10 + #13#10 +
#else
    'DESKTOP APPLICATION (optional)' + #13#10 +
    'The native Windows application provides the same local-first workflow in a dedicated desktop window. ' +
    'Choose it if you prefer a traditional app or want both ways of working.' + #13#10 + #13#10 +
#endif
    'DEPENDENCIES AND TRANSPARENCY' + #13#10 +
#ifdef FrameworkDependent
    'This lightweight installer requires Microsoft .NET 8: Windows Desktop Runtime for Fix My Vid Local and ASP.NET Core Runtime for its local engine. ' +
    'The next screen checks both requirements. FFmpeg and FFprobe are needed for media work but are not bundled or installed. You can use existing installations or download them from their official sites.'
#else
    'Fix My Vid Local carries its own .NET runtime and does not install a system-wide runtime. FFmpeg and FFprobe are needed for media work but are not bundled or installed by this alpha installer. ' +
    'You can use an existing installation or download them from ffmpeg.org; the app will explain how to configure them if they are missing.'
#endif
  );

#ifdef FrameworkDependent
  PrerequisitesPage := CreateOutputMsgPage(
    ExperiencePage.ID,
    'System requirements',
    'A small installer with transparent local dependencies.',
    MissingRuntimeSummary
  );
#endif
end;

#ifdef FrameworkDependent
function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID = PrerequisitesPage.ID) and (not RuntimesAvailable) then
  begin
    if MsgBox(
      'Fix My Vid Local cannot start until both required .NET 8 runtimes are installed.' + #13#10 + #13#10 +
      'Open the official Microsoft download pages now? After installing the missing runtime(s), run this installer again.',
      mbInformation,
      MB_YESNO
    ) = IDYES then
      OpenRuntimeDownloads;
    Result := False;
  end;
end;
#endif

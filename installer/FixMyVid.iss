#define MyAppName "Fix My Vid"
#define MyAppVersion "0.1.0-alpha"
#define MyAppPublisher "Isaac Fabre"
#define MyAppURL "https://github.com/fabre14/FixMyVid"
#define MyAppExeName "FixMyVid.exe"
#define MyLocalLauncherExeName "FixMyVid.LocalLauncher.exe"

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
OutputBaseFilename=FixMyVid-Setup-{#MyAppVersion}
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
Name: "complete"; Description: "Complete — Fix My Vid Local + Desktop app"
Name: "web"; Description: "Fix My Vid Local only — recommended for browser-first use"
Name: "custom"; Description: "Custom installation"; Flags: iscustom

[Components]
Name: "local"; Description: "Fix My Vid Local (required for the browser dashboard)"; Types: complete web custom; Flags: fixed; ExtraDiskSpaceRequired: 12582912
Name: "desktop"; Description: "Fix My Vid Desktop application (optional)"; Types: complete custom; ExtraDiskSpaceRequired: 8388608

[Files]
Source: "..\FixMyVid.LocalLauncher\bin\Release\net8.0-windows\*"; DestDir: "{app}\Local"; Components: local; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\bin\Release\net8.0-windows\*"; DestDir: "{app}\Desktop"; Components: desktop; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Fix My Vid Local"; Filename: "{app}\Local\{#MyLocalLauncherExeName}"; Components: local; Comment: "Launch the private local web dashboard"
Name: "{group}\Fix My Vid Desktop"; Filename: "{app}\Desktop\{#MyAppExeName}"; Components: desktop; Comment: "Launch the optional Windows desktop application"
Name: "{autodesktop}\Fix My Vid Local"; Filename: "{app}\Local\{#MyLocalLauncherExeName}"; Components: local; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut for Fix My Vid Local"; GroupDescription: "Shortcuts:"; Flags: unchecked

[Run]
Filename: "{app}\Local\{#MyLocalLauncherExeName}"; Description: "Open Fix My Vid Local now"; Flags: nowait postinstall skipifsilent; Components: local

[Code]
var
  ExperiencePage: TOutputMsgWizardPage;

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
    'DESKTOP APPLICATION (optional)' + #13#10 +
    'The native Windows application provides the same local-first workflow in a dedicated desktop window. ' +
    'Choose it if you prefer a traditional app or want both ways of working.' + #13#10 + #13#10 +
    'DEPENDENCIES' + #13#10 +
    'Fix My Vid needs the .NET 8 runtime. FFmpeg and FFprobe are detected from your computer; they are not bundled in this alpha installer. ' +
    'The app will explain how to configure them if they are missing.'
  );
end;

function HasDotNetRuntime(const RuntimeName: String): Boolean;
var
  RuntimeListPath: String;
  ResultCode: Integer;
  Lines: TArrayOfString;
  Index: Integer;
begin
  Result := False;
  RuntimeListPath := ExpandConstant('{tmp}\fixmyvid-dotnet-runtimes.txt');
  DeleteFile(RuntimeListPath);
  if not Exec(ExpandConstant('{cmd}'), '/C dotnet --list-runtimes > "' + RuntimeListPath + '"', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    Exit;
  if (ResultCode <> 0) or not LoadStringsFromFile(RuntimeListPath, Lines) then
    Exit;
  for Index := 0 to GetArrayLength(Lines) - 1 do
    if Pos(RuntimeName + ' 8.', Lines[Index]) = 1 then
    begin
      Result := True;
      Exit;
    end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if not HasDotNetRuntime('Microsoft.AspNetCore.App') then
  begin
    Result := 'Fix My Vid Local requires the Microsoft ASP.NET Core Runtime 8.x. ' +
      'Install it from https://dotnet.microsoft.com/download/dotnet/8.0, then run this installer again.';
    Exit;
  end;
  if WizardIsComponentSelected('desktop') and not HasDotNetRuntime('Microsoft.WindowsDesktop.App') then
    Result := 'The optional Fix My Vid Desktop application requires the Microsoft Windows Desktop Runtime 8.x. ' +
      'Install it from https://dotnet.microsoft.com/download/dotnet/8.0, then run this installer again.';
end;

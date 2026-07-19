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
Source: "staging\Local\*"; DestDir: "{app}\Local"; Components: local; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "staging\Desktop\*"; DestDir: "{app}\Desktop"; Components: desktop; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "staging\LICENSES\*"; DestDir: "{app}\LICENSES"; Components: local; Flags: ignoreversion recursesubdirs createallsubdirs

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
    'DEPENDENCIES AND TRANSPARENCY' + #13#10 +
    'Fix My Vid Local carries its own .NET runtime and does not install a system-wide runtime. FFmpeg and FFprobe are needed for media work but are not bundled or installed by this alpha installer. ' +
    'You can use an existing installation or download them from ffmpeg.org; the app will explain how to configure them if they are missing.'
  );
end;

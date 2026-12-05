#define MyAppName      "ToddlerLock"
#define MyAppVersion   "1.0.0"
#define MyAppPublisher "David Accola"
#define MyAppURL       "https://github.com/DavidAccola/toddler-lock"
#define MyAppExeName   "ToddlerLock.exe"
#define PublishDir     "bin\Release\net8.0-windows\win-x64\publish"

[Setup]
AppId={{295705BD-A726-4163-9240-01730F140F33}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}/releases
DefaultDirName={localappdata}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
; Run as standard user by default — installs to %LocalAppData%.
; If the user right-clicks and runs as admin, the [Registry] section
; below will also fix the Win+L registry key (ACL issue on some machines).
PrivilegesRequired=lowest
; No dialog asking "install for all users vs just me" — that generic prompt
; doesn't explain WHY you'd want admin. Instead we show an info page explaining it.
InfoBeforeFile=installer_info.rtf
OutputDir=installer-output
OutputBaseFilename=ToddlerLock Setup v{#MyAppVersion}
SetupIconFile=assets\toddlerlock.ico
VersionInfoVersion={#MyAppVersion}
Compression=lzma
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
CloseApplicationsFilter=*.exe
RestartApplications=no
ArchitecturesInstallIn64BitMode=x64compatible
ArchitecturesAllowed=x64compatible
MinVersion=10.0

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut";    GroupDescription: "Additional shortcuts:"
Name: "startup";     Description: "Start ToddlerLock automatically when Windows starts"; GroupDescription: "Startup:"

[Files]
Source: "{#PublishDir}\{#MyAppExeName}";          DestDir: "{app}"; Flags: ignoreversion
Source: "{#PublishDir}\D3DCompiler_47_cor3.dll";   DestDir: "{app}"; Flags: ignoreversion
Source: "{#PublishDir}\PenImc_cor3.dll";           DestDir: "{app}"; Flags: ignoreversion
Source: "{#PublishDir}\PresentationNative_cor3.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PublishDir}\vcruntime140_cor3.dll";     DestDir: "{app}"; Flags: ignoreversion
Source: "{#PublishDir}\wpfgfx_cor3.dll";           DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}";  Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
; Show the app icon in Add/Remove Programs / Installed Apps
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Uninstall\{#SetupSetting('AppId')}"; \
  ValueType: string; ValueName: "DisplayIcon"; ValueData: "{app}\{#MyAppExeName}"; \
  Flags: uninsdeletevalue

; Disable Win+L (lock workstation shortcut) while ToddlerLock is installed.
; Only applied when the installer is run as administrator — when run as a standard
; user the ACL on this key (set by some AV products) prevents writing.
; Automatically deleted on uninstall.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Policies\System"; \
  ValueType: dword; ValueName: "DisableLockWorkstation"; ValueData: 1; \
  Flags: uninsdeletevalue; Check: IsAdminInstallMode

; Start with Windows (optional — only if user chose the startup task)
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; \
  ValueType: string; ValueName: "ToddlerLock"; ValueData: """{app}\{#MyAppExeName}"""; \
  Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch {#MyAppName}"; \
  Flags: nowait postinstall skipifsilent

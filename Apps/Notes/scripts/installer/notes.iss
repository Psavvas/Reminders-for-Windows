; Build with scripts/build-installer.ps1 using the self-contained WinUI publish output.
[Setup]
AppId={{075828BB-E2D1-4714-AF41-13CE6405EAD8}
AppName=Notes for Windows
AppVersion={#AppVersion}
AppPublisher=paulsavvas.com
AppSupportURL=https://github.com/Psavvas/Reminders-for-Windows/issues
VersionInfoVersion={#AppVersion}
MinVersion=10.0.17763
#if Arch == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif

PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\Notes for Windows
DisableProgramGroupPage=yes
WizardStyle=modern
CloseApplications=yes
CloseApplicationsFilter=Notes.exe
RestartApplications=no
UninstallDisplayIcon={app}\Notes.exe
SetupIconFile={#SourceDir}\Assets\Notes.ico
OutputDir={#OutputDir}
OutputBaseFilename=Notes-for-Windows-{#Arch}-Setup
Compression=lzma2/max
SolidCompression=yes

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\..\PRIVACY.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\Notes for Windows"; Filename: "{app}\Notes.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\Notes for Windows"; Filename: "{app}\Notes.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\Notes.exe"; Description: "{cm:LaunchProgram,Notes for Windows}"; Flags: nowait postinstall skipifsilent

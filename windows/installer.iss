#define MyAppName "RDB Desktop Organizer"
#define MyAppVersion "1.2.0"
#define MyAppPublisher "RDB.BD"
#define MyAppExeName "RDB-Desktop-Organizer.exe"

[Setup]
AppId={{7B2E9C14-5A6F-4D38-8C91-2E4F6A8B0C1D}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL=https://rdb-bd.github.io/donate/
DefaultDirName={autopf}\RDB Desktop Organizer
DefaultGroupName=RDB Desktop Organizer
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=RDB-Desktop-Organizer-Setup
SetupIconFile=icon.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\{#MyAppExeName}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "..\dist\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\RDB Desktop Organizer"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\RDB Desktop Organizer"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch RDB Desktop Organizer"; Flags: nowait postinstall skipifsilent

[Setup]
AppId={{BAED0F74-8028-4F03-A49B-991DB41DEA70}
AppName=Teyvat Atlas
AppVersion={#AtlasVersion}
VersionInfoVersion={#AtlasVersion}.0
AppPublisher=Benny-xD
AppPublisherURL=https://github.com/Benny-xD/Teyvat-Atlas
AppUpdatesURL=https://github.com/Benny-xD/Teyvat-Atlas/releases
DefaultDirName={localappdata}\Programs\Teyvat Atlas
DefaultGroupName=Teyvat Atlas
UninstallDisplayIcon={app}\TeyvatAtlas.exe
SetupIconFile=prepared\Atlas.ico
AppMutex=Local\Teyvat-Atlas-PC1
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableProgramGroupPage=yes
DisableWelcomePage=no
OutputDir=out
OutputBaseFilename=Teyvat-Atlas-Setup
WizardStyle=modern
Compression=lzma2/fast
SolidCompression=yes
CloseApplications=no
RestartApplications=no
SetupLogging=yes
[Languages]
Name: "cs"; MessagesFile: "compiler:Languages\Czech.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"
[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
[Files]
Source: "prepared\*"; Excludes: "*.atlas"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "prepared\Teyvat-Atlas-{#AtlasVersion}.atlas"; DestDir: "{app}"; Flags: ignoreversion nocompression
[Icons]
Name: "{group}\Teyvat Atlas"; Filename: "{app}\TeyvatAtlas.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\Teyvat Atlas"; Filename: "{app}\TeyvatAtlas.exe"; WorkingDir: "{app}"; Tasks: desktopicon
[Run]
Filename: "{app}\TeyvatAtlas.exe"; WorkingDir: "{app}"; Description: "{cm:LaunchProgram,Teyvat Atlas}"; Flags: nowait postinstall skipifsilent

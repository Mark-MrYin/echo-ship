#define GameName "失控航域 · 回声号"
#define GameExe "失控航域.exe"
#define BuildFolder "..\试玩版_双形态"

[Setup]
AppId={{8B1E8F7B-18FE-4823-AB53-DB0279F69E1E}
AppName={#GameName}
AppVersion=0.1.20261124
AppPublisher=回声号项目组
DefaultDirName={localappdata}\Programs\EchoDomainPlaytest
DefaultGroupName=失控航域
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\{#GameExe}
OutputDir=..\联机测试安装包
OutputBaseFilename=失控航域_双形态联机试玩_Win64_安装包
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; Flags: unchecked

[Files]
Source: "{#BuildFolder}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\试玩说明.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#GameName}"; Filename: "{app}\{#GameExe}"; WorkingDir: "{app}"
Name: "{autodesktop}\{#GameName}"; Filename: "{app}\{#GameExe}"; WorkingDir: "{app}"; Tasks: desktopicon

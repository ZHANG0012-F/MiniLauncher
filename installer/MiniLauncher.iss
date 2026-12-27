; MiniLauncher 安装包脚本（Inno Setup 6）
; 按用户安装：装到 %LocalAppData%\Programs\MiniLauncher，不需要管理员权限，卸载走「应用和功能」

#define AppName "MiniLauncher"
#define AppVersion "1.4.0"
#define AppPublisher "ZHANG0012-F"
#define AppUrl "https://github.com/ZHANG0012-F/MiniLauncher"
#define AppExe "MiniLauncher.exe"

; 发布目录（CI 里用 /DPublishDir=out 覆盖）
#ifndef PublishDir
  #define PublishDir "..\发布"
#endif
#ifndef SetupOutDir
  #define SetupOutDir "..\发布"
#endif

[Setup]
AppId={{6F3C1E7A-9D24-4B51-8C0E-2A5F7B9D1E34}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
AppUpdatesURL={#AppUrl}/releases
VersionInfoVersion={#AppVersion}
VersionInfoCompany={#AppPublisher}
VersionInfoDescription={#AppName} 安装程序
DefaultDirName={localappdata}\Programs\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir={#SetupOutDir}
OutputBaseFilename={#AppName}-{#AppVersion}-setup
SetupIconFile=..\MiniLauncher\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ShowLanguageDialog=no
CloseApplications=yes
RestartApplications=no
AllowNoIcons=yes
; 安装前先看使用协议，不接受就退出
LicenseFile=license.txt
; 卸载要能被脚本/静默调用，同时默认带一次确认（在 [Code] 里）
Uninstallable=yes

[Languages]
Name: "cn"; MessagesFile: "ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加任务："; Flags: checkedonce

[Files]
Source: "{#PublishDir}\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; DestName: "README.md"; Flags: ignoreversion skipifsourcedoesntexist
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"; Comment: "第三方 Minecraft 启动器"
Name: "{group}\卸载 {#AppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "现在启动 {#AppName}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Code]
// 卸载前提醒一次：会连安装目录一起删掉，游戏存档在别处不受影响
function InitializeUninstall(): Boolean;
var
  Answer: Integer;
begin
  Result := True;
  if UninstallSilent then Exit;   // 静默卸载（/SILENT、/VERYSILENT 或脚本调用）不打扰

  Answer := MsgBox(
    '卸载 MiniLauncher 会删除整个安装目录：' + #13#10 +
    ExpandConstant('{app}') + #13#10#13#10 +
    '你的存档、mods 和配置在游戏目录（默认 %AppData%\.minecraft），不会被删除。' + #13#10#13#10 +
    '确定要卸载吗？',
    mbConfirmation, MB_YESNO or MB_DEFBUTTON2);
  Result := Answer = IDYES;
end;

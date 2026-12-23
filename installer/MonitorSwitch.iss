; MonitorSwitch 安装脚本（Inno Setup 6）
; 编译示例：ISCC.exe installer\MonitorSwitch.iss /DMyAppVersion=1.0.0 /DPublishDir=..\publish-fx /DOutputName=MonitorSwitch-Setup

#define MyAppName "MonitorSwitch"
#define MyAppExeName "MonitorSwitch.exe"

#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif

; 发布目录与输出文件名由命令行传入，用于分别打包依赖框架版与自包含版
#ifndef PublishDir
  #define PublishDir "..\publish"
#endif

#ifndef OutputName
  #define OutputName "MonitorSwitch-Setup"
#endif

[Setup]
AppId={{8F4C2B1E-6D3A-4C5E-9B7F-2A1D3E4F5A6B}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
; 默认当前用户安装（不弹 UAC），允许在向导中选择管理员安装
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename={#OutputName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#MyAppExeName}

[Tasks]
; 不加 checkedonce，默认不勾选
Name: "autostart"; Description: "开机自动启动"; GroupDescription: "附加任务"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\卸载 {#MyAppName}"; Filename: "{uninstallexe}"

[Registry]
; 与程序内 StartupManager 写入的位置、值名、格式完全一致，卸载时一并清除
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "MonitorSwitch"; ValueData: """{app}\{#MyAppExeName}"""; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "启动 {#MyAppName}"; Flags: nowait postinstall skipifsilent

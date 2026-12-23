; MonitorSwitch 安装脚本（Inno Setup 6）
; 编译示例：ISCC.exe installer\MonitorSwitch.iss /DMyAppVersion=1.0.0

#define MyAppName "MonitorSwitch"
#define MyAppExeName "MonitorSwitch.exe"

#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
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
OutputBaseFilename=MonitorSwitch-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#MyAppExeName}

[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Tasks]
; 不加 checkedonce，默认不勾选
Name: "autostart"; Description: "开机自动启动"; GroupDescription: "附加任务"

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\卸载 {#MyAppName}"; Filename: "{uninstallexe}"

[Registry]
; 与程序内 StartupManager 写入的位置、值名、格式完全一致，卸载时一并清除
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "MonitorSwitch"; ValueData: """{app}\{#MyAppExeName}"""; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "启动 {#MyAppName}"; Flags: nowait postinstall skipifsilent

[Code]
const
  DotNetRuntimeKey = 'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App';
  DotNetDownloadUrl = 'https://dotnet.microsoft.com/download/dotnet/10.0';

function HasDotNet10DesktopRuntime(): Boolean;
var
  Names: TArrayOfString;
  I: Integer;
begin
  Result := False;

  if not RegGetValueNames(HKLM64, DotNetRuntimeKey, Names) then
    Exit;

  for I := 0 to GetArrayLength(Names) - 1 do
  begin
    if (Length(Names[I]) >= 3) and (Copy(Names[I], 1, 3) = '10.') then
    begin
      Result := True;
      Exit;
    end;
  end;
end;

procedure InitializeSetup();
var
  ErrorCode: Integer;
begin
  if not HasDotNet10DesktopRuntime() then
  begin
    if MsgBox('未检测到 .NET 10 Desktop Runtime，程序安装后将无法运行。' + #13#10 + #13#10 +
              '是否打开下载页面？', mbConfirmation, MB_YESNO) = IDYES then
    begin
      ShellExec('open', DotNetDownloadUrl, '', '', SW_SHOW, ewNoWait, ErrorCode);
    end;
  end;
end;

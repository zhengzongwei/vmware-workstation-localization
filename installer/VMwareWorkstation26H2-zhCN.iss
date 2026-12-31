; VMware Workstation 26H2 Simplified Chinese unofficial patch
; Inno Setup 6.x script (tested with ISCC 6.7.3).
; Production: ISCC.exe installer\VMwareWorkstation26H2-zhCN.iss
; Sandbox test build: define TEST_MODE, TestRoot, TestAppData, TestOutputDir.

#define MyAppName "VMware Workstation 26H2 简体中文补丁（非官方）"
#define MyAppVersion "26H2.3.0"
#define MyAppPublisher "zhengzongwei"
#define MyExeName "VMwareWorkstation26H2-zhCN-Setup"

[Setup]
AppId=VMwareWorkstation26H2-zhCN-Patch-Inno
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL=https://code.dev.cloud/zhengzongwei/vmware-workstation-localization
AppSupportURL=https://code.dev.cloud/zhengzongwei/vmware-workstation-localization
VersionInfoVersion=2.3.0.0
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription=VMware Workstation 26H2 简体中文补丁（非官方）安装程序
VersionInfoProductName={#MyAppName}
VersionInfoProductTextVersion={#MyAppVersion}
VersionInfoCopyright=非官方个人学习补丁；VMware 资源及商标权利归其权利人所有
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
DisableDirPage=yes
UsePreviousAppDir=no
AllowNoIcons=yes
SetupIconFile=..\.work\icons\vmware-workstation.ico
UninstallDisplayIcon={app}\vmware.exe
UninstallDisplayName={#MyAppName}
UninstallFilesDir={app}\messages\zh_CN
WizardStyle=modern
WizardImageFile=..\.work\icons\setup-sidebar.bmp
WizardSmallImageFile=..\.work\icons\vmware-icon-64.png
Compression=lzma2/max
SolidCompression=yes
CloseApplications=no
RestartApplications=no
SetupLogging=yes

#ifdef TEST_MODE
; Compile-time sandbox variant: no admin, no Add/Remove registration, no real VMware/prefs.
DefaultDirName={#TestRoot}
OutputDir={#TestOutputDir}
OutputBaseFilename=VMwareWorkstation26H2-zhCN-Setup-Test
PrivilegesRequired=lowest
CreateUninstallRegKey=no
#else
DefaultDirName={code:GetVmwareInstallDir}
OutputDir=..\dist
OutputBaseFilename={#MyExeName}
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif

[Languages]
Name: "chinese"; MessagesFile: "languages\ChineseSimplified.isl"

[Files]
Source: "prefs-locale.ps1"; DestDir: "{app}\messages\zh_CN"; DestName: ".prefs-locale.ps1"; Flags: ignoreversion
Source: "patch-tray.ps1"; DestDir: "{app}\messages\zh_CN"; DestName: ".patch-tray.ps1"; Flags: ignoreversion
Source: "..\patches\tray\26H2\25993741.json"; DestDir: "{app}\messages\zh_CN"; DestName: ".tray-patch.json"; Flags: ignoreversion
Source: "..\patches\tray\26H2\vmware-tray-original.exe"; DestDir: "{app}\messages\zh_CN"; DestName: ".tray-original.exe"; Flags: ignoreversion
Source: "patch-vnetcfg.ps1"; DestDir: "{app}\messages\zh_CN"; DestName: ".patch-vnetcfg.ps1"; Flags: ignoreversion
Source: "..\patches\vnetcfg\26H2\25993741.json"; DestDir: "{app}\messages\zh_CN"; DestName: ".vnetcfg-patch.json"; Flags: ignoreversion
Source: "..\patches\vnetcfg\26H2\vmnetcfg-original.exe"; DestDir: "{app}\messages\zh_CN"; DestName: ".vmnetcfg-original.exe"; Flags: ignoreversion
Source: "patch-vmapputil.ps1"; DestDir: "{app}\messages\zh_CN"; DestName: ".patch-vmapputil.ps1"; Flags: ignoreversion
Source: "..\patches\vmapputil\26H2\vmapputil.dll"; DestDir: "{app}\messages\zh_CN"; DestName: ".vmapputil-zh.dll"; Flags: ignoreversion
Source: "..\patches\vmapputil\26H2\vmapputil-original.dll"; DestDir: "{app}\messages\zh_CN"; DestName: ".vmapputil-original.dll"; Flags: ignoreversion
Source: "..\.work\inno-build\payload\messages\zh_CN\vmware.vmsg"; DestDir: "{app}\messages\zh_CN"; Flags: ignoreversion
Source: "..\.work\inno-build\payload\messages\zh_CN\vmui-zh_CN.dll"; DestDir: "{app}\messages\zh_CN"; Flags: ignoreversion
Source: "..\.work\inno-build\payload\messages\zh_CN\vmappsdk-zh_CN.dll"; DestDir: "{app}\messages\zh_CN"; Flags: ignoreversion

#ifndef TEST_MODE
[Registry]
; Remove registration left by the earlier NSIS package build.
Root: HKLM64; Subkey: "Software\Microsoft\Windows\CurrentVersion\Uninstall\VMwareWorkstation26H2-zhCN-Patch"; Flags: deletekey
Root: HKLM64; Subkey: "Software\VMwareWorkstation26H2-zhCN-Patch"; Flags: deletekey

[InstallDelete]
Type: files; Name: "{app}\uninstall-zh_CN_Patch.exe"
#endif

[UninstallDelete]
Type: filesandordirs; Name: "{app}\messages\zh_CN"

[Code]
var
  VmwareInstallPath: String;

function TrimTrailingSlash(Value: String): String;
begin
  Result := Value;
  if (Length(Result) > 3) and (Copy(Result, Length(Result), 1) = '\') then
    Delete(Result, Length(Result), 1);
end;

function ReadVmwareRegistry(const ValueName: String; var Value: String): Boolean;
begin
  Result := RegQueryStringValue(HKLM64, 'SOFTWARE\VMware, Inc.\VMware Workstation', ValueName, Value);
  if not Result then
    Result := RegQueryStringValue(HKLM, 'SOFTWARE\VMware, Inc.\VMware Workstation', ValueName, Value);
  if not Result then
    Result := RegQueryStringValue(HKLM32, 'SOFTWARE\VMware, Inc.\VMware Workstation', ValueName, Value);
end;

function GetVmwareInstallDir(Param: String): String;
var
  Path: String;
begin
#ifdef TEST_MODE
  Result := '{#TestRoot}';
#else
  if VmwareInstallPath <> '' then
    Result := VmwareInstallPath
  else if ReadVmwareRegistry('InstallPath', Path) then
    Result := TrimTrailingSlash(Path)
  else
    Result := ExpandConstant('{autopf}\VMware\VMware Workstation');
#endif
end;

function InitializeSetup(): Boolean;
var
  InstallPath, Version: String;
begin
  Result := False;
#ifdef TEST_MODE
  VmwareInstallPath := '{#TestRoot}';
  Result := True;
  Exit;
#endif
  if not ReadVmwareRegistry('InstallPath', InstallPath) then begin
    MsgBox('未检测到 VMware Workstation 安装。' + #13#10#13#10 +
      '请先安装 VMware Workstation 26H2（26.5.0 build-25993741）。', mbError, MB_OK);
    Exit;
  end;
  InstallPath := TrimTrailingSlash(InstallPath);
  if not FileExists(InstallPath + '\vmware.exe') then begin
    MsgBox('未在安装目录中找到 vmware.exe：' + #13#10 + InstallPath, mbError, MB_OK);
    Exit;
  end;
  if not ReadVmwareRegistry('ProductVersion', Version) then Version := '未知';
  if Version <> '26.5.0.25993741' then begin
    MsgBox('此补丁仅适用于 VMware Workstation 26H2（26.5.0 build-25993741）。' + #13#10#13#10 +
      '检测到的版本：' + Version + #13#10 +
      '请确认已安装正确版本后再运行。', mbError, MB_OK);
    Exit;
  end;
  VmwareInstallPath := InstallPath;
  Result := True;
end;

function IsProcessRunning(const ImageName: String): Boolean;
var
  CommandLine: String;
  ResultCode: Integer;
begin
  CommandLine := '/C tasklist /FI "IMAGENAME eq ' + ImageName + '" /NH | find /I "' + ImageName + '" >NUL';
  Result := Exec(ExpandConstant('{sys}\cmd.exe'), CommandLine, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0);
end;

procedure RunTaskKill(const Arguments: String);
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), Arguments, '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

function PrepareWorkstation(): String;
begin
  Result := '';
  if IsProcessRunning('vmware-vmx.exe') or IsProcessRunning('vmware-vmx-stats.exe') or
     IsProcessRunning('vmware-vmx-debug.exe') or IsProcessRunning('vmware-vmx-debug-stats.exe') or
     IsProcessRunning('vmware-kvm.exe') then begin
    Result := '检测到虚拟机正在运行。' + #13#10#13#10 +
      '请先关闭或挂起正在运行的虚拟机，然后重试。' + #13#10 +
      '为避免中断工作，本补丁不会强制关闭正在运行的虚拟机。';
    Exit;
  end;

  // Only the tray process is force-closed; it holds no unsaved work.
  RunTaskKill('/IM vmware-tray.exe /F');
  // Virtual Network Editor has no document state either.
  RunTaskKill('/IM vmnetcfg.exe /F');

  if IsProcessRunning('vmware.exe') then begin
    RunTaskKill('/IM vmware.exe');
    Sleep(1800);
    if IsProcessRunning('vmware.exe') then begin
      Result := 'VMware Workstation 正在运行且没有自动退出。' + #13#10#13#10 +
        '请手动关闭 Workstation 窗口及所有对话框，然后重试。';
      Exit;
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  NeedsRestart := False;
#ifdef TEST_MODE
  Result := '';
#else
  Result := PrepareWorkstation();
#endif
end;

function GetPreferencePath(): String;
begin
#ifdef TEST_MODE
  Result := '{#TestAppData}\preferences.ini';
#else
  Result := ExpandConstant('{userappdata}\VMware\preferences.ini');
#endif
end;

function RunPreferenceHelper(const Mode: String): Boolean;
var
  Helper, Parameters, PowerShell: String;
  ResultCode: Integer;
begin
  Result := False;
  Helper := ExpandConstant('{app}\messages\zh_CN\.prefs-locale.ps1');
  if not FileExists(Helper) then begin
    Log('Preference helper missing: ' + Helper);
    Exit;
  end;
  PowerShell := ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe');
  Parameters := '-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File "' + Helper +
    '" -Mode ' + Mode + ' -Locale zh_CN -IniPath "' + GetPreferencePath() + '"';
  if not Exec(PowerShell, Parameters, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then begin
    Log('Could not start Windows PowerShell for preference update.');
    Exit;
  end;
  Result := ResultCode = 0;
  if not Result then Log('Preference helper failed with exit code ' + IntToStr(ResultCode));
end;

function GetTrayBackupPath(): String;
begin
#ifdef TEST_MODE
  Result := '{#TestAppData}\tray-backups\vmware-tray.original.exe';
#else
  Result := ExpandConstant('{localappdata}\vmware-workstation-localization\backups\vmware-tray.original.exe');
#endif
end;

function RunTrayHelper(const Mode: String): Boolean;
var
  Helper, TrayExe, PatchJson, Original, Backup, Parameters, PowerShell: String;
  ResultCode: Integer;
begin
  Result := False;
  Helper := ExpandConstant('{app}\messages\zh_CN\.patch-tray.ps1');
  TrayExe := ExpandConstant('{app}\vmware-tray.exe');
  PatchJson := ExpandConstant('{app}\messages\zh_CN\.tray-patch.json');
  Original := ExpandConstant('{app}\messages\zh_CN\.tray-original.exe');
  Backup := GetTrayBackupPath();
  if not FileExists(Helper) then begin
    Log('Tray helper missing: ' + Helper);
    Exit;
  end;
  if not FileExists(TrayExe) then begin
    Log('VMware tray executable missing: ' + TrayExe);
    Exit;
  end;
  PowerShell := ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe');
  Parameters := '-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File "' + Helper +
    '" -Mode ' + Mode + ' -TrayPath "' + TrayExe + '" -PatchPath "' + PatchJson + '" -BackupPath "' + Backup + '" -OriginalPath "' + Original + '"';
  if not Exec(PowerShell, Parameters, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then begin
    Log('Could not start Windows PowerShell for tray localization.');
    Exit;
  end;
  Result := ResultCode = 0;
  if not Result then Log('Tray helper failed with exit code ' + IntToStr(ResultCode));
end;

function GetVnetCfgBackupPath(): String;
begin
#ifdef TEST_MODE
  Result := '{#TestAppData}\vnetcfg-backups\vmnetcfg.original.exe';
#else
  Result := ExpandConstant('{localappdata}\vmware-workstation-localization\backups\vmnetcfg.original.exe');
#endif
end;

function GetVmAppUtilBackupPath(): String;
begin
#ifdef TEST_MODE
  Result := '{#TestAppData}\vmapputil-backups\vmapputil.original.dll';
#else
  Result := ExpandConstant('{localappdata}\vmware-workstation-localization\backups\vmapputil.original.dll');
#endif
end;

function RunVmAppUtilHelper(const Mode: String): Boolean;
var
  Helper, Target, Payload, Original, Backup, Parameters, PowerShell: String;
  ResultCode: Integer;
begin
  Result := False;
  Helper := ExpandConstant('{app}\messages\zh_CN\.patch-vmapputil.ps1');
  Target := ExpandConstant('{app}\vmapputil.dll');
  Payload := ExpandConstant('{app}\messages\zh_CN\.vmapputil-zh.dll');
  Original := ExpandConstant('{app}\messages\zh_CN\.vmapputil-original.dll');
  Backup := GetVmAppUtilBackupPath();
  if not FileExists(Helper) or not FileExists(Target) then begin Log('Preferences patch inputs missing.'); Exit; end;
  PowerShell := ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe');
  Parameters := '-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File "' + Helper +
    '" -Mode ' + Mode + ' -TargetPath "' + Target + '" -PayloadPath "' + Payload + '" -BackupPath "' + Backup + '" -OriginalPath "' + Original + '"';
  if not Exec(PowerShell, Parameters, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then Exit;
  Result := ResultCode = 0;
  if not Result then Log('Preferences helper failed with exit code ' + IntToStr(ResultCode));
end;

function RunVnetCfgHelper(const Mode: String): Boolean;
var
  Helper, Target, PatchJson, Original, Backup, Parameters, PowerShell: String;
  ResultCode: Integer;
begin
  Result := False;
  Helper := ExpandConstant('{app}\messages\zh_CN\.patch-vnetcfg.ps1');
  Target := ExpandConstant('{app}\vmnetcfg.exe');
  PatchJson := ExpandConstant('{app}\messages\zh_CN\.vnetcfg-patch.json');
  Original := ExpandConstant('{app}\messages\zh_CN\.vmnetcfg-original.exe');
  Backup := GetVnetCfgBackupPath();
  if not FileExists(Helper) or not FileExists(Target) then begin
    Log('Virtual Network Editor patch inputs missing.');
    Exit;
  end;
  PowerShell := ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe');
  Parameters := '-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File "' + Helper +
    '" -Mode ' + Mode + ' -TargetPath "' + Target + '" -PatchPath "' + PatchJson + '" -BackupPath "' + Backup + '" -OriginalPath "' + Original + '"';
  if not Exec(PowerShell, Parameters, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then Exit;
  Result := ResultCode = 0;
  if not Result then Log('Virtual Network Editor helper failed with exit code ' + IntToStr(ResultCode));
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then begin
    if not RunVmAppUtilHelper('Apply') then begin
      RunVmAppUtilHelper('Restore');
      RaiseException('无法汉化 VMware Workstation 首选项界面。请确认 vmapputil.dll 属于 26H2 build-25993741 且未被其他程序修改后重试。');
    end;
    if not RunVnetCfgHelper('Apply') then begin
      RunVmAppUtilHelper('Restore');
      RunVnetCfgHelper('Restore');
      RaiseException('无法汉化 VMware 虚拟网络编辑器。请确认 vmnetcfg.exe 属于 26H2 build-25993741 且未被其他程序修改后重试。');
    end;
    if not RunTrayHelper('Apply') then begin
      RunVmAppUtilHelper('Restore');
      RunVnetCfgHelper('Restore');
      RunTrayHelper('Restore');
      RaiseException('无法汉化 VMware 托盘菜单。请确认 vmware-tray.exe 属于 26H2 build-25993741 且已关闭托盘图标后重试。');
    end;
    if not RunPreferenceHelper('Set') then begin
      if not RunTrayHelper('Restore') then
        Log('Could not roll back tray localization after preference failure.');
      if not RunVnetCfgHelper('Restore') then
        Log('Could not roll back Virtual Network Editor localization after preference failure.');
      if not RunVmAppUtilHelper('Restore') then
        Log('Could not roll back Preferences localization after preference failure.');
      RaiseException('无法写入 VMware 语言设置。请检查 preferences.ini 的访问权限后重试。');
    end;
  end;
end;

function InitializeUninstall(): Boolean;
var
  Problem: String;
begin
#ifdef TEST_MODE
  Result := True;
  Exit;
#endif
  Problem := PrepareWorkstation();
  if Problem <> '' then begin
    MsgBox(Problem, mbError, MB_OK);
    Result := False;
  end else
    Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then begin
    if not RunVmAppUtilHelper('Restore') then
      MsgBox('无法恢复原版 VMware 首选项资源。' + #13#10 +
        '原版备份仍保留，中文语言文件会继续移除；可稍后运行安装包修复或手动恢复。', mbError, MB_OK);
    if not RunVnetCfgHelper('Restore') then
      MsgBox('无法恢复原版 VMware 虚拟网络编辑器。' + #13#10 +
        '原版备份仍保留，中文语言文件会继续移除；可稍后运行安装包修复或手动恢复。', mbError, MB_OK);
    if not RunTrayHelper('Restore') then
      MsgBox('无法恢复原版 VMware 托盘菜单。' + #13#10 +
        '原版备份仍保留，中文语言文件会继续移除；可稍后以管理员身份运行安装包修复或手动恢复。', mbError, MB_OK);
    if not RunPreferenceHelper('Remove') then
      MsgBox('无法移除 preferences.ini 中的 pref.locale 设置。' + #13#10 +
        '中文语言文件仍会被移除，界面将回到默认语言。', mbError, MB_OK);
  end;
end;

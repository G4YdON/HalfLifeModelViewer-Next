; HalfLifeModelViewer-Next 的 Windows 安装程序（Inno Setup 6.7+）。
;
; 构建入口是 build/build-installer.ps1：先由 publish-portable.ps1 生成
; artifacts\app-win-x64，再用 ISCC 编译本脚本，产物为
;   artifacts\HalfLifeModelViewer-NextSetup-v<version>.exe
;
; 安装界面使用 Inno Setup 的 modern 向导（与本仓库参考的 LenovoLegionToolkit 相同），
; dynamic 让向导自动跟随 Windows 的浅色/深色外观；hidebevels 去掉旧式分隔线。
; 安装为每用户（PrivilegesRequired=lowest），默认目录与之前一致：
;   %LOCALAPPDATA%\Programs\HalfLifeModelViewer-Next
; 应用把 settings.json 写在 exe 同目录，因此默认装到用户可写目录而不是 Program Files。

#ifndef MyAppVersion
  #define MyAppVersion "0.2.1"
#endif

; 由 build-installer.ps1 通过 /D 传入绝对路径；手工编译时回退到仓库相对路径。
#ifndef AppSourceDir
  #define AppSourceDir "..\artifacts\app-win-x64"
#endif

#ifndef OutputDir
  #define OutputDir "..\artifacts"
#endif

#define MyAppName "HalfLifeModelViewer-Next"
#define MyAppExeName "HalfLifeModelViewer-Next.exe"

[Setup]
; AppId 唯一标识本 Inno Setup 产品，升级与卸载依赖它；发布后不要修改。
AppId={{7044E579-4240-4ED2-A2F5-2A7045C62C9B}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppName}
AppCopyright=Copyright (c) 2026 GAYd0N
AppComments=GoldSrc StudioModel (IDST v10) viewer and editor
VersionInfoVersion={#MyAppVersion}
VersionInfoProductVersion={#MyAppVersion}
VersionInfoCompany={#MyAppName}
VersionInfoDescription={#MyAppName} Setup
VersionInfoProductName={#MyAppName}
DefaultDirName={userpf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
DisableWelcomePage=no
AllowNoIcons=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
LicenseFile=..\LICENSE
OutputDir={#OutputDir}
OutputBaseFilename={#MyAppName}Setup-v{#MyAppVersion}
SetupIconFile=..\src\HalfLifeModelViewer.GUI\Assets\app.ico
WizardStyle=modern dynamic hidebevels
WizardSmallImageFile=..\src\HalfLifeModelViewer.GUI\Assets\AppIcon.png
Compression=lzma2/ultra64
SolidCompression=yes
CloseApplications=force
ChangesAssociations=yes
SetupLogging=yes
UninstallDisplayName={#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}
MinVersion=10.0.17763

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "zhhans"; MessagesFile: "Languages\ChineseSimplified.isl"

[CustomMessages]
AdditionalTasks=Additional tasks
CreateDesktopIcon=Create a &desktop shortcut
AssociateMdl=Register as the default &application for .mdl files
LaunchAfterInstall=Launch {#MyAppName}
zhhans.AdditionalTasks=附加任务
zhhans.CreateDesktopIcon=创建桌面快捷方式(&D)
zhhans.AssociateMdl=将本程序注册为 .mdl 文件的默认打开程序(&A)
zhhans.LaunchAfterInstall=启动 {#MyAppName}

[Tasks]
; 两个复选框都在 modern 向导的「Select Additional Tasks / 选择附加任务」页，默认勾选。
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalTasks}"
Name: "associatemdl"; Description: "{cm:AssociateMdl}"; GroupDescription: "{cm:AdditionalTasks}"

[Files]
; 发布目录含主程序、WinUI/PRI/Assets、LICENSE.txt 与全部运行依赖。
Source: "{#AppSourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
; 开始菜单快捷方式始终创建；桌面快捷方式只随 desktopicon 任务创建。
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchAfterInstall}"; Flags: nowait postinstall skipifsilent

[Registry]
; ---------------------------------------------------------------------------
; 可选 .mdl 默认关联（仅 associatemdl 任务勾选时写入当前用户 HKCU，卸载时移除）。
; 程序本身不写注册表。
;
; 1) ProgID：文件类型名称、默认图标与打开命令。本程序自有键，卸载时整键删除。
Root: HKCU; Subkey: "Software\Classes\HalfLifeModelViewerNext.mdl"; ValueType: string; ValueData: "Half-Life StudioModel"; Tasks: associatemdl; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\HalfLifeModelViewerNext.mdl"; ValueType: string; ValueName: "FriendlyTypeName"; ValueData: "Half-Life StudioModel"; Tasks: associatemdl
Root: HKCU; Subkey: "Software\Classes\HalfLifeModelViewerNext.mdl\DefaultIcon"; ValueType: string; ValueData: """{app}\{#MyAppExeName}"",0"; Tasks: associatemdl
Root: HKCU; Subkey: "Software\Classes\HalfLifeModelViewerNext.mdl\shell\open\command"; ValueType: string; ValueData: """{app}\{#MyAppExeName}"" ""%1"""; Tasks: associatemdl
;
; 2) .mdl 扩展名：默认值指向 ProgID，并加入 OpenWithProgids。
;    .mdl 键可能已存在（例如 mdl_auto_file/ShellEx），所以只删除本程序写入的值，不整键删除。
Root: HKCU; Subkey: "Software\Classes\.mdl"; ValueType: string; ValueData: "HalfLifeModelViewerNext.mdl"; Tasks: associatemdl; Flags: uninsdeletevalue uninsdeletekeyifempty
Root: HKCU; Subkey: "Software\Classes\.mdl\OpenWithProgids"; ValueType: string; ValueName: "HalfLifeModelViewerNext.mdl"; ValueData: ""; Tasks: associatemdl; Flags: uninsdeletevalue uninsdeletekeyifempty
;
; 3) 资源管理器「打开方式」列表。
Root: HKCU; Subkey: "Software\Classes\Applications\{#MyAppExeName}"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "HalfLife Model Viewer Next"; Tasks: associatemdl; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Applications\{#MyAppExeName}\DefaultIcon"; ValueType: string; ValueData: """{app}\{#MyAppExeName}"",0"; Tasks: associatemdl
Root: HKCU; Subkey: "Software\Classes\Applications\{#MyAppExeName}\shell\open\command"; ValueType: string; ValueData: """{app}\{#MyAppExeName}"" ""%1"""; Tasks: associatemdl
Root: HKCU; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".mdl"; ValueData: ""; Tasks: associatemdl
;
; 4) Windows 设置 → 默认应用：Capabilities + RegisteredApplications。
Root: HKCU; Subkey: "Software\{#MyAppName}\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "HalfLife Model Viewer Next"; Tasks: associatemdl; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\{#MyAppName}\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "Viewer and editor for GoldSrc StudioModel (.mdl) files"; Tasks: associatemdl
Root: HKCU; Subkey: "Software\{#MyAppName}\Capabilities"; ValueType: string; ValueName: "ApplicationIcon"; ValueData: "{app}\{#MyAppExeName},0"; Tasks: associatemdl
Root: HKCU; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".mdl"; ValueData: "HalfLifeModelViewerNext.mdl"; Tasks: associatemdl
Root: HKCU; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "{#MyAppName}"; ValueData: "Software\{#MyAppName}\Capabilities"; Tasks: associatemdl; Flags: uninsdeletevalue
; 本程序不使用 HKCU\Software\HalfLifeModelViewer-Next 保存设置，卸载时整键清理
; Capabilities 所在的父键（包括旧 MSI 留下的 Installed 标记）。
Root: HKCU; Subkey: "Software\{#MyAppName}"; ValueType: none; Tasks: associatemdl; Flags: uninsdeletekey

[Code]
// .mdl 默认关联由安装任务写入；Windows 10/11 已由用户选择的默认应用（UserChoice）
// 由系统保护，安装程序不绕过它。若系统仍保留旧选择，请在「打开方式」或
// 「设置 → 默认应用」中确认一次 HalfLifeModelViewer-Next。

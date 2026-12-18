# HalfLifeModelViewer-Next

GoldSrc StudioModel（IDST v10）模型的查看与编辑工具。WinUI 3 桌面应用，Direct3D 11 渲染，
用来打开 Half-Life、Counter-Strike 1.6、Sven Co-op 等游戏的 `.mdl`：播放动画、逐个信息页检查模型数据，
也能改掉一部分字段后写回原文件。

> **注意**：本项目是完全 vibe coding 的产物，稳定性和可用性未经严格测试，可能还有没发现的问题。
> 用它写回 `.mdl` 之前请先备份原文件。

## 功能

- **打开**：文件选择器、拖放、命令行参数或 Ctrl+O；一次可开多个文件，每个模型一个标签页。
  从资源管理器双击打开时，默认转到已运行实例的新标签。
- **解析**：主文件、同目录 `<name>T.mdl`（主文件没有纹理表时自动加载，缺 T 文件就按白模显示）、
  `<name>01.mdl` 序列组，大小写不敏感，加载问题列在诊断里。Body Parts 按 `nummodels`/`base`
  读取全部子模型（bodygroups）；直接打开 `IDSQ` 序列组文件时自动转到同目录的主模型。
- **三维视图**：纹理 / 平滑 / 平面 / 线框 / 线框叠加等渲染模式，不透明度、背面剔除、镜像 X/Y/Z；
  支持遮罩透明、加法混合、铬面球面映射与 FlatShade。方向光、环境光与阴影可调。
- **相机**：轨道 / 自由 / 第一人称三种，透视与正交投影，FOV 可调；加载时自动取景。
- **动画**：播放、暂停、逐帧、滑块、循环，显示 FPS；支持 2/4/9 向混合、骨骼控制器与嘴部控制器。
- **场景辅助**：坐标轴、骨骼、附件、视点、碰撞盒、包围盒、裁剪盒、法线、玩家碰撞盒、准星、
  参考线、地面与背景色。
- **13 个信息页**：Cameras、Scene、Model Display、Lighting、Model Data、Sequences、Body Parts、
  Textures、Bones、Bone Controllers、Attachments、Hitboxes、Transformation。
  Structure 相关页勾选 `Show All` 后，左键单击三维视图即可点选骨骼、控制器、附件与碰撞盒，
  选中项高亮，切换页面后保留。
- **编辑**：纹理名称与标志、序列事件（增删、帧号、事件编号、选项）、碰撞盒 Hitgroup，
  以及 Transformation 页的整体旋转、缩放与位移。改动都能撤销（Ctrl+Z / Ctrl+Y）。
- **保存**：Save / Ctrl+S 就地写回 `.mdl`；关闭窗口时若有未保存的模型会先询问。
- **截图**：F10 保存 BMP 到模型所在目录。
- **界面**：Mica 背景、自定义标题栏，主题可跟随系统或固定浅色 / 深色。界面语言为英文。
- **资源管理器缩略图**：在 **Settings → Files** 点击 **Register as default for .mdl**，或在安装时勾选
  `.mdl` 默认关联，把本程序注册为默认打开方式后，资源管理器会用
  [GoldSrcModelThumbnailProvider](https://github.com/G4YdON/GoldSrcModelThumbnailProvider)
  渲染并显示模型的缩略图。

## 使用

```powershell
HalfLifeModelViewer-Next.exe <path-to-model.mdl>
```

也可以把文件拖进窗口，或用 Ctrl+O 打开。

## 可编辑的内容

- 纹理名称（Windows-1252，最多 63 字节）与纹理标志。
- 序列事件：帧号、事件编号、选项（最多 63 字节）。
- 骨骼控制器：Start、End、Rest、Index（Controller 0–3 / Mouth 0–3），以及驱动的骨骼与轴。
- 附件：名称（Windows-1252，最多 31 字节且不与其他附件重名）、所挂骨骼与 Origin；Type 与 Vectors 只读。
- 整体变换：绝对旋转、绝对缩放（可分别作用于网格、骨骼、碰撞盒、序列包围盒、视点与附件）与绝对位移。
  数值始终相对加载时的模型计算，重复应用同一个值不会累积；每次 Apply 是一条可撤销命令。
  Mirror X/Y/Z 是显示开关，在 Model Display 页。

Bone Controllers 页的 `Value` 滑条只用于预览姿态（普通控制器取 Start–End，嘴部取 0–64），不写入文件。
Attachments 页的名称在回车或失焦时提交，非法名称会回退；骨骼与 Origin 改动即时提交。

保存采用就地补丁：固定长度字段原地改写；事件增删时把该序列的事件表追加到文件末尾，
再更新序列头与文件头长度。不做整文件重写，也没有「另存为」。

## 环境要求

- Windows 10 1809 或更高（x64）
- .NET SDK 10（开发时使用 `10.0.402`；目标框架 `net10.0-windows10.0.19041.0`）
- Visual Studio 2022 17.10+ 或更新版本。仅构建托管项目、运行单元测试或使用 AOT 发布需要 .NET SDK；
  构建和发布缩略图组件还需要 Visual Studio 的「使用 C++ 的桌面开发」工作负载（x64 MSVC v143 / v145）。

仓库用子模块引入缩略图组件。克隆后若 `third_party/GoldSrcModelThumbnailProvider` 为空，先执行：

```powershell
git submodule update --init --recursive
```

## 构建、测试与运行

```powershell
dotnet build .\HalfLifeModelViewer-Next.slnx -c Debug -p:Platform=x64
dotnet test  .\HalfLifeModelViewer-Next.slnx -c Debug -p:Platform=x64
dotnet run   --project .\src\HalfLifeModelViewer.GUI\HalfLifeModelViewer.GUI.csproj -c Debug -p:Platform=x64
```

也可以直接用 `build/build.ps1`。构建开启了 `TreatWarningsAsErrors`，任何警告都会失败。

`HalfLifeModelViewer.Core` 负责 MDL 解析、动画、编辑命令与写回，`HalfLifeModelViewer.Rendering`
负责 D3D11 渲染、相机与纹理，`HalfLifeModelViewer.GUI` 是 WinUI 3 应用。
`third_party/GoldSrcModelThumbnailProvider` 是独立的原生 C++ COM 缩略图组件，版本由子模块提交固定。

## 发布

只提供 Release AOT 发布：.NET 由 Native AOT 自包含；不随包打包 Windows SDK 或 Windows App SDK
运行时，WinUI 使用目标机已安装的 Windows App Runtime 2.7。目标机无需安装 .NET，但需要安装
Windows App Runtime 2.7（x64）。

```powershell
# AOT 发布：目录约 11.0 MB，ZIP 约 4.3 MB
powershell -ExecutionPolicy Bypass -File .\build\publish-portable.ps1

# 额外生成 .7z（LZMA2，体积约为 ZIP 的 55–60%，需要本机装 7-Zip）
powershell -ExecutionPolicy Bypass -File .\build\publish-portable.ps1 -SevenZip

# 安装程序使用同样的发布目录，先发布再打包（需要 Inno Setup 6.7+，见下）
powershell -ExecutionPolicy Bypass -File .\build\build-installer.ps1
```

产物在 `artifacts/`（已忽略）：

| 形态 | 发布目录 | 压缩包 |
|---|---|---|
| AOT + 系统 Windows App Runtime + 缩略图组件 | `artifacts/app-win-x64/` | `HalfLifeModelViewer-Next-<version>-win-x64-portable.zip`（`.7z` 可选） |
| 安装程序 | — | `HalfLifeModelViewer-NextSetup-v<version>.exe` |

运行前需安装 [Windows App Runtime 2.7](https://learn.microsoft.com/windows/apps/windows-app-sdk/downloads)
（运行 `WindowsAppRuntimeInstall-x64.exe`）。普通使用无需安装 .NET 运行时。

带缩略图组件的发布由 `build/publish-portable.ps1` 自动完成：发布 .NET 应用后调用
`build/build-thumbnail-provider.ps1`，从子模块编译 x64 的 `GoldSrcModelThumbnailProvider64.dll`
并复制进发布目录与 ZIP。脚本会自动选择 v143 / v145 工具集，并通过 NuGet CLI 还原上游的
`packages.config` 构建依赖（本机没有 NuGet CLI 时，会下载固定版本到
`%LOCALAPPDATA%\HalfLifeModelViewer-Next\build-tools\`），首次构建需要联网。Portable ZIP 只携带 DLL，
解压时不会写注册表；解压后可在设置页点击注册按钮，或使用下面的安装程序关联任务启用打开方式与缩略图。

安装程序用 `installer/HalfLifeModelViewer.iss`（Inno Setup 6.7.3 构建），采用 Inno Setup 自带的
modern 向导（`WizardStyle=modern dynamic hidebevels`，与 LenovoLegionToolkit 同类风格），
自动跟随 Windows 的浅色/深色外观，不使用自绘 UI。流程：
欢迎 → 许可协议 → 选择目标目录 → 选择附加任务 → 准备安装 → 安装进度 → 完成（可勾选启动程序）。
默认装到 `%LOCALAPPDATA%\Programs\HalfLifeModelViewer-Next`，每用户安装、不需要管理员权限；
开始菜单快捷方式始终创建，支持覆盖升级与卸载。构建前需要安装 Inno Setup 6.7 或更高版本：

```powershell
winget install --id JRSoftware.InnoSetup -e --scope user
```

「选择目标目录」页可以浏览或直接编辑安装路径。「选择附加任务」页有两个复选框，默认都勾选：

- **Create a desktop shortcut**：创建桌面快捷方式。
- **Register as the default application for .mdl files**：把 GoldSrc StudioModel（`.mdl`）关联到本程序。
  选中后安装包为当前用户写入 ProgID、`.mdl` 默认值、Open With 列表和「默认应用」注册信息
  （`HKCU`），同时为资源管理器注册缩略图提供程序，卸载时移除。
  缩略图组件只挂在本程序的 ProgID 与「打开方式」应用条目（`Applications\HalfLifeModelViewer-Next.exe`）
  之下，不写扩展名级的 `.mdl\ShellEx`，所以只有把本程序选为 `.mdl` 的默认打开方式后才会使用它；
  其他程序作为默认打开方式时不受影响。若之前用上游的 `regsvr32` 方式全局注册过同一个 COM 类，
  启用此任务会把它的 `InProcServer32` 改为随应用安装的 DLL，并迁移掉旧的扩展名级挂钩。
  Windows 10/11 若已经由用户指定了其他默认应用，
  系统保护的用户选择不会被绕过，需要到「打开方式」或「设置 → 默认应用」中确认一次。

安装后也可以随时在 **Settings → Files** 点击 **Register as default for .mdl**（中文界面为
「注册为 .mdl 默认打开方式」）。按钮会按当前运行的 EXE 与旁边的
`GoldSrcModelThumbnailProvider64.dll` 为当前用户写入上面同一组关联和缩略图注册，并通知 Shell 刷新；
不需要管理员权限。若 DLL 与 EXE 不在同一目录，仍会注册打开方式，并用黄色提示说明缩略图不可用。
Windows 10/11 的 `UserChoice` 若已经指向其他程序，应用不能直接覆盖它：注册完成后会自动打开系统
「默认应用」设置，按提示确认 HalfLifeModelViewer-Next 即可。安装包卸载时会同时清理安装任务写入的项，
以及指向本次安装 EXE 的自注册项；指向其他便携版目录的注册不会被误删。

安装界面提供英文与简体中文（跟随系统语言）。免交互安装可用 Inno Setup 的参数指定安装路径与任务：

```powershell
.\artifacts\HalfLifeModelViewer-NextSetup-v0.3.0.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART `
  /DIR="D:\Apps\HalfLifeModelViewer-Next" /TASKS="desktopicon,associatemdl"
```

不需要某个可选任务时从 `/TASKS` 中去掉对应名称（`/TASKS=""` 表示两个都不启用）。

安装包和 exe 都没有代码签名，Windows 会提示「未知发布者」，SmartScreen 也可能拦一次。
所以默认发 Portable ZIP：解压即用、升级就是覆盖目录；安装程序留给需要开始菜单、桌面快捷方式、
`.mdl` 默认关联和卸载项的场景。

### 体积构成与取舍

- `Microsoft.WindowsAppSDK` 元包会连带 AI/ML（onnxruntime 24 MB + DirectML 19 MB 等）、
  Search、Widgets，本应用一个都不用；工程已改为按组件包引用，省约 53 MB。
- Release 发布配置启用 `PublishAot=true`、`PublishTrimmed=true`、`TrimMode=full` 与
  `PublishReadyToRun=true`，保持 `SelfContained=true`，并设置 `WindowsAppSDKSelfContained=false`，
  在 Release 下不生成 PDB。
- Windows SDK 只参与构建，不会进入发布目录。`WindowsAppSDKSelfContained=false` 也不再复制
  Windows App SDK 运行时：WinUI 的 DLL、`.winmd`、`.pri` 与多语言资源由系统的 Windows App
  Runtime 2.7 提供。发布目录只保留主程序、应用资源、许可、AOT 运行需要的几个原生依赖以及连接
  已安装运行时的 bootstrap DLL。
- Native AOT 由 ILC 生成单个原生主程序（约 9.2 MB），不携带 CoreCLR／JIT 与托管 BCL；
  发布目录共约 11.0 MB（10 个文件，其中 `GoldSrcModelThumbnailProvider64.dll` 约 352 KB），ZIP 约 4.3 MB。
- `PublishReadyToRun=true` 与原生 AOT 同时声明，但该产物不含 CoreCLR，R2R 无法再为它
  预编译托管代码；实际冷启动收益来自 Native AOT 与裁剪。

## 测试模型

测试与手工验收需要的模型不入版本控制，请自行放到 `tests/test-models/`：

- `tests/test-models/player.mdl`：单元测试必需，缺失时测试抛 `FileNotFoundException`
- 其它 `.mdl`（如 `hgrunt.mdl`、`v_fishrod.mdl`）供手工与自动化冒烟使用

## 参考

本项目参考了 [HalfLifeAssetManager](https://github.com/SamVanheer/HalfLifeAssetManager)。
MDL 数据按 IDST v10 格式规范自行解析与写回，不包含 Valve 或第三方受限代码。

## 许可

MIT License，见 `LICENSE`。

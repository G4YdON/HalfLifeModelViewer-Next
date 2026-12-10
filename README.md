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
  `<name>01.mdl` 序列组，大小写不敏感，加载问题列在诊断里。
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
- Visual Studio 2022 17.10+（可选，命令行构建不需要）

## 构建、测试与运行

```powershell
dotnet build .\HalfLifeModelViewer-Next.slnx -c Debug -p:Platform=x64
dotnet test  .\HalfLifeModelViewer-Next.slnx -c Debug -p:Platform=x64
dotnet run   --project .\src\HalfLifeModelViewer.GUI\HalfLifeModelViewer.GUI.csproj -c Debug -p:Platform=x64
```

也可以直接用 `build/build.ps1`。构建开启了 `TreatWarningsAsErrors`，任何警告都会失败。

`HalfLifeModelViewer.Core` 负责 MDL 解析、动画、编辑命令与写回，`HalfLifeModelViewer.Rendering`
负责 D3D11 渲染、相机与纹理，`HalfLifeModelViewer.GUI` 是 WinUI 3 应用。
`docs/EXECUTION_PLAN.md` 记录了当前实现、接口契约、剩余工作与决策，改动前应先读一遍。

## 发布

两种形态，按目标机是否愿意预装运行时选：

```powershell
# 自包含（默认）：带 .NET 10 与 Windows App SDK 运行时，目标机什么都不用装，约 174 MB
powershell -ExecutionPolicy Bypass -File .\build\publish-portable.ps1

# 精简版（不带运行时）：约 40 MB，目标机需预装 .NET 10 Desktop Runtime 与 Windows App Runtime 2.7
powershell -ExecutionPolicy Bypass -File .\build\publish-portable.ps1 -Mode FrameworkDependent

# 额外生成 .7z（LZMA2，体积约为 ZIP 的 55–60%，需要本机装 7-Zip）
powershell -ExecutionPolicy Bypass -File .\build\publish-portable.ps1 -Mode FrameworkDependent -SevenZip

# MSI 固定用自包含发布，先发布再打包
powershell -ExecutionPolicy Bypass -File .\build\build-msi.ps1
```

精简版要求目标机预装 [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)与 [Windows App Runtime 2.7](https://learn.microsoft.com/windows/apps/windows-app-sdk/downloads)（运行 `WindowsAppRuntimeInstall-x64.exe`）；自包含版两者都不需要。

产物在 `artifacts/`（已忽略）：

| 形态 | 发布目录 | 压缩包 |
|---|---|---|
| 自包含 | `artifacts/app-win-x64/` | `HalfLifeModelViewer-Next-<version>-win-x64-portable.zip`（`.7z` 可选） |
| 精简版 | `artifacts/app-win-x64-lite/` | `HalfLifeModelViewer-Next-<version>-win-x64-lite.zip`（`.7z` 可选） |
| MSI | — | `HalfLifeModelViewer-Next-<version>-x64.msi` |

MSI 用 `installer/HalfLifeModelViewer.wxs`（WiX v4 架构，WiX 5 构建）安装到
`%LOCALAPPDATA%\Programs\HalfLifeModelViewer-Next`，每用户安装、不需要管理员权限，
带开始菜单快捷方式和卸载项。构建前需要 `dotnet tool install --global wix --version 5.*`。

安装包和 exe 都没有代码签名，Windows 会提示「未知发布者」，SmartScreen 也可能拦一次。
所以默认发 Portable ZIP：解压即用，升级就是覆盖目录；MSI 留给需要开始菜单入口和卸载项的场景。

### 为什么精简版里没有那一堆 `xx-XX` 文件夹

自包含发布把 Windows App SDK 的 WinUI 3 运行时整套带在目录里，其中包含 87 种语言的
`Microsoft.ui.xaml.dll.mui` / `Microsoft.UI.Xaml.Phone.dll.mui`（合计约 3.8 MB）。这些是
WinUI 控件自身的翻译资源，不是本应用的界面文本（后者在 `HalfLifeModelViewer-Next.pri`
与 `Strings/` 里）。精简版不打包 Windows App SDK，语言资源由系统里的 Windows App Runtime
提供，所以目录里不会出现。自包含版保留全套，删掉非中英文只省约 3 MB，不值得冒漏翻译的风险。

### 体积构成与取舍

- `Microsoft.WindowsAppSDK` 元包会连带 AI/ML（onnxruntime 24 MB + DirectML 19 MB 等）、
  Search、Widgets，本应用一个都不用；工程已改为按组件包引用，省约 53 MB。
- `PublishReadyToRun` 对启动时间没有可测收益（553 ms 对 567 ms），却让
  `Microsoft.Windows.SDK.NET.dll` 从 25 MB 涨到 57 MB，因此关闭。
- 裁剪（`PublishTrimmed`）能把自包含版压到 86 MB，但 Vortice/COM 互操作被裁掉后
  Direct3D 初始化直接失败，WinUI 也不支持裁剪，不可用。

### 启动耗时

启动路径按「首帧之前只做必须做的事」整理过：能推迟到第一帧之后的界面工作都推迟了
（工具栏提示、复制与语言按钮文案、标题栏图标、Mica 背景、系统绘制按钮的颜色、单实例管道订阅），
`TabView` 改为打开第一个标签时才创建，`settings.json` 一个进程只读一次。

Release 自包含版实测（Lenovo 82TF / RTX 3060 + 虚拟显示适配器，交替各 7 次取中位数）：

| 场景 | 窗口出现 | 内容就绪 |
|---|---|---|
| 空启动（优化前） | 374 ms | 466 ms |
| 空启动（优化后） | 358 ms | 451 ms |
| 带模型启动（优化前） | 482 ms | 853 ms |
| 带模型启动（优化后） | 469 ms | 853 ms |

剩下的大头是 Windows App SDK 自己的固定开销：CLR 与 WinRT 初始化约 56 ms、
`Application.Start` 到 `App` 构造约 55 ms、激活回调到主窗口构造约 53 ms、
`Window` 基类建 HWND 约 22 ms、`Activate` 约 22 ms、首次布局约 70 ms。
自绘标题栏（`ExtendsContentIntoTitleBar`）单步约 47 ms，是这套标题栏设计必须付的代价；
带模型时的 D3D 建设备约 40 ms、建渲染器与编译着色器约 45 ms 发生在首帧之后，不影响窗口出现。

测量方式（必须用发布产物，Debug 的代码生成不可比）：

```powershell
dotnet publish .\src\HalfLifeModelViewer.GUI\HalfLifeModelViewer.GUI.csproj -c Release -r win-x64 `
  --self-contained true -p:WindowsAppSDKSelfContained=true -p:Platform=x64 -o .\artifacts\startup\cur

pwsh -File .\bench\startup\measure-startup.ps1 -Exe .\artifacts\startup\cur\HalfLifeModelViewer-Next.exe -Runs 11
pwsh -File .\bench\startup\measure-startup.ps1 -Exe .\artifacts\startup\cur\HalfLifeModelViewer-Next.exe -Runs 11 -File .\test-models\player.mdl
```

脚本用「主窗口句柄出现」判窗口出现，用探针的 `first-frame`（空启动）或
`scene-first-render`（带模型）判内容就绪，并打印每个阶段的中位数，定位是哪一段变慢。
细节见 `bench/startup/README.md`。


## 测试模型

测试与手工验收需要的模型不入版本控制，请自行放到 `test-models/`：

- `test-models/player.mdl`：单元测试必需，缺失时测试抛 `FileNotFoundException`
- 其它 `.mdl`（如 `hgrunt.mdl`）供手工与自动化冒烟使用

## 参考

本项目参考了 [HalfLifeAssetManager](https://github.com/SamVanheer/HalfLifeAssetManager)。
MDL 数据按 IDST v10 格式规范自行解析与写回，不包含 Valve 或第三方受限代码。

## 许可

MIT License，见 `LICENSE`。

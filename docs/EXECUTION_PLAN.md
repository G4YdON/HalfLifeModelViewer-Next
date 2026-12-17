# HalfLifeModelViewer-Next 执行文档

> 版本 v3.31 · 2026-12-05 · 基线提交 `9b0f3ba`，最新提交 `6f45b24`（三维点选与高亮）；WP10/WP11 已取消，WP12 只保留点选；模型编辑（WP8）优先级最低（见 §1.5）；Transformation 已实现绝对整体变换，Mirror 移到 Model Display；GUI 源码工程改名为 `HalfLifeModelViewer.GUI`，最终产物名保持 `HalfLifeModelViewer-Next`
> 适用格式：GoldSrc StudioModel（IDST v10）
> 适用游戏：Half-Life、Counter-Strike 1.6、Sven Co-op
> 本文档记录当前实现、剩余工作、接口契约与交接规则。

**重要**

1. 测试通过“仓库根目录存在 `Directory.Build.props`、`test-models/player.mdl`”定位测试数据，不再依赖 `docs/`。
2. `docs/` 与 `test-models/`（测试模型 `player.mdl` 等）默认不跟踪，也不写入 `.gitignore`（见 D13）：它们始终以未跟踪状态留在工作区，新克隆需要自行把 `player.mdl` 放进 `test-models/`，否则测试无法运行。
3. 早期参考实现目录已从工作区移除，且从未纳入版本控制。后续开发只以本仓库代码为准。

---

## 1. 当前状态

### 1.1 总览

| 项 | 状态 |
|---|---|
| 构建 | Debug / x64 通过，0 警告、0 错误 |
| 提交 | 71 个，最新 `6f45b24`（2026-12-01） |
| 工程 | WinUI 3 非打包应用 + Core + Rendering + 2 个测试工程 |
| 平台 | Windows 10 1809+，x64 |
| 版本 | 0.2.0 |
| 可运行 | 可打开 `.mdl`、多标签、播放动画、查看 13 个信息页、截图；相机支持轨道/自由/第一人称与透视/正交；三维视图可点选骨骼、控制器、附件与碰撞盒 |
| 编辑 | 撤销基础已接入。可修改并撤销：Textures 页的纹理标志与名称，Sequences 页的事件（增删、帧号、事件编号、选项），Hitboxes 页的 Hitgroup（Ctrl+Z / Ctrl+Y），以及 Transformation 页的绝对整体变换（旋转/缩放/位移）；修改可用 Save / Ctrl+S 写回 `.mdl`。模型数据、序列本身的数值、骨骼、控制器、附件、碰撞盒的骨骼与包围盒、纹理内容仍不可修改（编辑方向优先级最低，见 §1.5） |
| 发布 | 自包含与精简版 Portable 目录/ZIP、MSI 都能产出；MSI 已做安装-启动-卸载回归；按 2026-12-01 决定不再做干净机验收，分发以 Portable 为主 |

### 1.2 已实现功能

| 类别 | 已实现 |
|---|---|
| 打开 | 文件选择器、拖放、命令行参数、一次打开多个文件、Ctrl+O；从资源管理器打开时默认转到已运行实例的新标签页（单实例，见 §5.8） |
| 解析 | IDST v10 主文件、同目录 `<name>T.mdl`（主文件 `numtextures == 0` 或纹理表偏移为 0 时自动加载，缺失则白模）、同目录 `<name>01.mdl` 序列组、大小写不敏感查找、诊断列表 |
| 多标签 | 每标签独立文档、相机、序列、帧、渲染设置；切换标签暂停渲染但保留 GPU 资源；关闭标签释放资源 |
| 三维 | D3D11 FL11_0、SwapChainPanel、MSAA 1/2/4/8、DPI 缩放、WARP 回退、设备失效提示 |
| 相机 | 轨道 / 自由 / 第一人称三种相机；透视与正交投影；FOV 可调；左键旋转（轨道为绕中心，自由/第一称为转头）、右键平移、滚轮缩放（自由相机为前后移动）；加载时自动取景、重置相机、第一人称对准模型视点 |
| 渲染模式 | 纹理、平滑、平面、线框、线框叠加、不透明度、背面剔除 |
| 材质 | 索引色 + 调色板、遮罩透明（索引 255）、加法混合、铬面球面映射、FlatShade 标志 |
| 光照 | 方向光 + 环境光 + 阴影（投影、不透明度、防 Z 冲突） |
| 动画 | 播放/暂停、逐帧、滑块、循环、FPS 显示、骨骼姿态；支持 2/4/9 向混合、骨骼控制器、嘴部控制器 |
| 场景辅助 | 坐标轴、骨骼、附件、视点、碰撞盒、包围盒、裁剪盒、法线、玩家碰撞盒、准星、参考线、越界区域、地面、镜像 X/Y/Z |
| 信息页 | Cameras、Scene、Model Display、Lighting、Sequences、Body Parts、Textures、Model Data、Bones、Bone Controllers、Attachments、Hitboxes、Transformation |
| 视图状态 | 身体部件/子模型切换、皮肤切换、渲染开关、场景开关、光照开关（方向用水平/垂直角度调整，光色可调）、镜像开关；Structure 页的骨骼/控制器/附件/碰撞盒可显示全部或单独选中，选中项在三维视图高亮；切换信息页后选择与高亮都保留，多类可同时高亮；左键单击三维视图可直接点选这些条目（拖动为旋转视角，不触发点选），点到空白处清空选中 |
| 编辑 | 纹理标志与名称、序列事件（增删、帧号、事件编号、选项）、碰撞盒 Hitgroup 可编辑并撤销；Save / Ctrl+S 就地写回 `.mdl`（纹理在外部 `T.mdl` 时写那个文件；事件表增删时追加到文件末尾）；关闭窗口时有未保存的模型会先弹 Save All / Don't Save / Cancel |
| 界面 | Mica 背景；自定义标题栏（系统绘制窗口按钮）；标题栏主题按钮支持跟随系统 / 浅色 / 深色，切换为即时生效 |
| 设置 | 抗锯齿、帧率上限、三维视图左上角统计信息开关、启动默认背景色、界面主题（跟随系统 / 浅色 / 深色）、从资源管理器打开时复用已运行实例还是另开实例；`settings.json` 与程序同目录；保存失败在状态栏提示 |
| 截图 | F10 或按钮，保存为 BMP，文件名带时间戳，位置在模型同目录 |
| 打包 | `build/build.ps1`、`build/publish-portable.ps1`、`build/build-installer.ps1`；AOT Portable 发布目录与 ZIP；`installer/HalfLifeModelViewer.iss`（Inno Setup 6.7.3，`WizardStyle=modern dynamic hidebevels` 标准现代向导，每用户安装、可改安装路径，可选桌面快捷方式与 `.mdl` 默认关联，支持覆盖升级/卸载，开始菜单快捷方式、图标、随包 LICENSE） |
| 测试 | Core 197 项、Rendering 87 项，共 284 项，全部通过 |

### 1.3 未实现或未完成

| 类别 | 缺口 |
|---|---|
| 编辑 | 模型数据、序列本身的数值（FPS、循环、活动、权重、移动向量、包围盒）、骨骼、控制器、附件、碰撞盒的骨骼与包围盒、纹理内容（导入、UV 重算）、法线翻转均不可修改。保存只写纹理名称/标志、序列事件、碰撞盒与整体变换改到的数据（顶点、骨骼、碰撞盒包围盒、序列包围盒、视点、附件原点），其余字段只读。整个编辑方向（WP8.2–8.7）优先级最低 |
| 撤销 | 命令栈、快捷键与修改标记已接入，纹理标志与名称的修改可撤销；拖动合并未实现 |
| 相机 | 没有键盘飞行（WASD）与相机预设保存；第一人称视点退化为头部骨骼时视野被模型包住。键盘飞行与 F11 全屏已按 2026-12-01 决定取消 |
| 纹理 | 没有导入、导出、UV 导出；重映射文件名解析未实现；FullBright/Alpha 标志未参与绘制。Textures 页有倍率、UV 线框、标志编辑、玩家颜色；贴图画在三维视图上的贴图视图里（打开 Textures 页时模型隐藏） |
| 场景 | 背景图 API 存在但没有 UI；地面使用程序生成纹理，不能选择贴图；光照颜色/方向只读。背景图 UI 与光照编辑已按 2026-12-01 决定取消 |
| 时间轴 | 没有播放倍率、混合/控制器滑块、事件跳转；没有 ±5 帧按钮（已移除） |
| 全屏 | 没有 F11 全屏（按 2026-12-01 决定取消） |
| 文件 | 没有最近文件、会话恢复、关闭全部；程序自身不写注册表，`.mdl` 关联只由安装程序的可选任务在用户勾选时写入 HKCU（Q7）；同一模型重复打开会得到多个标签 |
| 设置 | 没有光照默认值、鼠标灵敏度、纹理过滤、VSync 开关、窗口位置、最近文件 |
| Portable | `--portable` 已解析但没有使用；设置始终写到 exe 目录 |
| 安装程序 | Inno Setup 6.7.3（2026-12-17 取代旧 WiX MSI），`WizardStyle=modern dynamic hidebevels` 自动跟随系统浅色/深色；每用户安装（Q3），可自定义安装路径，附加任务可选桌面快捷方式与 `.mdl` 默认关联（Q7）；未签名，分发以 Portable 为主；干净机验收按决定取消 |
| 本地化 | 界面文本全部为英文 |
| 测试 | 没有 GPU/UI 自动化测试（按 2026-12-01 决定不再补）；测试模型 `test-models/player.mdl` 未纳入版本控制 |

### 1.4 当前构建与测试

```powershell
dotnet build .\HalfLifeModelViewer-Next.slnx -c Debug -p:Platform=x64
dotnet test  .\HalfLifeModelViewer-Next.slnx -c Debug -p:Platform=x64
```

- 构建：通过，0 警告。
- 测试：Core 197/197 通过；Rendering 87/87 通过（共 284 项）。
- 构建 SDK：`dotnet --version` 为 `10.0.402`，项目目标框架为 `net10.0`。

### 1.5 优先级（2026-12-01 调整）

2026-12-01 项目负责人缩小范围：WP10 与 WP11 不再做；WP12 只保留三维点选/高亮，键盘飞行、F11 全屏、背景图与光照编辑一并取消。模型编辑（WP8.2–8.7）仍优先级**最低**。

| 顺序 | 方向 | WP |
|---|---|---|
| 1 | 设置与文件服务：最近文件、窗口状态、`--portable` | WP9 |
| 2 | 内存内编辑 | WP8.2–8.7 |

- 理由：发布与查看体验已经够用（Portable 为主分发，见 §10.5；三维点选已补齐交互），剩下的是设置细节与编辑能力。
- 取消项只从排期移除，不删代码：安装工程与现有测试继续保留；干净机验收、GPU/UI 自动化测试、`docs/TEST_CHECKLIST.md` 不再补。
- 优先级只影响排期，不改变 §2 已确认的产品决策，也不缩小 §2.1 的“不包含”范围。
- 调整前 WP8.2/8.3 曾实现（v2.8），已于 2026-11-30 回退到基线，见 §16 v2.9。

---

## 2. 已确认的产品决策

| 编号 | 决策 | 结论 |
|---|---|---|
| D1 | 修改能力 | 允许写回 `.mdl`：编辑后由 Save（Ctrl+S）写回原文件；只写回可编辑字段（纹理名称/标志、序列事件），按原布局就地补丁（§5.9） |
| D2 | 资源查找 | 只按模型所在目录查找，不读取 PAK、不扫描游戏目录 |
| D14 | 保存方式 | 就地补丁写回，不重新序列化整个文件；事件增删时只把该序列的事件表追加到文件末尾并更新序列头偏移与文件头长度；不做「另存为」 |
| D15 | 分发形态 | 双变体：自包含版（默认，免装运行时）与精简版（`-Mode FrameworkDependent`，要求 .NET 10 Desktop Runtime + Windows App Runtime 2.7）；MSI 固定用自包含版 |
| D3 | 文档模型 | 多模型标签页 |
| D4 | 打包 | MSI + Portable ZIP，不使用 MSIX |
| D5 | 界面 | WinUI 3 原生控件 |
| D6 | 三维 | `SwapChainPanel` + Direct3D 11 |
| D7 | 格式 | 只支持 IDST v10 |
| D8 | 界面语言 | 英文（`5baa372`） |
| D9 | 设置位置 | 当前固定为 exe 同目录 `settings.json` |
| D10 | 架构 | 只发布 x64 |
| D11 | MSIX 工具 | `EnableMsixTooling=true` 保留，用于 Windows App SDK 2.7 的 PRI 生成；`WindowsPackageType=None`，不生成 MSIX |
| D12 | 参考代码 | 不复制第三方或 Valve 的受限代码，只按格式规范重新实现 |
| D13 | 版本控制范围 | `docs/` 与 `test-models/`（`player.mdl` 及手动放入的其它 `.mdl`，例如 `hgrunt.mdl`、`v_fishrod.mdl`）默认不跟踪，也不写入 `.gitignore`；保持未跟踪，避免变成隐藏规则 |

### 2.1 不包含

- 保存、另存为、任何模型序列化
- Source 1/2、Quake 1、Xash 专用数据、Nexon 专用数据
- PAK、游戏配置、Steam 扫描
- QC 编译、反编译、插件、脚本、网络
- 第三方停靠面板框架

---

## 3. 技术栈与版本

| 项 | 版本 / 说明 |
|---|---|
| .NET | `net10.0`（Core / Rendering / Tests）；App 为 `net10.0-windows10.0.19041.0` |
| Windows App SDK | 2.7.0 |
| WinUI | 3（非打包，`WindowsPackageType=None`） |
| D3D | Direct3D 11 Feature Level 11_0，HLSL |
| Vortice | `Vortice.Direct3D11` / `Vortice.DXGI` / `Vortice.D3DCompiler` 3.8.3 |
| MVVM | CommunityToolkit.Mvvm 8.4.2 |
| 控件补充 | CommunityToolkit.WinUI.Controls.SettingsControls / Sizers 8.2.251219 |
| 图像解码 | StbImageSharp 2.30.16（已固定版本，尚未使用，预留给纹理导入） |
| 测试 | xUnit 2.9.3、xunit.runner.visualstudio 3.1.5、Microsoft.NET.Test.Sdk 17.14.2 |
| 版本 | 0.2.0（`Directory.Build.props`） |
| 包版本管理 | `Directory.Packages.props` 集中管理，`NuGet.config` 只用 nuget.org |

---

## 4. 仓库结构

```
E:\HalfLifeModelViewer-Next\
├─ HalfLifeModelViewer-Next.slnx          # 根解决方案，x64；所有工程都在 src/ 与 tests/ 下
├─ Directory.Build.props                  # 语言、可空、警告即错误、版本
├─ Directory.Packages.props               # 集中包版本
├─ NuGet.config
├─ README.md                              # 环境、目录、构建/测试/运行、可编辑范围
├─ .gitignore                             # VisualStudio（C#/.NET）模板 + 本项目说明
├─ docs\
│  └─ EXECUTION_PLAN.md                   # 本文件
├─ test-models\                           # 测试模型，未跟踪
│  ├─ player.mdl                          # 单元测试必需
│  └─ *.mdl                               # 手工与自动化冒烟用的副本（v_fishrod、hgrunt 等）
├─ build\
│  ├─ build.ps1                           # 构建解决方案
│  ├─ publish-portable.ps1                # 发布（自包含 / 精简版，可选 .7z）
│  └─ build-installer.ps1                 # 先发布再打 Inno Setup 安装程序
├─ installer\
│  ├─ HalfLifeModelViewer.iss              # Inno Setup 6.7 安装工程（modern 向导、任务、关联注册表）
│  ├─ Languages\ChineseSimplified.isl      # 简体中文向导翻译（来自 LLT / Inno 社区翻译）

├─ src\
│  ├─ HalfLifeModelViewer.GUI\            # WinUI App（exe 名 HalfLifeModelViewer-Next）
│  │  ├─ App.xaml(.cs)
│  │  ├─ MainWindow.xaml(.cs)
│  │  ├─ Controls\
│  │  │  ├─ SceneView.*            # SwapChainPanel 宿主
│  │  │  ├─ DocumentView.*         # 每标签内容
│  │  │  ├─ SettingsView.*
│  │  │  └─ Inspectors\            # 13 个信息页
│  │  ├─ Models\DocumentTab.cs
│  │  └─ Services\                 # 图形、设置、命令行
│  ├─ HalfLifeModelViewer.Core\
│  │  ├─ Mdl\          # 格式读取、文档模型、诊断、写回
│  │  ├─ Animation\    # 骨骼求值
│  │  ├─ Editing\      # 编辑命令接口与撤销栈
│  │  └─ Textures\     # 索引色转换
│  └─ HalfLifeModelViewer.Rendering\
│     ├─ Device\       # 设备、交换链、状态、纹理工厂
│     ├─ Scene\        # 模型渲染、辅助对象、相机、设置
│     └─ Shaders\      # Model.hlsl、Helper.hlsl、Color.hlsl
└─ tests\
   ├─ HalfLifeModelViewer.Core.Tests\
   └─ HalfLifeModelViewer.Rendering.Tests\
```

### 4.1 文件归属

| 区域 | 归属 |
|---|---|
| `Core/Mdl/**` | 解析与数据模型；编辑命令新增到 `Core/Editing/**` |
| `Core/Animation/**` | 动画求值 |
| `Core/Textures/**` | 索引色转换；导入/重映射扩展也放这里 |
| `Rendering/Device/**` | 设备与交换链 |
| `Rendering/Scene/**` | 模型、辅助对象、相机、渲染设置 |
| `Rendering/Shaders/**` | HLSL |
| App `Controls/SceneView.*` | 视图宿主、相机交互、渲染循环 |
| App `Controls/Inspectors/**` | 信息页与编辑页 |
| App `Services/**` | 设置、命令行、图形服务 |
| `build/**`、`installer/**` | 发布与安装 |

---

## 5. 架构与关键约定

### 5.1 分层

```
App（WinUI 3）
  MainWindow / TabView / NavigationView / 13 个 Inspector 页
  DocumentView（每标签）→ SceneView（SwapChainPanel + 渲染循环）
        │
        ├─ Core：StudioModelDocument / Loader / BoneAnimator / TextureConverter
        └─ Rendering：GraphicsDevice / SwapChainTarget / SceneRenderer / SceneHelperRenderer
```

- App 引用 Core 与 Rendering。
- Core 不引用 WinUI、Vortice、Windows App SDK。
- Rendering 不引用 WinUI；`SwapChainPanel` 的绑定在 App 层通过 COM 接口完成。
- Core 与 Rendering 之间只使用 `System.Numerics` 类型。

### 5.2 设备与标签生命周期

- 一个进程一个 `GraphicsDevice`，由 `GraphicsService.Current` 持有，所有标签共享。
- 每个标签一个 `SwapChainPanel`、一个 `SwapChainTarget`、一个 `SceneRenderer`、一个 `SceneHelperRenderer`。
- 所有 D3D 调用在 UI 线程执行。
- 标签切走：`SceneView` 取消订阅 `CompositionTarget.Rendering`，保留交换链与最后一帧。
- 标签切回：重新订阅并立即补一帧。
- 标签关闭：解绑 `ISwapChainPanelNative`，依次释放渲染器、辅助渲染器、交换链。
- 最小化或尺寸为 0 时跳过绘制。

### 5.3 坐标与矩阵

- 场景全程使用 GoldSrc 坐标系：X 向前、Y 向左、Z 向上，右手系；渲染管线中不做坐标转换。
- 视图与投影使用 `System.Numerics` 右手系矩阵（`CreateLookAt`、`CreatePerspectiveFieldOfView`），深度范围仍为 0–1。
- GoldSrc 正面在视点中为逆时针，D3D 默认以顺时针为正面；`TriangleDecoder` 已反转绕序。
- 相机：偏航 0 位于 +X（模型正前方），向 +Y 增大；俯仰为正表示相机在轨道中心上方；地面为 Z=0 平面。
- 蒙皮在 GoldSrc 坐标系完成，直接写入顶点缓冲。
- `Matrix4x4` 为行主序；写入 HLSL 常量缓冲前统一 `Transpose`。
- UV 在 `TriangleDecoder` 中保持纹素坐标，`SceneRenderer.CreateBatch/SkinBatch` 除以纹理宽高归一化。

### 5.4 渲染顺序

1. 清屏（背景色）。
2. 背景图（若设置）。
3. 地面。
4. 模型不透明批次。
5. 模型遮罩批次。
6. 模型加法批次（只读深度）。
7. 线框叠加（可选）。
8. 投影阴影。
9. 辅助对象（骨骼、碰撞盒、坐标轴等）。
10. 准星与参考线。

### 5.5 数据流

```
打开：路径 → StudioModelLoader.Load → LoadResult → DocumentTab
      → DocumentView.Load → SceneView.LoadDocument → SceneRenderer/SceneHelperRenderer

每帧：CompositionTarget.Rendering → AdvancePlayback
      → BoneAnimator.Evaluate → SceneRenderer.SetPose
      → SceneRenderer.Draw + SceneHelperRenderer → Present
```

### 5.6 设置的当前行为

- `SettingsService.FilePath` 固定为 `AppContext.BaseDirectory\settings.json`。
- 读取失败回退默认值；写入失败由状态栏提示。
- `--portable` 已解析到 `CommandLineOptions.IsPortable`，但当前没有任何代码读取该值。
- 设置页修改后立即应用到所有已打开标签；`OK` 保存并关闭，`Apply` 保存不关闭，`Cancel` 关闭。
- `Theme` 有两处入口，写的是同一个值：设置页 `Appearance → Theme` 下拉框（点 `OK`/`Apply` 保存）与标题栏主题按钮（点击即保存）。`AppSettings.Sanitized` 会把非法值收敛到 `System`。
- 设置标签页底部按钮从左到右依次是 `Cancel`、`OK`、`Apply`，`Apply` 是默认蓝色（`AccentButtonStyle`），`OK` 为普通样式。
- 启动默认背景色在新标签的初始背景中应用：设置页里的这一项名叫 `Background Color`，下面一行标注 “Applies to newly opened tabs.”。`MainWindow.OpenModel` 在 `ApplySettings` 之后调用 `DocumentView.ApplyStartupBackground`；修改该设置不会覆盖已打开标签自己调过的背景色（Scene 页的调色器按标签生效）。
- `OpenInNewInstance`（设置页 `Files → Opening a model from Explorer`）决定从资源管理器打开模型时是复用已运行的窗口（默认，加标签页）还是另开实例；实现见 §5.8。保存后对**下一次**启动生效——每个新进程启动时自己读 `settings.json`，运行中的实例不需要重启。
- 设置页分组顺序：`Appearance`（Theme）、`Rendering`（Anti-aliasing、Frame rate limit）、`Files`（Opening a model from Explorer）、`Scene`（Background Color）。`Files` 放在 `Scene` 之前，因为背景色调色器很高，放到它后面会被挤到折叠线以下。
- `FrameRateLimit` 默认 `120`，`0` 仍表示不额外限帧；设置页按保存的值选中对应挡位，实际呈现不会超过显示器刷新率。

### 5.7 测试定位约定

`TestPaths.FindRepositoryRoot()` 从 `AppContext.BaseDirectory` 向上查找，要求存在：

- `Directory.Build.props`（已纳入版本控制，作为仓库根标记）

因此：

- `docs/` 目录不再参与测试定位，可以移动或删除。
- `test-models/player.mdl` 未跟踪，新克隆仓库没有该文件；此时所有依赖它的测试抛出 `FileNotFoundException`，提示把该文件放进 `test-models/`。
- 是否提交测试模型已定（Q1）：不提交、也不忽略，见 D13。测试模型统一放 `test-models/`：`player.mdl` 供单元测试，其余（例如 `v_fishrod.mdl`、`hgrunt.mdl`）供手工与保存测试，全部不跟踪。

### 5.8 单实例与从资源管理器打开

- 入口点是自己写的 `Program.Main`（`DISABLE_XAML_GENERATED_MAIN`），在 `Application.Start` 之前决定本次启动怎么走；其余初始化仍交给生成的 `XamlGeneratedProgram.XamlGeneratedMain()`（ComWrappers + `Application.Start`）。被转发的进程在创建任何窗口之前就退出，不会闪一下。
- 同一程序目录的第一个进程用命名互斥体 `Local\HalfLifeModelViewer-Next.<目录哈希>` 成为主实例（`SingleInstance.TryBecomePrimary`），并在后台线程监听命名管道 `HalfLifeModelViewer-Next.<目录哈希>`（`PipeOptions.CurrentUserOnly`）。目录哈希让 Portable 副本与安装版各自独立，`Local\` 让每个登录会话各有一个。
- 之后启动的进程把 `.mdl` 的完整路径逐行写进管道后以 0 退出（`TrySendToRunningInstance`，连接最多重试 5 秒）；主实例在界面线程上 `MainWindow.OpenModel` 到新标签页，再 `Activate` + `SetForegroundWindow` 把窗口提到最前（转发的进程先调用 `AllowSetForegroundWindow(ASFW_ANY)` 交出前台权限）。
- 只有设置 `AppSettings.OpenInNewInstance = true` 时跳过转发，每个进程各开自己的窗口；这一项由设置页 `Files → Opening a model from Explorer`（`New tab in the running window` / `New window (separate instance)`）读写，下一次启动生效。
- 不带文件参数再次启动（例如从开始菜单）：只激活已有窗口。主实例若在窗口建好之前收到路径，先排进 `SingleInstance` 的待处理队列，`MainWindow` 构造时取走。
- 因此把程序设为 `.mdl` 的默认打开方式（资源管理器「打开方式 → 始终使用此应用」）之后，双击模型会在已开的窗口里加标签页；程序本身不写注册表，默认应用的指定仍由 Windows 的「默认应用」页完成（见 Q7）。

### 5.9 保存（写回 .mdl）

- 入口：`StudioModelWriter.Save(document)`；界面是顶栏 `Save` 按钮与 Ctrl+S，只在当前标签 `IsModified` 为真时可用。
- 方式：**就地补丁**。按原文件布局把固定长度字段覆盖掉，其余字节原样保留——不重新序列化整个文件，因此不会丢未知数据、不会打乱偏移，也不需要重写序列组文件。当前可写字段：纹理名称（64 字节，Windows-1252）与纹理标志（纹理表项 +64 的 int）；序列事件的帧号、事件编号与选项（事件表项 76 字节 = 3 个 int + 64 字节选项）；碰撞盒的 Hitgroup（碰撞盒表项 32 字节，Hitgroup 在 +4）。
- 序列事件表：每条序列的 `numevents` / `eventindex` 指向主文件里的一张事件表（偏移是相对文件开头的绝对值）。事件数量与磁盘一致时原地改写该表；增删事件会改变表的大小，此时把这条序列的新表**追加到文件末尾**（4 字节对齐）、把序列头的偏移与数量指过去，并同步更新文件头 `length`。旧表变成无用字节，不影响其它数据；每次增删只增加事件表大小的字节数（事件 76 字节 × 数量）。
- 事件总在主文件里：序列组文件不存事件，所以事件改动只写主文件；全部事件删光时只把数量改成 0，不追加、不改变文件长度。
- 保存前校验：序列数量、碰撞盒数量与磁盘不一致（文件被别的程序改过）时拒绝保存；两条序列共用同一张事件表且内容不再一致时拒绝保存，避免改一条破坏另一条；事件选项无法用 Windows-1252 表示时整次保存失败，文件保持原状。
- 外部纹理（主文件 `numtextures == 0` 或 `textureindex == 0`，纹理在 `<name>T.mdl` 里）：纹理改动写到那个文件；同一次保存里如果事件也改了，主文件同样会写。找不到外部文件时抛 `MdlSaveException`，此时一个文件都还没写。
- 落盘顺序：先在内存里打完所有补丁（任何校验失败都发生在写盘之前），再写 `T.mdl`、最后写主文件。单个文件用「同目录临时文件 → `File.Replace`」替换，保留原文件属性与 ACL。只读文件会在替换时失败，状态栏提示原因，文件保持原状；不会留下写了一半的模型。
- 保存前重新读盘并校验：IDST、版本 10、声明长度、纹理表位置与数量、序列表位置与数量。数量与内存中的文档不一致（文件被别的程序改过）时拒绝保存，提示重新打开。
- 名称编码：`NameCodec.TryEncode` 按 Windows-1252 写进定长字段；无法表示的字符在 `RenameTextureCommand.IsValidName` 阶段就被拒绝，保存时再兜底检查一次。
- 成功后 `StudioModelDocument.MarkSaved()` 清除修改标记，标签标题的 `*` 与 Save 按钮状态随之刷新；撤销栈不变，之后撤销/重做会重新置位。
- 关窗前会按同一套流程提示未保存的修改（§7.1）；`Save All` 与顶栏 Save 共用 `TrySaveTab`，不会写出与手动保存不同的结果。
- 不实现「另存为」：模型与 `T.mdl`、序列组文件按文件名互相引用，改名另存需要同步处理这些引用（见 §8.2 剩余项）。

---

## 6. 接口契约（当前版本）

### 6.1 Core 文档模型

```csharp
namespace HalfLifeModelViewer.Core.Mdl;

public sealed class StudioModelDocument
{
    public StudioHeader Header { get; }
    public IReadOnlyList<StudioBone> Bones { get; }
    public IReadOnlyList<StudioBoneController> BoneControllers { get; }
    public IReadOnlyList<StudioHitbox> Hitboxes { get; }
    public IReadOnlyList<StudioSequence> Sequences { get; }
    public IReadOnlyList<StudioSequenceGroup> SequenceGroups { get; }
    public IReadOnlyList<StudioBodyPart> BodyParts { get; }
    public IReadOnlyList<StudioTexture> Textures { get; }
    public IReadOnlyList<StudioSkinFamily> SkinFamilies { get; }
    public IReadOnlyList<StudioAttachment> Attachments { get; }
    public IReadOnlyList<StudioTransition> Transitions { get; }
    public ReadOnlyMemory<byte> RawData { get; }
    public string FilePath { get; }
    public bool IsModified { get; internal set; }
    public event EventHandler<ModelChangedEventArgs>? Changed;
}
```

- 集合只读，元素属性可写。
- `IsModified` 与 `RaiseChanged` 是 `internal`，只由 `UndoStack` 调用。App 层必须通过 `DocumentTab.Undo.Execute` 进入文档，不能直接置位。
- `StudioBone.Values/Scales/Controllers` 为可写数组；`StudioTexture.Pixels/Palette` 为 `ReadOnlyMemory<byte>`。
- `StudioSequence` 字段与文件格式一一对应，见 `Core/Mdl/StudioSequence.cs`。

### 6.1.1 编辑与撤销（WP8.1）

```csharp
namespace HalfLifeModelViewer.Core.Editing;

public interface IModelCommand
{
    string Title { get; }                       // 显示名称
    ModelChangeKind ChangeKind { get; }         // 影响的刷新范围
    void Execute(StudioModelDocument document); // 写入新值
    void Undo(StudioModelDocument document);    // 恢复旧值
}

public sealed class UndoStack
{
    public const int DefaultCapacity = 100;
    public bool CanUndo { get; }
    public bool CanRedo { get; }
    public event EventHandler? Changed;         // 执行、撤销、重做、清空之后
    public void Execute(IModelCommand command);
    public bool Undo();
    public bool Redo();
    public void Clear();
}
```

- 一个标签会话一个栈（`DocumentTab.Undo`），容量 100，超出时丢弃最旧的记录。
- `Execute`：命令先写入文档，再入栈并清空重做栈；命令抛出时不入栈，文档保持原值。
- `Execute`、`Undo`、`Redo` 之后都触发 `StudioModelDocument.Changed`（Kind 取自命令），再触发 `UndoStack.Changed`。
- 修改标记：执行过命令后 `IsModified` 为 `true`；保存成功后由 `StudioModelWriter` 清除（`MarkSaved`）；全部撤销后仍为 `true`（不跟踪“与磁盘一致”的精确状态）。
- 界面：`MainWindow` 顶栏 Undo / Redo 按钮，Ctrl+Z / Ctrl+Y；已修改的标签标题带 `*`。
- `DocumentView` 订阅 `Document.Changed`：Kind 含 `Textures` 时调用 `SceneRenderer.ReloadTextures()` 重传全部纹理；含 `Geometry` 或 `Textures` 时再调用 `RebuildGeometry()`；任何 Kind 都回填当前信息页。当前 `SceneView.RefreshDocument` 只处理这两类 Kind；序列事件不影响姿态与离地偏移，所以事件命令用 Kind = Sequences 不触发渲染刷新（v2.8 曾让 Sequences 使姿态缓存失效，随回退移除；将来做序列数值编辑——FPS、包围盒、移动向量——时要补回来）。
- 已有命令（`Core/Editing`）：
  - 纹理：`SetTextureFlagsCommand`（Kind = Textures）、`RenameTextureCommand`（Kind = Metadata）。测试见 `UndoStackTests`、`TextureCommandsTests`。
  - 序列事件：`ChangeSequenceEventCommand`、`AddSequenceEventCommand`、`RemoveSequenceEventCommand`（都是 Kind = Sequences），以及校验工具 `SequenceEventEdit`（`MaxOptionsBytes = 63`、`IsValidOptions`、`IsValidFrame`）。测试见 `SequenceEventCommandsTests`（7 项）、`SequenceEventWriterTests`（8 项）。
  - 碰撞盒：`SetHitboxGroupCommand`（Kind = Metadata，Hitgroup 为非负整数；`IsValidGroup` 校验）。测试见 `HitboxCommandsTests`（3 项）、`HitboxWriterTests`（4 项）。
- 命令与事件集合：`StudioSequence.Events` 是 `IReadOnlyList<StudioSequenceEvent>`，增删命令整体替换列表（撤销时放回原列表引用），不修改别的事件对象；`ChangeSequenceEventCommand` 只写帧号、事件编号与选项，保留事件类型（`Type`）。
- 待实现命令（WP8.2–8.7，优先级最低，见 §1.5）：模型数据（视点、移动包围盒、裁剪盒、模型标志，Kind = Metadata）、序列（FPS、循环、活动、权重、移动向量、包围盒、标志，Kind = Sequences）、骨骼/控制器/附件数值、碰撞盒的骨骼与包围盒、纹理导入、整体变换。实现时按本节的入口约定写 `IModelCommand`；写回统一走 §5.9 的 `StudioModelWriter`，命令本身只改内存。
- 编辑控件（`InspectorPageBase`）：查看类控件是 `AddRow`、`AddCheck`/`CreateCheck`、`AddCombo`/`CreateCombo`、`AddSlider`、`AddButton`。`SequencesPage` 自行构造事件编辑器：事件下拉框 + 添加/删除图标按钮（带 `AutomationProperties` 名称）+ 三个 `NumberBox`/`TextBox` 行。2026-11-30 曾给基类加过 `CreateNumberBox`/`AddNumberRow`、`CreateVectorEditor`/`AddVectorEditor`、`CreateTextRow`、`AddChecks`/`CreateTwoColumnGrid` 等，已随 WP8.2/8.3 一起回退；重做其余编辑项时可参考 `SequencesPage` 的写法。
- 提交语义（事件编辑器）：帧号与事件编号在 `ValueChanged` 时提交（取整后回写控件），选项在回车或失去焦点时提交；无效值（NaN、帧号越界、选项不可编码）退回文档里的值，值未变化不提交。
- 回填方式：`SequencesPage` 只构建一次页面，文档变化时原地回填——事件下拉框只在数量变化时重建条目，正在输入的控件不回填。因此提交后不会丢焦点、滚动位置也不会跳回顶部（与 Textures 页的 `SyncInPlace` 同样的目的）。
- 渲染层每帧直接读取文件头与序列字段（`SceneHelperRenderer.BuildSceneLines`、`SceneView.ApplyPose`），这些命令不需要重建 GPU 资源。
- 玩家颜色是视图状态，不进撤销栈：`SceneView.SetColormap(top, bottom)` → `SceneRenderer.SetColormap` 重传全部纹理。
- 尚未实现：拖动合并为一条记录；单张纹理重传（`SceneRenderer.UpdateTexture` 随导入功能接入）。

### 6.1.2 保存

```csharp
namespace HalfLifeModelViewer.Core.Mdl;

public static class StudioModelWriter
{
    // 就地补丁写回可编辑字段；返回实际写入的文件（主文件，或外部纹理文件）。
    public static IReadOnlyList<string> Save(StudioModelDocument document);
}

public sealed class MdlSaveException : Exception;   // 不可写、文件已变、名称或选项无法编码
```

- 写回的内容：纹理名称与标志（纹理表在主文件里时写主文件，否则写 `<name>T.mdl`）、每条序列的事件表（帧号、事件编号、类型、选项），以及每个碰撞盒的 Hitgroup（原地改写，只在值不同时动字节）。
- 事件表数量不变时原地改写 76 字节的表项；增删时把该序列的整张表追加到文件末尾（4 字节对齐）并更新序列头的 `eventindex`/`numevents` 与文件头 `length`（见 §5.9）。
- 返回值是这次实际写过的文件；没有需要写入的内容时返回空列表。任何校验失败都发生在写盘之前。
- `StudioModelDocument.IsModified` 在保存成功后清零（内部 `MarkSaved`）。
- 名称编解码集中在 `Core/Mdl/NameCodec.cs`（解码 + 编码），资源文件查找集中在 `Core/Mdl/ModelFiles.cs`，加载与保存共用。
- 纹理写入位置：`textureindex + index * 80` 起的名称字段与 `+64` 的标志；常量与加载器一致。

### 6.2 加载

```csharp
public static class StudioModelLoader
{
    public const int ExpectedVersion = 10;
    public static LoadResult Load(string path);
}

public sealed record LoadResult(
    StudioModelDocument Document,
    IReadOnlyList<LoadDiagnostic> Diagnostics);
```

- 主文件 ID 不是 `IDST`、版本不是 10 时抛 `MdlFormatException`。
- 外部纹理/序列组缺失、损坏、截断时记录 `Warning`，模型仍返回。
- 主文件尾部多余数据记录 `Info`。
- 所有偏移与数组长度通过 `MdlBuffer` 做边界检查。

### 6.3 动画

```csharp
public readonly record struct PoseInputs
{
    public int SequenceIndex { get; init; }   // < 0 表示骨骼姿态
    public float Frame { get; init; }
    public byte BlendX { get; init; }
    public byte BlendY { get; init; }
    public byte Controller0 { get; init; }
    public byte Controller1 { get; init; }
    public byte Controller2 { get; init; }
    public byte Controller3 { get; init; }
    public byte Mouth { get; init; }
    public Vector3 Scale { get; init; }
}

public static class BoneAnimator
{
    public static void Evaluate(
        StudioModelDocument document,
        in PoseInputs inputs,
        Span<Matrix4x4> boneMatrices);
}
```

- 支持标准 2 向、4 向、9 向混合。
- 支持控制器 0–3、`RLOOP` 回绕、嘴部控制器。
- 支持 `STUDIO_X/Y/Z` 移动类型清零。
- 当前 UI 只传 `SequenceIndex` 与 `Frame`；控制器与混合值始终为 0，因此依赖控制器的动画不是最终姿态。

### 6.4 纹理

```csharp
public readonly record struct TextureImage(int Width, int Height, byte[] Bgra32);

public static class TextureConverter
{
    public static TextureImage Convert(
        StudioTexture texture,
        int topColor = 0,
        int bottomColor = 0);
}
```

- 索引 255 在 `Masked` 标志下输出透明。
- `topColor` 与 `bottomColor` 都非零且 `bottom > top` 时，在两项之间做线性颜色插值。
- 尚未解析 `remap*_low_mid_high.bmp` 文件名；当前只有“用两个调色板项做渐变”的简化实现。
- 未处理 `FullBright`、`Alpha` 标志。

### 6.5 渲染

```csharp
public sealed class GraphicsDevice : IDisposable
{
    public static GraphicsDevice Create();
    public nint NativeDevice { get; }
    public nint NativeContext { get; }
    public bool IsDeviceLost { get; }
}

public sealed class SwapChainTarget : IDisposable
{
    public static SwapChainTarget Create(
        GraphicsDevice device, int pixelWidth, int pixelHeight, int sampleCount = 4);
    public nint NativeSwapChain { get; }
    public int PixelWidth { get; }
    public int PixelHeight { get; }
    public int SampleCount { get; }
    public bool Vsync { get; set; }
    public void SetCompositionScale(float scaleX, float scaleY);
    public void Resize(int pixelWidth, int pixelHeight);
    public void Clear(Color4 color);
    public bool Present();
    public void SaveBackBuffer(string path);
}

public sealed class SceneRenderer : IDisposable
{
    public SceneRenderer(GraphicsDevice device, StudioModelDocument document);
    public int TriangleCount { get; }
    public void RebuildGeometry();
    public void UpdateTexture(int textureIndex, TextureImage image);
    public void ReloadTextures();                            // 像素或标志变化后重传全部纹理
    public void SetColormap(int topColor, int bottomColor);  // 玩家颜色重映射
    public void SetSkin(int skinIndex);
    public void SetBodyPartSubModel(int bodyPartIndex, int subModelIndex);
    public void SetPose(ReadOnlySpan<Matrix4x4> boneMatrices);
    public void Draw(SwapChainTarget target, in RenderSettings settings, in CameraState camera);
    public bool Render(SwapChainTarget target, in RenderSettings settings, in CameraState camera);
}
```

- `FrameRateLimiter` 用累计时间实现帧率上限：`ShouldRender(now)` 把真实经过时间累加成额度，够 `1/FPS` 才返回 true；按累计额度而不是“距上次绘制是否够一个间隔”判断，避免合成节拍（如 165 Hz）与目标间隔不同频时整帧被丢弃（144 上限退化成 82、30 退化成 27）。上限为 0 时每帧都放行，实际呈现仍受刷新率限制。
- `SceneRenderer` 持有纹理、顶点/索引缓冲与批次；`RebuildGeometry` 用于结构变化。
- `SceneHelperRenderer` 提供 `DrawBackground`（没有设置背景图时直接返回）、`DrawGround`、`DrawOverlays`、`SetPose`、`SetBodyPartSubModel`、`SetBackgroundImage`。
- `CameraState` 支持 Orbit / Free / FirstPerson 与 Perspective / Orthographic，三种相机都已接入 UI。轨道相机的偏航/俯仰描述“相机相对中心的方位”，自由与第一人称的同一个角度描述“视线方向”，两者相差 180°；`SetKind` 切换时自动换算偏航与俯仰，保证画面不跳变。距离同时是正交投影的参考尺寸，自由相机在正交下用滚轮改距离、在透视下用滚轮沿视线前后移动。
- `RenderSettings` 包含渲染模式、透明度、剔除、显示开关、镜像、光照、地面、阴影、参考线宽高比；`CreateDefault()` 提供默认值，其中坐标轴默认关闭、地面默认开启。背景只有颜色（`Background`），没有背景图开关：`SetBackgroundImage` 没设置图片时 `DrawBackground` 直接返回。
- 光照只存单位方向 `LightDirection` 与 `LightColor`/`AmbientColor` 两个 RGB。界面上的“水平 / 垂直”角度由 `LightAngles.FromAngles`/`ToAngles` 双向换算（水平绕 Z 轴、0° 指向 +X；垂直相对水平面，夹在 ±89° 以免光源正在头顶时水平角度失去意义），角度只在界面层出现。
- 结构条目（§7.2 的 Bones / Bone Controllers / Attachments / Hitboxes）用两个字段描述：`ShowBones`/`ShowBoneControllers`/`ShowAttachments`/`ShowHitboxes`（Show All 开关）与 `SelectedBone`/`SelectedBoneController`/`SelectedAttachment`/`SelectedHitbox`（`int?`，`null` 表示未选，即列表下标）。绘制规则：Show All 打开时全部条目用基础色（骨骼橙、控制器紫、附件品红、碰撞盒橙）绘制；有选中项时该条目改用高亮色（青 `0.2,1,1`）并额外画一个更大的十字/中心标记；Show All 关闭时只画选中项。选中项按页独立保存：切换信息页不会清除，`DocumentView.ShowInspector` 只切换页面内容；因此骨骼、控制器、附件、碰撞盒的选中与高亮可以同时存在，切回某一页时下拉框与 Show All 状态原样保留。只有 Model Display 页关掉某一类的显示时，才同时清掉该类的选中。

- 三维点选由 `ScenePicker.Pick` 完成，全部比较都在“模型空间 + 模型偏移”的坐标系里进行（镜像由调用方先施加在射线上）。点状条目（骨骼关节与父骨骼的连线、控制器的骨骼标记、附件原点）要求投影后落在鼠标 6 像素内；碰撞盒把射线换到骨骼空间用 `TryIntersectBox` 求交，再把命中点换回模型空间计算沿射线的距离。所有候选按这个距离比较，最先被碰到的胜出：点在身体上时得到覆盖该处的碰撞盒，露在身体外的附件或骨骼仍点得到；正交投影下同样有效（不用裁剪空间的 w）。`TryProject`、`DistanceToSegment`、`TryIntersectBox` 是公开的纯几何函数，见 `ScenePickerTests`。

### 6.6 App 层

```csharp
public sealed class DocumentTab
{
    public string SourcePath { get; }
    public StudioModelDocument Document { get; }
    public IReadOnlyList<LoadDiagnostic> Diagnostics { get; }
    public string Title { get; }
    public int DiagnosticCount { get; }
    public UndoStack Undo { get; }
    public bool IsModified => Document.IsModified;
}

public sealed partial class SceneView : UserControl
{
    public StudioModelDocument? Document { get; }
    public CameraState Camera { get; }
    public RenderSettings Settings { get; set; }
    public int SequenceIndex { get; set; }   // -1 = Bone Pose
    public float Frame { get; set; }
    public bool IsPlaying { get; set; }
    public float PlaybackSpeed { get; set; }
    public float SequenceFps { get; }
    public int SequenceFrameCount { get; }
    public void LoadDocument(StudioModelDocument document);
    public void RefreshDocument(ModelChangeKind kind);   // 编辑命令后按范围刷新
    public void ApplyDisplaySettings(int sampleCount, int frameRateLimit);
    public void ResetCamera();
    public void SetCamera(CameraState camera);
    public void SetCameraKind(CameraKind kind);              // 切换时保持位置与视线
    public void SetProjection(ProjectionKind projection);
    public void SetFieldOfViewDegrees(double degrees);       // 截断到 10–150 度
    public void SetCameraToEyePosition();                    // 视点第一人称
    public void SetSkin(int skinIndex);
    public void SetBodyPartSubModel(int bodyPartIndex, int subModelIndex);
    public void SetBackgroundImage(TextureImage? image);
    public void SaveScreenshot(string path);
    public void ReleaseResources();
}
```

- 每个 `DocumentView` 持有自己的 `SceneView` 与 13 个页缓存。
- `DocumentView` 负责时间轴、序列下拉框、信息页切换、拖放。
- 信息页通过 `IInspectorPage.Bind(DocumentTab, SceneView)` 获取数据与视图状态。
- `App` 注册了 `Application.UnhandledException`：XAML 回调中的托管异常写入程序目录的 `error.log`（`Services/ErrorLog`），在状态栏提示，并标记 `Handled`，不再让程序直接退出。

### 6.7 设置

```csharp
public sealed record AppSettings
{
    public int SampleCount { get; init; } = 4;                                          // 1/2/4/8
    public int FrameRateLimit { get; init; } = 120;                                     // 0 = 不限
    public string BackgroundColor { get; init; } = SceneColor.DefaultBackgroundHex;     // "#RRGGBB"
    public string Theme { get; init; } = AppTheme.System;                               // System/Light/Dark
    public bool OpenInNewInstance { get; init; }                                        // false = 转发到已运行实例
}

public static class SettingsService
{
    public const string FileName = "settings.json";
    public static string FilePath { get; }         // AppContext.BaseDirectory
    public static AppSettings Load();
    public static void Save(AppSettings settings);
}
```

---

## 7. 界面结构

### 7.1 主窗口

```
行 0：自定义标题栏（图标 + 标题 | 深色模式按钮 | 系统最小化 / 最大化 / 关闭）
行 1：Open | Save | Screenshot | Undo | Redo
行 2：NavigationView（Left，13 个信息页 + Settings/About 页脚）
        Content = TabView（模型标签 + Settings 标签）
行 3：状态栏（临时提示 | 当前文件完整路径，黑色 13 px）
```

- 标题栏是 XAML：`ExtendsContentIntoTitleBar = true` + `SetTitleBar(AppTitleBar)`，整行可拖动。
  右侧内边距 = `AppWindow.TitleBar.RightInset / 光栅化比例`，为系统窗口按钮留出位置。
- 最小化 / 最大化 / 关闭由系统绘制，尺寸、悬停与资源管理器、任务管理器一致；颜色在
  `ApplyThemeColors` 里按主题显式设置（系统按钮不跟随 `RequestedTheme`）。
- 主题按钮与系统窗口按钮同高（32 DIP）并顶端对齐，位于最小化按钮左侧。按“跟随系统 → 浅色 → 深色”循环：
  `Root.RequestedTheme` 依次为 `Default` / `Light` / `Dark`；图标对应显示器（`E7F4`）/ 太阳（`E706`）/ 月亮（`E708`），
  提示文字显示当前模式与下一次切换。`Default` 时跟随 Windows 主题变化（`ActualThemeChanged`）。
- 主题保存到 `settings.json` 的 `Theme`（`System`/`Light`/`Dark`）：标题栏按钮点击后立即保存，设置页 `Appearance → Theme`
  下拉框保存同样的值；启动时按设置应用。设置页打开期间点标题栏按钮，下拉框会同步（`SettingsView.RefreshTheme`）。
- 切换是即时的：不做任何过渡或扩散动画（v3.9/v3.10 曾尝试“从按钮扩散揭幕”，因截图遮罩层在实际窗口上出现画面
  缩放/变形，v3.11 整体移除，`Services/WindowCapture` 一并删除）。
- 状态栏两段文字同色同字号（13 px）：浅色主题黑色，深色主题白色。

- 没有菜单栏；常用命令在顶部按钮与快捷键。
- `NavigationView` 选择页后，对所有模型标签同时切换当前信息页。
- 导航分组：View（Cameras、Scene、Model Display、Lighting）→ Model（**Model Data**、Sequences、Body Parts、Textures）→ Structure（Bones、Bone Controllers、Attachments、Hitboxes）→ Other（Transformation）；页脚是 Settings / About。Model Data 是 Model 分组的第一个，也是启动时的默认页。
- 无标签时显示 `Drop .mdl file to open` 占位区。
- 标签内容：左侧信息面板（默认 300 px，可拖动分隔条 220–640 px）、右侧三维视图、底部时间轴。
- 信息面板字号层级：页面标题 16（InspectorTitle）、分组标题 14（SectionFontSize）、正文/键值行/复选框/下拉框/滑块标签/按钮 13（BodyFontSize）；键值行行高 20，标签列宽 112。字号只在 InspectorPageBase 定义一次，页面里的硬编码字号已全部改为引用常量。
- 底部时间轴：序列下拉框、播放/暂停、上一帧、下一帧、滑块、帧号/FPS 文本。
- 关闭窗口（标题栏 ×、Alt+F4）时先检查所有标签的修改标记：有未保存的模型就取消这次关闭，弹出 `Unsaved changes` 对话框（列出文件名），按钮为 `Save All` / `Don't Save` / `Cancel`。`Save All` 逐个调用与顶栏 Save 相同的保存流程，任一文件保存失败（例如只读）就留在窗口内并在状态栏报错；`Don't Save` 直接退出；`Cancel` 保留窗口与全部内存修改。没有未保存内容时照常关闭，不弹框。关闭单个标签（Ctrl+W / 标签上的 ×）目前不提示。

### 7.2 信息页

| 页 | 可交互内容 | 只读内容 |
|---|---|---|
| Cameras | 相机类型（Orbit / Free / First Person）、投影（Perspective / Orthographic）、Field Of View 滑块（10–150°）、Use Eye Position、Reset Camera | 中心或位置、距离（仅轨道）、Yaw、Pitch（度）、眼睛位置（仅轨道）、操作提示 |
| Scene | 背景色调色板（`ColorPanel`：光谱 + Brightness + 十六进制）、地面显示/平铺、坐标轴、准星、参考线、越界区域、宽高比 | — |
| Model Display | 渲染模式、不透明度、镜像 X/Y/Z、背面剔除、线框叠加、骨骼/骨骼控制器/附件/视点/法线/碰撞盒/包围盒/裁剪盒/玩家碰撞盒（关掉某一类会同时清掉它的单独选中） | — |
| Lighting | 水平/垂直两个滑条（光源方向，不单独显示角度读数）、光色调色板（`ColorPanel`）、阴影开关、阴影不透明度、防 Z 冲突 | 方向向量（实时）、环境色 |
| Model Data | — | 文件、内部名称、Eye Position、Bounding Box Min/Max、Clipping Box Min/Max、11 个模型标志、结构计数、诊断（全部只读；编辑属 WP8.2，优先级最低） |
| Sequences | 当前动画选择；`Events` 分组：事件下拉框（`Event N`）、添加/删除按钮、`Frame` 与 `Id` 数值框、`Options` 文本框（回车或失去焦点提交，63 字节上限）；没有选中动画（Bone Pose）时事件区禁用 | 帧数、时长、FPS、Looping、Activity、Activity Weight、Linear Movement、Bounding Box、Motion Type、Motion Bone、动画组、混合、节点（只读）；事件只显示当前选中条目的可编辑字段，`Type` 不显示也不可改 |
| Body Parts | 子模型选择、皮肤选择 | 部件/子模型统计、皮肤槽位 |
| Textures | 纹理选择、6 个标志复选框、Top/Bottom Color、Texture Scale、UV Map（Show/Overlay/Anti-Alias、Mesh；模型多于 1 个网格时才有 `All`，只有 1 个网格时直接选中它） | 名称（可改，单行文本框）、尺寸、来源、标志、像素/调色板长度、皮肤引用（每项独占一行）。贴图不画在本页：Textures 页打开时三维视图切换为贴图视图（`Controls/TextureView.cs`），切到别的页后恢复模型。页内编辑（标志、名称）由 `Refresh` 走就地回填（`SyncInPlace`）而不是整页重建：复选框实例保活，勾选一个标志时其余标志的动画不会重播，贴图视图的平移与缩放也不被重置；只有纹理数量或皮肤族引用变了才重建 |
| Bones | 顶部 `Show All` 开关、骨骼选择（首项 `None`，其后 `N: 名称`）；选中项在三维视图用青色高亮，切换信息页后保留 | 父骨骼、当前挂接的控制器（可多条，每条一行） |
| Bone Controllers | 顶部 `Show All` 开关、控制器选择；三维视图在控制器驱动的骨骼处画标记，选中项高亮，切换信息页后保留 | 索引、骨骼、轴、用户索引、范围 |
| Attachments | 顶部 `Show All` 开关、附件选择（按 `Attachment N` 编号）；选中项原点与向量高亮，切换信息页后保留 | 索引、类型、骨骼、原点、向量、QC 代码 |
| Hitboxes | 顶部 `Show All` 开关、碰撞盒选择；选中项盒子边线与中心标记高亮，切换信息页后保留；`Hitgroup` 数值框（0 起，提交时取整，撤销可回退） | 骨骼、`Hitgroup Name`（0–7 对应 Generic/Head/Chest/Stomach/Left Arm/Right Arm/Left Leg/Right Leg，其它为 Custom）、最小/最大、QC 代码（随 Hitgroup 实时更新） |
| Transformation | `Rotate` / `Scale` / `Move` 分段选择；旋转（X/Y/Z 度，绕根骨骼中心）、缩放（倍率 + 网格/碰撞盒/动画包围盒/骨骼/视点/附件开关）、位移（根骨骼 X/Y/Z）；`Apply` 提交一条可撤销命令，`Reset Transform` 回到加载状态。数值都是绝对量，始终从加载时的数据重算 | 变换基准说明 |

- 三维视图点选：左键单击（移动不超过 3 像素）会选中鼠标下的碰撞盒、附件、控制器或骨骼，并刷新当前信息页的选中项与详情；点到空白处清空四类选中。拖动超过 3 像素仍是旋转视角，不触发点选；贴图视图（Textures 页）下不点选。

### 7.3 快捷键

| 快捷键 | 动作 |
|---|---|
| Ctrl+O | 打开模型 |
| Ctrl+W | 关闭当前标签 |
| Ctrl+S | 保存当前模型（写回 .mdl） |
| Space | 播放/暂停当前序列 |
| F10 | 截图 |

没有 F11 全屏（按 2026-12-01 决定取消）。

### 7.4 已知界面问题

- 关闭单个标签（Ctrl+W 或标签上的 ×）不会提示未保存的修改，直接丢弃；只有关闭整个窗口才会提示（见 §7.1）。

- Body Parts 页有两个 body part 下拉框：`Part` 只显示统计，`Submodel` 才切换渲染；两者可能不同步。
- 回到 Body Parts 页时，`FillSubModelCombo` 会把第一个 body part 的子模型重置为 0。
- Settings 页的 `OK` 在保存失败时仍会关闭页面，与代码注释“失败时保留当前页”不一致。
- 截图按钮只在当前激活的是模型标签时有效；Settings 标签激活时会提示没有模型。

---

## 8. 工作分解与状态

### 8.1 总表

| WP | 内容 | 状态 | 优先级 | 关键提交 |
|---|---|---|---|---|
| WP0 | 工程结构、非打包、自包含发布、构建脚本 | 已完成 | — | 早期提交 |
| WP1 | MDL v10 解析与数据模型 | 已完成 | — | `681fd26` |
| WP2 | 动画解码与骨骼求值 | 已完成 | — | `edd29e1` |
| WP3 | D3D11 设备、交换链、冒烟场景 | 已完成 | — | `a3c5a98` |
| WP4 | 模型渲染、材质、纹理 | 已完成 | — | `87824f5` |
| WP5 | 场景辅助对象与投影阴影 | 已完成 | — | `b86b08f` |
| WP6 | WinUI 外壳、多标签、时间轴 | 已完成 | — | `929e946` |
| WP7 | 13 个信息页与视图状态控件 | 已完成 | — | `667dbb` 及后续 UI 提交 |
| WP8 | 内存内编辑与撤销 | 部分完成：8.1、纹理标志/名称编辑、序列事件编辑、碰撞盒 Hitgroup；8.2、8.3 与 8.4 的其余字段未开始 | 5（最低） | `0d4b439`（撤销基础）、`4a9d769`（纹理标志与名称编辑）、`7ed37a7`（序列事件）、`b933468`（Hitgroup） |
| WP9 | 设置与文件服务 | 部分完成 | 3 | `b032706` |
| WP10 | MSI 与 Portable 发布 | 已取消（2026-12-01）：工程与安装/卸载回归已完成，干净机验收不再做 | — | `9f55316` |
| WP11 | 测试与验收 | 已取消（2026-12-01）：夹具定位修正已完成，其余验收项不再补 | — | — |
| WP12 | 相机与视图补全 | 已完成：相机类型/透视/正交/FOV/视点第一人称（`8c6e3c6`）与三维点选/高亮（`f0c5caf`）；键盘飞行、全屏、背景图与光照编辑按决定取消 | — | `8c6e3c6`、`f0c5caf` |

优先级含义见 §1.5；同一优先级内按编号从小到大做。

### 8.2 剩余工作明细

#### WP8 内存内编辑与撤销（部分完成，优先级 5，排最后）

已完成：

- 8.1 撤销基础：`Core/Editing/IModelCommand.cs`、`Core/Editing/UndoStack.cs`、`DocumentTab.Undo`、`DocumentView` 订阅 `Document.Changed`、`SceneView.RefreshDocument`、`MainWindow` 撤销/重做按钮与快捷键。接口见 6.1.1，测试见 `UndoStackTests`（7 项）。
- 纹理标志与名称编辑（`4a9d769`）：`SetTextureFlagsCommand`、`RenameTextureCommand`，Textures 页的标志复选框与名称输入框。
- 保存写回：`StudioModelWriter`（就地补丁）、`MdlSaveException`、`StudioModelDocument.MarkSaved`、`NameCodec` 编码、`ModelFiles` 共用资源查找；顶栏 Save 按钮与 Ctrl+S。测试见 `StudioModelWriterTests`（10 项），设计见 §5.9。
- 序列事件编辑（`7ed37a7`）：`SequenceEventCommands.cs`（改/增/删命令 + `SequenceEventEdit` 校验）、`StudioModelWriter` 的事件表写回（原地改写或追加）、Sequences 页的事件下拉框与三个编辑器。测试见 `SequenceEventCommandsTests`（7 项）与 `SequenceEventWriterTests`（8 项）。
- 碰撞盒 Hitgroup 编辑（`b933468`）：`HitboxCommands.cs`（`SetHitboxGroupCommand`，Kind = Metadata，非负整数）、`StudioModelWriter` 的碰撞盒表写回（表项 32 字节，Hitgroup 在 +4）、Hitboxes 页的数值框与 `Hitgroup Name` 提示（文档变化时只回填数值）。测试见 `HitboxCommandsTests`（3 项）与 `HitboxWriterTests`（4 项）。

已回退（2026-11-30 回到基线 `9b0f3ba`，v2.8 记录过的实现现在不在工作区）：

- 8.2 模型数据编辑：`HeaderCommands.cs`、`HeaderCommandsTests.cs`、Model Data 页的数值框与标志复选框。
- 8.3 序列编辑：`SequenceCommands.cs`、`SequenceEventCommands.cs`、`SequenceCommandsTests.cs`、Sequences 页的数值编辑与事件块。（事件部分已于 `7ed37a7` 用新写的 `SequenceEventCommands.cs` 重新实现；序列本身的数值编辑仍未做。）
- 同期还出现过 `Core/Editing/StudioModelWriter.cs` 与其测试：当时 D1 禁止写回，已随回退删除。2026-11-30 按新决策以就地补丁方式重新实现，见 §5.9 与 K23（D1 已改）。
- 回退同时带走了 `InspectorPageBase` 的编辑控件、`SceneView.RefreshDocument` 的 Sequences 分支和 `StudioModelDocument/RawData` 的保存相关改动。

未开始：8.2–8.7（含 8.2、8.3 的重做）；8.3 里未提供编辑的 Motion Type、Motion Bone、混合、节点。

| 子项 | 内容 | 主要文件 | 验收 |
|---|---|---|---|
| 8.1 | `IModelCommand`、`UndoStack`、会话级修改标记、`ModelChangeKind` 通知 | `Core/Editing/**`、`DocumentTab` | 执行/撤销/重做后数据一致 |
| 8.2 | 模型数据：视点、移动包围盒、裁剪盒、模型标志 | `Core/Editing/HeaderCommands.cs`、`ModelDataPage` | 修改后信息页与辅助盒立即更新（2026-11-30 已回退，需重做） |
| 8.3 | 序列：FPS、循环、活动、权重、移动向量、包围盒、事件增删改 | `Core/Editing/SequenceCommands.cs`、`SequenceEventCommands.cs`、`SequencesPage` | 信息页即时更新；播放按新 FPS 与离地偏移进行（2026-11-30 已回退，需重做） |
| 8.4 | 骨骼、控制器、附件、碰撞盒数值编辑 | `Core/Editing/**`、对应信息页 | 每项修改可撤销（碰撞盒 Hitgroup 已完成 `b933468`；骨骼与包围盒的编辑未做） |
| 8.5 | 纹理标志、导入（PNG/BMP/TGA）、UV 重算、色板重映射 | `Core/Textures/**`、`Core/Editing/**`、`TexturesPage` | 导入后纹理与 UV 正确；多皮肤尺寸限制 |
| 8.6 | 整体变换：移动、绕根骨骼旋转、缩放（网格/骨骼/碰撞盒/序列包围盒/视点/附件）、绝对数值与撤销 | `Core/Editing/ModelTransform.cs`、`ModelTransformer.cs`、`ModelGeometrySnapshot.cs`、`TransformModelCommand.cs`、`TransformationPage` | 已完成；变换后渲染与辅助对象一致，重复 Apply 不累积 |
| 8.7 | 编辑 UI：NumberBox/Slider/ToggleSwitch/ComboBox/按钮；重置为加载状态 | `Controls/Inspectors/**` | 保存只写可编辑字段，不整文件重写 |

约束：

- 不做整文件重写：写回只走 §5.9 的就地补丁（`StudioModelWriter`）。
- 纹理导入后只影响内存；关闭标签即丢失（导入功能本身未做，WP8.5）。
- 编辑命令必须通过 Core 的公开入口触发 `Changed`，不能让 App 直接改字段后自行刷新。
- 拖动类编辑合并为一条撤销记录。

#### WP9 设置与文件服务（部分完成）

已完成：

- `settings.json` 读写、默认值回退、保存失败提示。
- 抗锯齿 1/2/4/8、帧率上限。
- 设置立即应用到所有标签。

剩余：

- 决定 `--portable` 的语义：当前设置始终在 exe 目录；如果要支持 `%LOCALAPPDATA%`，需要改 `SettingsService.FilePath` 并保留 `--portable` 覆盖。
- 窗口位置/大小、最近文件、上次打开目录。
- 纹理过滤、VSync、光照默认值、鼠标灵敏度、反转轴。
- 最近文件不存在时清理并提示。
- 设置页保存失败时不要关闭页面（修正 `OK` 行为）。

#### WP10 打包发布（已取消，工程保留）

已完成：

- `build/build.ps1`：构建解决方案。
- `build/publish-portable.ps1`：Release / win-x64 自包含发布、删除 PDB、生成 Portable ZIP。
- `build/build-installer.ps1`：定位 Inno Setup 6 的 ISCC，调用 `publish-portable.ps1` 发布 AOT 应用，再传版本号/发布目录/输出目录编译 `installer/HalfLifeModelViewer.iss` 生成 `artifacts\HalfLifeModelViewer-NextSetup-v<version>.exe`。
- `installer/HalfLifeModelViewer.iss` + `build/build-installer.ps1`（2026-12-17，参考 LenovoLegionToolkit）：Inno Setup 6.7.3，`WizardStyle=modern dynamic hidebevels` 自动跟随系统深浅色；Welcome/License/SelectDir/SelectTasks/Ready/Installing/Finished 标准向导；每用户默认装到 `{userpf}\HalfLifeModelViewer-Next`（`%LOCALAPPDATA%\Programs\HalfLifeModelViewer-Next`，免管理员，安装路径可改）；开始菜单快捷方式始终创建，附加任务默认勾选桌面快捷方式与 `.mdl` 默认关联；写入 HKCU 的 ProgID `HalfLifeModelViewerNext.mdl`、`.mdl`、`OpenWithProgids`、`Applications`、`Capabilities` 与 `RegisteredApplications`，卸载时移除；提供英文与简体中文界面。
- 版本 0.1.0 写入程序集；`app.ico`。
- 本机回归：安装（`msiexec /i /qn`）→ 启动已安装 exe → 卸载（`msiexec /x /qn`）全部通过，见 §10.3。
- Portable 在 `E:\测试 目录 空格\HalfLife 模型 查看器\` 下用中文模型名启动，正常渲染、无 `error.log`。
- Q3 已定（2026-12-01）：安装程序固定每用户安装，默认 `%LOCALAPPDATA%\Programs`（安装目录页可改），不做每机器安装；因未签名，分发以 Portable 为主、安装程序可选（见 §10.5）。

剩余：

- 2026-12-01 决定：不再做干净虚拟机验收，也不做代码签名；分发以 Portable 为主、安装程序为可选（见 §10.5）。
- `.mdl` 默认关联作为安装程序的附加任务提供（Q7）：默认勾选，写入当前用户 HKCU，程序本身不写注册表。

#### WP11 测试与验收（已取消）

已完成：

- Core：加载计数、边界、缺失外部资源、三角形命令、纹理转换、动画全序列扫描、绑定姿态、控制器、缩放、混合。
- Rendering：三角形命令解码、UV 范围、辅助几何。
- QC 串：附件与 Hitbox 按 GoldSrc QC 写法输出（`$attachment 索引 "骨骼名" x y z`、`$hitbox 组号 "骨骼名" min max`）。
- 夹具定位：`TestPaths` 以 `Directory.Build.props` 找仓库根，不再依赖 `docs/`。
- `TruncatedFile_Throws` 断言使用 `StringComparison.OrdinalIgnoreCase`。

剩余：

- 2026-12-01 决定：夹具下载脚本、`docs/TEST_CHECKLIST.md`、GPU 冒烟测试与干净环境验收都不再补；日常门禁只有 `dotnet build` + `dotnet test`，UI 用一次性 UIA 冒烟脚本验证。

#### WP12 相机与视图补全（已完成：相机 + 点选）

已完成（`8c6e3c6`、`f0c5caf`）：

- 相机类型切换：Orbit / Free / FirstPerson，切换时保持位置与视线（`CameraState.SetKind`，跨越轨道相机时换算偏航/俯仰）。
- FOV 编辑（10–150°，Cameras 页滑块）、透视/正交切换。
- 第一人称相机使用模型视点：文件头视点优先，为零时退回头部骨骼，再退回包围盒顶部；朝向 +X。
- Cameras 页：类型与投影下拉框、FOV 滑块、Yaw/Pitch/FOV 以度显示（关闭 K6）、Use Eye Position、Reset Camera。
- 按相机类型的输入：左键旋转、右键平移（轨道移动中心，自由移动位置）、滚轮（轨道改距离，透视自由相机沿视线前后移动，正交改视距）。
- 三维点选与高亮（`f0c5caf`）：新增 `ScenePicker`（`ScenePickKind` / `ScenePickHit`），`SceneView` 在左键单击且未拖动时反投影拾取，按镜像与模型偏移换到同一空间；点状条目按屏幕 6 像素判定，碰撞盒按射线与骨骼空间盒求交，统一按沿射线距离取最先碰到的一项；选中写入 `RenderSettings` 的四类 `Selected*`，点到空白处清空，`PickChanged` 让 `DocumentView` 刷新当前信息页。新增 `ScenePickerTests` 9 项。

剩余：

- 键盘飞行（WASD / QE）与相机预设保存/恢复（按 2026-12-01 决定取消）。
- 全屏（F11）或最大化视图（按 2026-12-01 决定取消）。
- 背景图/地面贴图选择（`SceneView.SetBackgroundImage` 已有管线，按决定取消）。
- 光照方向/颜色编辑（按 2026-12-01 决定取消）。
- 纹理缩略图与 UV 预览。
- 时间轴播放倍率、混合/控制器滑块、事件跳转。

### 8.3 分配建议

| 方向 | 负责范围 | 依赖 |
|---|---|---|
| 核心编辑 | WP8.1–8.6、WP11 编辑测试 | WP1/WP2 现有模型 |
| 渲染扩展 | WP8.5 纹理上传、WP12 相机/点选、WP5 辅助扩展 | WP3/WP4 |
| 界面 | WP8.7 编辑页、WP9 设置/最近文件、WP12 视图页 | WP6/WP7 |
| 发布 | WP10 MSI（已取消，工程保留） | WP6/WP9 |
| 测试 | WP11（已取消）；日常只保留单元测试 | 各 WP |

> 负责人栏由项目负责人填写。跨范围改动先更新本文件第 6 节。

排期按 §1.5：设置与文件服务 → 编辑。WP12 的相机部分（`8c6e3c6`）与三维点选（`f0c5caf`）已完成；键盘飞行、全屏、背景图与光照编辑按 2026-12-01 的决定取消。上表“核心编辑”“界面”“渲染扩展”里的 WP8 项一律排最后。

---

## 9. 里程碑（从当前状态开始）

> 2026-11-30 按 §1.5 的优先级重排：发布与查看体验提前，编辑移到最后，里程碑编号随之改变（旧编号见 §16 v2.9）。2026-12-01 按新范围收尾：M7 只保留 Portable 主分发与可选 MSI，M12 取消。

| 里程碑 | 内容 | 出口条件 |
|---|---|---|
| M7 | 发布 | 已按 2026-12-01 决定收尾：Portable 主分发、MSI 可选，干净机验收不再做 |
| M8 | 相机与视图补全 | ✅ 2026-12-01 达成：WP12 的 P1 相机项（`8c6e3c6`）与三维点选（`f0c5caf`）完成 |
| M9 | 设置与文件服务 | WP9 完成；最近文件、窗口状态与 `--portable` 语义可用 |
| M10 | 编辑：模型数据与序列 | WP8.2–8.3 重做完成；编辑可撤销；渲染即时更新 |
| M11 | 编辑：结构、纹理与变换 | WP8.4–8.7 完成；骨骼/控制器/附件/碰撞盒/纹理导入/整体变换可编辑 |
| M12 | 验收 | 已取消（WP11 不再做）；以 `dotnet build` + `dotnet test` 全绿作为日常门禁 |

---

## 10. 构建、运行、测试、打包

### 10.1 构建

```powershell
dotnet build .\HalfLifeModelViewer-Next.slnx -c Debug -p:Platform=x64
```

或：

```powershell
.\build\build.ps1
```

### 10.2 运行

```powershell
dotnet run --project .\src\HalfLifeModelViewer.GUI\HalfLifeModelViewer.GUI.csproj
```

- Debug 配置不启用 `WindowsAppSDKSelfContained`；开发机需要已安装 Windows App SDK 运行时。
- 自包含发布（`publish-portable.ps1` 默认）自带 .NET 10 与 Windows App SDK，目标机不要求预装运行时。
- 精简版（`-Mode FrameworkDependent`）不打包运行时，要求目标机装 .NET 10 Desktop Runtime 与 Windows App Runtime 2.7。

### 10.3 测试

```powershell
dotnet test .\HalfLifeModelViewer-Next.slnx -c Debug -p:Platform=x64
```

前置条件：

- `test-models/player.mdl` 存在（当前未跟踪）。缺失时测试抛出 `FileNotFoundException`，提示补上该文件。
- `docs/` 不是必需的。

当前结果：

- 构建：0 警告、0 错误。
- 测试：Core 135/135 通过；Rendering 61/61 通过（共 196 项）。

验证记录：

| 日期 | 命令 | 结果 |
|---|---|---|
| 2026-11-29 | `dotnet build` | 通过，0 警告 |
| 2026-11-29 | `dotnet test`（`docs/` 缺失时，改 `TestPaths` 前） | Core 23 失败 / 28，Rendering 2 失败 / 12，原因是找不到仓库根 |
| 2026-11-29 | `dotnet test`（恢复 `docs/` 后，改 `TestPaths` 前） | Rendering 12/12 通过；Core 27/28 通过；`TruncatedFile_Throws` 因断言大小写失败 |
| 2026-11-29 | `dotnet test`（基线 `cdc870e`，改 `TestPaths` 前） | Core 30/30 通过；Rendering 12/12 通过 |
| 2026-11-29 | `dotnet test`（`docs/` 改名后，改 `TestPaths` 后） | Core 30/30 通过；Rendering 12/12 通过 |
| 2026-11-29 | `dotnet test`（接入撤销栈后） | Core 37/37 通过；Rendering 12/12 通过 |
| 2026-11-29 | `dotnet test`（加入纹理命令后） | Core 44/44 通过；Rendering 12/12 通过 |
| 2026-11-29 | `dotnet build`（预览居中、滚轮缩放后，`4a9d769`） | 通过，0 警告、0 错误。界面交互（居中、缩放、拖动）未做手工验证 |
| 2026-11-29 | `dotnet build`（修复 Textures 页崩溃后，`9a34cd2`） | 通过，0 警告、0 错误 |
| 2026-11-29 | 真实鼠标点击 Textures（UIAutomation 取坐标 + `mouse_event`，每组打开 2 个模型后点击一次） | 4 组全部通过：`player`+`v_fishrod`、`v_fishrod`+`player`、`player`+`v_ak47`、`player`+`v_m16a2`。进程未退出，未生成 `error.log` |
| 2026-11-29 | `dotnet test`（修复 Textures 页崩溃后，`9a34cd2`） | Core 44/44 通过；Rendering 12/12 通过 |
| 2026-11-30 | `dotnet build`（Textures 页紧凑布局、贴图移入三维视图后，`1ea1901`） | 通过，0 警告、0 错误 |
| 2026-11-30 | 真实鼠标点击 + 截图（`PrintWindow`）：`player` 的 Textures 页、勾选 Show UV Map、切到 Body Parts；`v_fishrod` 的滚轮缩放 | 贴图在三维视图区域居中显示、模型隐藏；UV 线框正常；切页后模型恢复；滚轮缩放到 1.25 × 且滑块同步。进程未退出，未生成 `error.log`。拖动平移与右键拖动缩放未做自动化验证 |
| 2026-11-30 | 真实鼠标点击 Textures（4 组模型对，同上） | 4 组全部通过。进程未退出，未生成 `error.log` |
| 2026-11-30 | `dotnet test`（同上） | Core 44/44 通过；Rendering 12/12 通过 |
| 2026-11-30 | `dotnet build`（模型数据与序列编辑后，未提交；该功能已于同日回退） | 通过，0 警告、0 错误 |
| 2026-11-30 | `dotnet test`（同上，回退前） | Core 64/64 通过；Rendering 12/12 通过 |
| 2026-11-30 | 真实键盘输入 + UIA（导航、按钮、聚焦走 UIA 模式，`SendKeys` 输入）：`player` 的 Model Data 页改视点 Z、Undo、Redo；Sequences 页选 `look_idle` 后改 FPS、Add Event、填 Options、Delete（该功能已于同日回退，记录仅作历史） | 视点 Z 0 → 100 → 撤销 0 → 重做 100；FPS 14 → 12；事件添加后 Options 由空改为 `test`，删除后恢复。标签出现 `*`。进程未退出，未生成 `error.log`。辅助对象（视点十字）的变化、循环开关、模型标志复选框未做自动化验证 |
| 2026-11-30 | 真实鼠标点击 Textures（4 组模型对，同上；编辑功能的辅助方法移到基类后重跑） | 4 组全部通过。进程未退出，未生成 `error.log` |
| 2026-11-30 | 回退 WP8.2/8.3 与 `StudioModelWriter` 到基线 `9b0f3ba` 后：`dotnet build` + `dotnet test` | 构建通过，0 警告、0 错误；Core 44/44、Rendering 12/12 通过；`git status` 只剩未跟踪的 `docs/` 与 `player.mdl` |
| 2026-12-01 | `dotnet build` + `dotnet test`（序列事件编辑，`7ed37a7`） | 构建通过，0 警告、0 错误；Core 69/69、Rendering 51/51 通过 |
| 2026-12-01 | `dotnet build` + `dotnet test`（目录整理：App 移入 `src/`、测试模型移入 `test-models/`、`.gitignore` 换模板，`5effcf8`） | 构建通过，0 警告、0 错误；Core 69/69、Rendering 51/51 通过；`test-models/player.mdl` 定位生效，`docs/`、`test-models/`、`artifacts/`、`.vs/` 的忽略与未跟踪状态符合 D13 |
| 2026-12-01 | UIA + `PrintWindow`：`player.mdl` 副本在 Hitboxes 页改 Hitgroup 后关闭窗口，依次验证无修改关闭、`Cancel`、`Don't Save`、`Save All` | 无修改时关闭不弹框、进程正常退出；改成 7 后关闭弹出 `Unsaved changes`，内容为 `1 model has unsaved changes: • close_player.mdl`，三个按钮齐全；`Cancel` 后窗口仍在、`*` 仍存在、内存里的 Hitgroup 仍是 7；再次关闭仍弹框，`Don't Save` 后进程退出且文件哈希不变（丢弃生效）；重新改一次并选 `Save All` 后进程退出，磁盘上 hitbox 0 的 Hitgroup 写入 7。进程正常退出，未生成 `error.log` |
| 2026-12-01 | UIA + 真实鼠标点击 + `PrintWindow` 截图（`shots/pick/`）：`player.mdl` 在 Hitboxes 页，先在三维视图空白处截图取基准，再按 5×5 网格逐点左键单击直到出现高亮；随后点视图左上角空白处；最后切四页读选中状态 | 基准画面青色像素 0；单击 (1349,770) 后青色像素 321，选中 `Hitbox`，Hitboxes 页下拉框变为 `#0: Bip01 Pelvis`，详情显示 Hitgroup 3、Stomach、QC 串 `$hitbox 3 ...`，截图可见骨盆处的青色盒线；再点空白处后青色像素回到 0，四页选中全部清空（`Select a ... to inspect`）。拖动不触发点选的判断由 3 像素阈值保证。进程未退出，未生成 `error.log` |
| 2026-12-01 | `dotnet build` + `dotnet test`（三维点选，`f0c5caf`） | 构建通过，0 警告、0 错误；Core 76/76、Rendering 60/60 通过（新增 `ScenePickerTests` 9 项） |
| 2026-12-01 | UIA + `PrintWindow` 截图：`player.mdl` 副本在 Hitboxes 页选 `#0: Bip01 Pelvis`，把 Hitgroup 由 3 改为 7，撤销/重做，保存 | 初始显示 Hitgroup 3、`Hitgroup Name` 为 Stomach、QC 串 `$hitbox 3 ...`；改成 7 后 `Right Leg`、QC 串 `$hitbox 7 ...`、标题出现 `*`；撤销回到 3、重做回到 7；保存后状态栏 `Saved`、`*` 消失，文件长度 1504160 不变，磁盘上仅 hitbox 0 的 Hitgroup 由 3 变 7，其余 19 个碰撞盒与包围盒不变。进程未退出，未生成 `error.log` |
| 2026-12-01 | `build/build-msi.ps1` 全流程（先 `publish-portable.ps1`，再 `wix build`） | 通过：`artifacts/HalfLifeModelViewer-Next-0.1.0-x64.msi`（84 MB）与 Portable ZIP 同时产出，0 警告 |
| 2026-12-01 | 本机 MSI 回归：`msiexec /i ... /qn` → 启动已安装 exe → `msiexec /x ... /qn` | 安装退出码 0；524 个文件/275 MB 落到 `%LOCALAPPDATA%\Programs\HalfLifeModelViewer-Next`，`LICENSE.txt` 与开始菜单快捷方式存在；已安装 exe 打开 `player.mdl`、正常渲染后关闭（无修改，关窗不弹提示）；卸载后安装目录、快捷方式与卸载项全部清除；卸载项在 HKLM（非提权会话下 Windows Installer 的行为），`error.log` 未生成 |
| 2026-12-01 | Portable 在 `E:\测试 目录 空格\HalfLife 模型 查看器\` 下、用 `测试 模型.mdl` 启动 | 窗口正常出现，标签名与状态栏路径都是中文路径，渲染 4390 三角形 / 65 FPS，未生成 `error.log`，关闭正常 |
| 2026-12-01 | UIA + `PrintWindow` 截图：`player.mdl` 副本在 Sequences 页选 `12: die_simple`，改 Options → Add Event → 改 Frame/Id/Options → 保存 → 撤销/重做 → 删除 → 保存 | 事件 1 显示 frame 9 / id 2001；改选项后标题出现 `*`、Save 可用；新增事件后下拉框出现 `Event 2`；保存后状态栏 `Saved events_player.mdl`、`*` 消失、Save 变灰；撤销重新置脏、重做回到 frame 5 / id 1004。磁盘检查：该序列的事件表被追加到文件末尾（长度 1504160 → 1504312，`length` 同步），其它序列的事件与偏移不变，重新加载得到 2 条正确的事件；事件数量不变的帧号修改不改变文件长度；删除后保存只剩 1 条。进程未退出，未生成 `error.log` |
| 2026-11-30 | WP12 相机与视图（提交 `8c6e3c6`）后 `dotnet build` + `dotnet test` | 构建通过，0 警告、0 错误；Core 44/44、Rendering 30/30 通过 |
| 2026-11-30 | UIA 自动化 + `PrintWindow` 截图：`player` 打开 Cameras 页 → 切 First Person → Use Eye Position → 切 Orthographic → 切回 Orbit | 页面显示 Type/Projection 两个下拉框、Center/Distance/Yaw/Pitch/Eye Position、FOV 滑块与拖拽提示；切到第一人称后读数由 Center 变为 Position 且等于眼睛位置；正交投影下地面消失、模型按正交绘制；切回轨道后 Center 与 Yaw 180°、Eye Position 与切换前一致（往返保持视点）；进程未退出，未生成 `error.log` |
| 2026-11-30 | UIA 自动化 + `PrintWindow` 截图：`player` 依次打开 Structure 四页，每页先开 `Show All` 截图，再在条目下拉框选一项截图，最后关掉 `Show All` 只留选中项截图（共 12 张，`shots/structure/`） | 四页都有 `Show All` 与条目下拉框（首项 `None`）、详情随选中项刷新；`Show All` 打开时骨骼橙线、控制器紫色标记、附件品红向量、碰撞盒橙色盒线全部出现，选中项（`4: Bip01 Spine2`、`#0 (Bip01 Spine)`、`Attachment 0`、`#0: Bip01 Pelvis`）变为青色并带十字/中心标记；`Show All` 关闭后画面只剩该选中项且仍是青色。切换页后上一页的高亮被清掉，不会与当前页高亮叠加（v3.21 起改为保留）。进程未退出，未生成 `error.log` |
| 2026-11-30 | UIA 自动化 + `PrintWindow` 截图：`player` 打开 Lighting 页，依次把 Horizontal 设为 0、120，Vertical 设为 10、80，改十六进制为 `#FF4040`（共 6 张，`shots/lighting/`） | 页面显示 Horizontal 57.5°、Vertical 50.8°、Direction `0.339, 0.533, 0.775`、Light Color 调色器；拖动水平滑条后角度读数与方向向量同步变化（0° → `0.632, 0, 0.775`；120° → `-0.316, 0.547, 0.775`），垂直滑条同理（10° → 方向 z 0.174，80° → z 0.985）；光照方向变化后模型明暗随之改变；十六进制改为 `#FF4040` 后模型整体转红。进程未退出，未生成 `error.log` |
| 2026-11-30 | UIA + 截图定位光谱区域后拖动（脚本先验证十六进制颜色确实变化，再采信 FPS）：`player` 的 Lighting 页点击/拖动光谱、设 Brightness=30、输入 `#FF4040`；Scene 页点击光谱 | 拖动时 FPS 161–165（空闲 165，改造前 135–151），CPU 由 23% 升到 48–55% 但出帧不受影响；点击后光色 `#D9D9D9`→`#4AD7D9`、拖动后→`#9BD959`，模型明暗随之变化；Brightness=30 得 `#374D1F`；`#FF4040` 后模型转红（R 122/G 64/B 47）；Scene 页天空 `#1C212B`→`#0F2B2B`。进程未退出，未生成 `error.log` |
| 2026-11-30 | UIA 截图逐页检查（Model Data / Cameras / Bones / Lighting / Body Parts / Sequences / Textures） | 页面标题 16、分组标题 14、键值行与控件 13 三级层次一致；标签列 112、行高 20 下无截断或重叠，长路径按值列换行；`player` 运行正常，进程未退出，未生成 `error.log` |
| 2026-11-30 | UIAutomation 对比复选框 RuntimeId + `PrintWindow` 截图：`player` 的 Textures 页勾选 Chrome → 勾选 Transparent（互斥）→ 撤销 → 离开并返回本页 → 换到第 2 张纹理 → 勾选 Additive → 改名 `smoke_renamed.bmp` 后移开焦点提交 → 再勾选 Mipmaps → 撤销 3 步 | 每次编辑后 9 个复选框的 UIA RuntimeId 全部不变（没有重建，其余选项的勾选动画不再重播），换纹理时才生成新实例；互斥正确（勾 Transparent 会取消 Chrome）；撤销恢复原状；切页往返后贴图视图仍正常显示（截图取样颜色数 5660，空白时为个位数）；改名后列表项文字就地变为 `1: smoke_renamed.bmp`、撤销后恢复 `PLAYER_Chrome1.bmp`；进程未退出，未生成 `error.log` |
| 2026-11-30 | UIAutomation 统计标签页 + `Start-Process` 模拟资源管理器打开（`player.mdl` 窗口已开，再启动 exe 打开 `v_fishrod.mdl`）；真实鼠标点击设置页；`settings.json` 校验 | 第二次启动 60–71 ms 后以 0 退出，已有窗口多出 `v_fishrod.mdl` 标签并被选中、窗口提到前台（前台窗口 = P1 句柄，最多等 3 秒）；不带文件再启动只激活不增标签；设置页 `Files → Opening a model from Explorer` 出现两个选项，选 `New window (separate instance)` 并 Apply 后 `settings.json` 写入 `"OpenInNewInstance": true`，此时第二次启动保留自己的窗口且 P1 不增标签；切回 `New tab in the running window` 后再启动又回到转发（P1 标签 3 → 4）；进程未退出，未生成 `error.log` |
| 2026-11-30 | UIAutomation + `PrintWindow`：把 `test-models/v_fishrod.mdl` 从原始副本复位后打开，Textures 页勾 Chrome、把纹理名改成 `saved_ui.bmp`，Ctrl+S 保存；关闭重开确认从磁盘读到新值；再把文件设为只读后保存 | 编辑后标题出现 `*`、Save 可用；Ctrl+S 后标题的 `*` 消失、Save 变灰、状态栏显示 `Saved v_fishrod.mdl`；保存前后字节差异 13 字节，全部落在纹理 0 的名称字段与标志字段（37200–37267），文件长度不变；重新打开后名称为 `saved_ui.bmp`、Chrome 为 On；保存后撤销重新置脏、Save 再次可用，重做后再保存仍是同样内容；只读文件保存失败时状态栏显示 `Failed to save v_fishrod.mdl: Access to the path is denied.`、标题仍带 `*`、文件未改动（`error.log` 记录 `SaveModel`）。测试后模型已从原始副本复位 |
| 2026-12-01 | UIAutomation + `PrintWindow` 截图比对：`player` 的 Bones 页选中 `4: Bip01 Spine2`（Show All 关闭），依次切到 Attachments、Lighting，再回 Bones；随后在 Hitboxes 页选 `#1: Bip01 L Leg` 再回 Bones；最后在 Model Display 关掉 Bones 显示 | 切页后 Bones 下拉框仍为 `4: Bip01 Spine2`、Show All 仍为 Off；三维视图区域（裁掉统计信息）与选中后的画面逐像素相同（差异 0 点），与选中前相差 32 点，说明高亮一直在；Attachments 页可见骨骼青色高亮，回 Bones 后骨骼与碰撞盒两种高亮同时存在；关掉 Bones 显示后选中被清除（`None`），符合原有语义。进程未退出，未生成 `error.log` |

| 2026-11-30 | 真实点击 About 后读取对话框文本 | 文案为 “GoldSrc StudioModel (IDST v10) viewer and editor. Texture names and flags can be edited; Save (Ctrl+S) writes them back to the .mdl file.”，不再出现 Read-only |


### 10.4 Portable（自包含 / 精简版）

```powershell
.uild\publish-portable.ps1                                         # 自包含：约 174 MB，目标机不用装运行时
.uild\publish-portable.ps1 -Mode FrameworkDependent -SevenZip      # 精简版：约 40 MB，另出 .7z
```

输出：

```
artifactspp-win-x64\                                     # 自包含目录
artifacts\HalfLifeModelViewer-Next-0.2.0-win-x64-portable.zip
artifactspp-win-x64-lite\                                # 精简版目录
artifacts\HalfLifeModelViewer-Next-0.2.0-win-x64-lite.zip
artifacts\HalfLifeModelViewer-Next-0.2.0-win-x64-lite.7z    # 只有加 -SevenZip 才生成
```

- 两种形态共用同一工程，差别只在发布参数：自包含传 `--self-contained true -p:WindowsAppSDKSelfContained=true`，
  精简版传 `--self-contained false -p:WindowsAppSDKSelfContained=false`。
- 精简版目录里没有 WinUI 的 87 个 `xx-XX` 语言资源目录（约 3.8 MB）；它们是 Windows App SDK
  自带的 MUI 资源，精简版由系统的 Windows App Runtime 提供。
- Release 在 `Directory.Build.props` 里声明 `DebugType=none` / `DebugSymbols=false`：编译阶段就不生成 PDB，自包含版与精简版的发布目录天然没有符号文件，不依赖脚本删除；发布脚本里保留一次 `.pdb` 清理作为兜底（防止个别包带进来的符号混进目录）。压缩包根目录直接包含 exe。
- 体积取舍见 README「体积构成与取舍」：元包换组件包省约 53 MB，关 R2R 省约 50 MB；
  `PublishTrimmed` 能把自包含版压到 86 MB，但 Vortice/COM 被裁后 Direct3D 初始化失败，不可用。

### 10.5 安装程序（Inno Setup）

```powershell
winget install --id JRSoftware.InnoSetup -e --scope user   # 需要 6.7 或更高；本机实际使用 6.7.3
.\build\build-installer.ps1
```

脚本先跑 `publish-portable.ps1`，再用 `ISCC.exe` 把 `artifacts\app-win-x64` 里的全部文件打进安装程序，输出：

```
artifacts\HalfLifeModelViewer-NextSetup-v0.2.1.exe
```

安装脚本要点（`installer/HalfLifeModelViewer.iss`）：

- 参考 `LenovoLegionToolkit` 的 Inno Setup 现代向导，而不是自绘 UI 框架。`WizardStyle=modern dynamic hidebevels`：modern 向导版式，dynamic 自动跟随 Windows 浅色/深色，hidebevels 去掉旧式分隔线；`WizardSmallImageFile` 使用应用自己的 `AppIcon.png`，`SetupIconFile` 使用 `app.ico`。
- 页面顺序：Welcome → License（仓库根 `LICENSE`，MIT）→ Select Destination Location（可编辑/浏览安装路径）→ Select Additional Tasks（两个选项）→ Ready → Installing → Finished（可勾选启动程序）。英文与简体中文跟随系统语言，中文翻译文件位于 `installer\Languages\ChineseSimplified.isl`。
- `PrivilegesRequired=lowest`：每用户安装，免管理员。默认目录 `{userpf}\HalfLifeModelViewer-Next` = `%LOCALAPPDATA%\Programs\HalfLifeModelViewer-Next`。不默认 `Program Files` 是因为应用把 `settings.json` 写在 exe 同目录，只读目录会导致设置无法保存。升级使用同一 `AppId` 覆盖安装，卸载项在 `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\{7044E579-4240-4ED2-A2F5-2A7045C62C9B}_is1`。
- `[Tasks]`：`desktopicon`（创建桌面快捷方式）与 `associatemdl`（注册为 `.mdl` 默认打开程序），两项默认勾选；开始菜单快捷方式始终创建。
- `.mdl` 关联只在 `associatemdl` 勾选时写入 `HKCU`，程序自身不写注册表：ProgID `HalfLifeModelViewerNext.mdl`（名称、DefaultIcon、打开命令）、`.mdl` 默认值与 `OpenWithProgids`、`Applications\HalfLifeModelViewer-Next.exe`（FriendlyAppName、图标、命令、SupportedTypes）以及 `Software\HalfLifeModelViewer-Next\Capabilities` + `RegisteredApplications`。卸载时移除自有键和写入的值；`.mdl` 是共享键，只删本程序的值并在键为空时清理，不整键删除其他应用的关联。Windows 10/11 的 `UserChoice` 由系统保护，已有用户默认应用时需用户在「打开方式/默认应用」确认。
- 2026-12-17 静默回归（隔离测试产品，避免改动本机真实安装）：`/VERYSILENT /DIR="...\安装 测试\HLMV App" /TASKS="desktopicon,associatemdl"` 安装成功，9 个应用文件、开始菜单与桌面快捷方式、ProgID/`.mdl`/Applications/Capabilities/RegisteredApplications 全部落位；`/TASKS=""` 时只装应用与开始菜单；`/TASKS="associatemdl"` 时无桌面快捷方式但有完整关联；每种情况卸载后安装目录、快捷方式、写入的注册表值/自有键与卸载项全部清除。
- 旧 WiX MSI 工程与 `build-msi.ps1` 已删除；原先由 MSI 安装的旧版本不会被 Inno 安装程序自动卸载。

分发策略（2026-12-01 定案）：

- 未做代码签名，安装程序与 exe 都会触发「未知发布者」提示，SmartScreen 可能拦截。
  因此**默认分发 Portable ZIP**（解压即用、无注册表与安装痕迹），**Inno Setup 安装程序作为可选**（需要开始菜单、桌面快捷方式、`.mdl` 关联与卸载项时）。
- 将来引入代码签名后，再评估是否把安装程序提为默认分发方式。
---

## 11. 测试基线

### 11.1 `test-models/player.mdl`

| 字段 | 值 |
|---|---|
| ID / 版本 | `IDST` / 10 |
| 名称 | `player.mdl` |
| 文件长度 | 1,504,160 |
| 标志 | 0 |
| 骨骼 | 34 |
| 骨骼控制器 | 4 |
| 碰撞盒 | 20 |
| 序列 | 191 |
| 序列组 | 1 |
| 纹理 | 11 |
| 皮肤引用 | 11 |
| 皮肤族 | 1 |
| 身体部件 | 2 |
| 附件 | 4 |
| 过渡 | 0 |

### 11.2 测试分组

| 工程 | 文件 | 覆盖 |
|---|---|---|
| Core.Tests | `MdlLoaderTests.cs` | 计数、头部/集合一致、骨骼/附件引用、三角形命令流、纹理像素/调色板、序列事件、错误 ID/版本、截断、缺失纹理/序列组、大小写 |
| Core.Tests | `AnimationTests.cs` | 全序列全帧有限正交矩阵、绑定姿态、控制器、缩放、混合、帧越界、矩阵缓冲过小 |
| Core.Tests | `TextureConverterTests.cs` | 调色板映射、遮罩透明、重映射 |
| Core.Tests | `UndoStackTests.cs`、`TextureCommandsTests.cs` | 栈行为、修改标记、变更 Kind；纹理标志与名称命令；名称可编码校验 |
| Core.Tests | `StudioModelWriterTests.cs` | 保存后重新加载得到名称/标志、其余字节不变、短名清尾、无纹理不写文件、外部纹理只写 `T.mdl`（含主文件 `numtextures == 0` 的形态）、外部文件缺失与非法名称报错、撤销后保存回原值、`NameCodec` 往返 |
| Core.Tests | `SequenceEventCommandsTests.cs` | 改事件的帧号/编号/选项与撤销重做、增删事件与撤销重做、索引越界、选项编码与 63 字节上限、帧号范围 |
| Core.Tests | `SequenceEventWriterTests.cs` | 事件字段原地改写且文件长度不变、增事件追加事件表并更新文件头长度、删掉唯一事件不改变长度、编辑顺序保留、选项不可编码时文件不变、序列数量变化时拒绝保存、保存两次后仍可加载、没有纹理时仍写事件 |
| Core.Tests | `HitboxCommandsTests.cs` | 改 Hitgroup 与撤销/重做、负值与越界索引、`IsValidGroup` |
| Core.Tests | `HitboxWriterTests.cs` | Hitgroup 原地改写且只动 4 字节、其它碰撞盒与包围盒不变、撤销后保存回原值、碰撞盒数量变化时拒绝保存、只改纹理时碰撞盒表不被写坏 |
| Rendering.Tests | `CameraStateTests.cs` | 相机类型切换保持视点与朝向、按类型的平移/缩放、FOV 截断、正交投影宽高比、视图矩阵正交性与退化处理 |
| Rendering.Tests | `TriangleDecoderTests.cs` | 三角形总数、UV 范围、条带/扇形 |
| Rendering.Tests | `HelperGeometryTests.cs` | 镜像、阴影投影、参考矩形 |
| Rendering.Tests | `RenderSettingsTests.cs` | 默认值：四个结构 `Show*` 默认关闭、`Selected*` 默认 `null`（不含默认值/`with` 清除选中） |
| Rendering.Tests | `LightAnglesTests.cs` | 水平角度映射方位、正向垂直朝上、角度往返稳定、方向恒为单位向量、角度夹紧与非有限值回退、退化方向回退 (0, 0) |
| Rendering.Tests | `ScenePickerTests.cs` | 射线与盒求交（正面进入距离、未命中、起点在盒内、背向、沿轴退化）、点到线段距离（垂足、端点、退化线段、参数顺序无关）、屏幕投影（中心/角点、相机背后拒绝） |

合计：Core 197 项、Rendering 87 项，共 284 项。

> `HeaderCommandsTests.cs`、`SequenceCommandsTests.cs` 随 2026-11-30 的回退删除，重做 WP8.2/8.3 其余字段时按 6.1.1 一并补回；`StudioModelWriterTests.cs`（10 项）与 `SequenceEventWriterTests.cs`（8 项）随保存功能加入。

### 11.3 测试夹具注意

- 两个测试工程的 `TestPaths` 都以 `Directory.Build.props` 定位仓库根，再取 `test-models/player.mdl`。
- 对文档目录的硬依赖已移除。
- 测试模型不纳入版本控制（D13），`git status` 里始终有 `?? test-models/`（`docs/` 同理）。

---

## 12. 已知问题与风险

| 编号 | 问题 | 影响 | 处理 |
|---|---|---|---|
| K2 | `test-models/player.mdl` 未跟踪 | 新克隆无法运行测试 | 已定不跟踪（D13）；新克隆自行把该文件放进 `test-models/`，或后续提供下载脚本 |
| K3 | ~~MSI 安装工程缺失~~ | 已解决（`9f55316`）：`installer/HalfLifeModelViewer.wxs` 与 `build-msi.ps1` 已打通；干净机验收与签名按 2026-12-01 决定不做 | 已完成 |
| K4 | 设置固定写在 exe 目录 | 安装到只读目录时保存失败 | 决定 AppData/Portable 策略；WP9 |
| K5 | `--portable` 无实际作用 | 参数误导 | WP9 实现或删除 |
| K7 | Body Parts 双下拉框不同步，刷新会重置子模型 | 切换页后模型外观变化 | 合并或保存当前选择 |
| K8 | 编辑命令只有纹理标志/名称与序列事件 | “修改模型”目标大部分未完成；已列为最低优先级（§1.5） | WP8.2–8.7，排在其他方向之后 |
| K10 | FullBright/Alpha 标志未参与绘制 | 少数模型显示不符 | 在着色器/转换中补齐 |
| K11 | 重映射只做两项渐变，未解析文件名 | Top/Bottom Color 预览与游戏在部分模型上不一致 | WP8.5 |
| K12 | 背景图/地面贴图无 UI | 功能存在但不可用 | WP12 |
| K13 | 无最近文件、文件关联、会话恢复（全屏已取消） | 使用不便 | WP9 |
| K14 | 隐藏标签保留 GPU 资源 | 打开大量模型时显存增长 | 需要时改为延迟释放/重建 |
| K15 | 无 GPU/UI 自动化测试 | 渲染回归只能靠手工 | 已取消（WP11 不再做） |
| K16 | 截图固定存 BMP 到模型目录 | 只读目录失败；无保存对话框 | WP12 |
| K17 | 界面全英文 | 与中文用户预期不符 | 需要时加资源本地化 |
| K18 | ~~无三维点选/高亮~~ | — | 已关闭：`f0c5caf` 实现左键点选并联动信息页（§6.5、§7.2） |
| K19 | 模型标志仅显示，不影响渲染 | 某些标志行为缺失 | 记录为已知限制 |
| K20 | `StbImageSharp` 已引用但未使用 | 增加依赖体积 | WP8.5 使用或移除 |
| K22 | 未处理异常一律标记 `Handled` | 异常后界面可能停在不一致状态；日志写在 exe 目录，只读目录下没有记录 | 视情况改为提示后安全退出；日志位置随 Q2 决定 |
| K23 | 写回 `.mdl` 与「只读预览」的旧决策冲突 | 当时的实现（整文件序列化）已随 WP8.2/8.3 回退 | 已解决：D1 改为允许写回；重新实现为就地补丁（§5.9），只覆盖固定长度字段，不做整文件序列化 |
| K24 | 拖动调色板时三维视图掉帧 | 拖动时画面轻微卡顿 | 已缓解（`b901417`）：调色板换成轻量 `ColorPanel`（光谱 + 亮度滑条 + 十六进制），拖动期间颜色写回合并到 30 ms 一次、十六进制文本延迟 250 ms 刷新；实测拖动时 FPS 由 135–151 回到 161–165（空闲 165）。根因仍是渲染循环挂在 UI 线程（`CompositionTarget.Rendering`），彻底解决需把渲染移到独立线程，暂未做 |

已关闭：K1（测试依赖 `docs/`，`TestPaths` 已改为 `Directory.Build.props`）、K6（Cameras 页显示弧度，已改为按度显示）、K9（只有轨道相机，Free/FirstPerson、FOV 与正交已可用；键盘飞行仍缺，见 8.2 的 WP12）、K21（`TruncatedFile_Throws` 断言大小写，已用 `OrdinalIgnoreCase`）。

---

## 13. 交接规范

### 13.1 阅读顺序

1. 本文件第 1、5、6、7 节。
2. `src/HalfLifeModelViewer.Core/Mdl/StudioModelLoader.cs`
3. `src/HalfLifeModelViewer.Core/Animation/BoneAnimator.cs`
4. `src/HalfLifeModelViewer.Rendering/Scene/SceneRenderer.cs`
5. `src/HalfLifeModelViewer.Rendering/Scene/SceneHelperRenderer.cs`
6. `src/HalfLifeModelViewer.GUI/Controls/SceneView.xaml.cs`
7. `src/HalfLifeModelViewer.GUI/MainWindow.xaml.cs`

### 13.2 禁止事项

- 不要移除仓库根目录的 `Directory.Build.props`（测试靠它定位仓库根）。
- 不要移除 `EnableMsixTooling=true`。Windows App SDK 2.7 的 PRI 生成依赖它；`WindowsPackageType=None` 已保证不产出 MSIX。
- 写回 `.mdl` 只能走 `StudioModelWriter` 的就地补丁（§5.9）：不要新增重新序列化整个文件的 `MdlWriter`。
- 不要在 Rendering 中引用 WinUI。
- 不要把场景改回 D3D 左手系或引入坐标转换而不检查绕序、相机与地面。
- 不要在 App 层直接修改模型字段来“实现编辑”，必须通过 WP8 的命令入口。

### 13.3 完成定义（DOD）

1. 构建通过，0 警告。
2. 相关测试通过；无自动测试的项给出手工步骤。
3. 验收条件满足。
4. 本文件对应章节已更新。
5. 不引入“不包含”列表中的能力。

### 13.4 常见扩展

**新增信息页**

1. 在 `InspectorPage` 枚举加项，在 `InspectorPageInfo` 加标题/图标。
2. 在 `InspectorPageFactory` 注册页面。
3. 页面继承 `InspectorPageBase`，实现 `Refresh()`。
4. 在 `MainWindow.xaml` 加 `NavigationViewItem`，`Tag` 与枚举名一致。

**新增渲染开关**

1. 在 `RenderSettings` 加字段，并在 `CreateDefault()` 给默认值。
2. 在对应信息页加 `AddCheck`/`AddSlider`/`AddCombo`。
3. 在 `SceneRenderer` 或 `SceneHelperRenderer` 读取字段。
4. 在手工清单加验收项。

**新增编辑命令（WP8）**

1. 在 `Core/Editing` 新建命令，保存旧值/新值，声明 `ChangeKind`。
2. 信息页通过 `Tab.Undo.Execute` 调用；不要直接改文档字段。
3. `UndoStack` 触发 `Document.Changed`；`DocumentView` 按 Kind 重建几何并回填当前信息页，命令不自行通知。
4. 纹理标志或像素变化用 Kind = Textures，撤销栈会重传全部纹理并重建批次；导入单张纹理时再调用 `SceneRenderer.UpdateTexture`（WP8.5）。
5. 写撤销/重做测试（参考 `UndoStackTests`）。

### 13.5 提交与分支

- 分支：当前做法是直接提交到本地 `main`，不建分支、不推送。多人并行时才使用 `wp<N>-<short-name>` 分支，例如 `wp8-undo`。
- 一个提交只做一件事；提交信息写“做了什么、为什么”。
- 不提交 `artifacts/`、`bin/`、`obj/`、`.vs/`、`settings.json`。
- `docs/` 与 `test-models/` 默认不跟踪，也不写入 `.gitignore`（D13）。提交前 `git status` 允许出现的未跟踪项只有这两项；出现其它 `??` 要先处理。
- `.gitignore` 用 github/gitignore 的 VisualStudio 模板（C#/.NET，含 `bin/`、`obj/`、`artifacts/`、`.vs/`、`*.pdb`、`*.log` 等），末尾只补说明注释；不要为了省事把 `docs/` 或 `*.mdl` 加进去。
- 合并前：构建、测试、无新增警告、更新本文件。

### 13.6 状态看板

| WP | 负责人 | 分支 | 状态 | 备注 |
|---|---|---|---|---|
| WP8 | 待指派 | — | 部分 | 8.1 撤销基础、纹理标志/名称、序列事件（`7ed37a7`）与碰撞盒 Hitgroup（`b933468`）已提交；8.2、8.3 的其余字段与 8.4–8.7 未开始，优先级最低（§1.5） |
| WP9 | 待指派 | — | 部分 | 设置位置待定 |
| WP10 | — | — | 已取消 | 工程与安装/卸载回归已完成（`9f55316`）；干净机验收不再做，Portable 主分发 |
| WP11 | — | — | 已取消 | 夹具定位已修正；其余验收项不再补 |
| WP12 | — | — | 已完成 | 相机类型/投影/FOV/视点第一人称（`8c6e3c6`）与三维点选/高亮（`f0c5caf`）；其余视图项按决定取消 |

---

## 14. 下一步建议

按 §1.5 的优先级排列；模型编辑方向排最后。2026-12-01 已取消 WP10、WP11 与 WP12 的其余三项，不再列在建议里。

1. **WP9 设置与文件服务**：最近文件、窗口位置/大小、`--portable` 语义（Q2）、设置页保存失败不关闭。
2. **WP8 编辑（最后）**：序列事件与 Hitgroup 已完成（`7ed37a7`、`b933468`，见 §8.2）；剩下先做 8.2（模型数据）与 8.3 的序列数值，再按 8.4 → 8.7 推进。重做时按 §6.1.1 的入口写 `IModelCommand`，界面可参考 `SequencesPage` 的编辑器与就地回填写法；写回走 §5.9 的 `StudioModelWriter`，不要新增整文件序列化（见 §8.2 的回退记录与 K23）。

已完成（已提交）：WP11 夹具修正（`TestPaths` 改用 `Directory.Build.props` 定位；`TruncatedFile_Throws` 断言已为大小写不敏感）；WP8.1 撤销基础（见 6.1.1）；Textures 页贴图预览与纹理标志、名称编辑。三项都已提交（`bf87d6d`、`0d4b439`、`4a9d769`）。WP8.2 模型数据编辑与 WP8.3 序列编辑曾实现，已于 2026-11-30 回退到基线 `9b0f3ba`，见 §16 v2.9。

Textures 页未做（参考 Half-Life Asset Manager 的纹理面板）：Import Texture、Export Texture、Export UV Map、Import All Textures、Export All Textures。需要图像解码与 256 色量化，归入 WP8.5。

已修复并提交（`9a34cd2`）：打开不同模型后点击 Textures 崩溃。原因在 `TexturesPage.AddMeshCombo`：贴图只被 1 个网格引用时不加 `All` 项，但仍把 `SelectedIndex` 设为 1，越界抛出 `ArgumentException`。现在只有多于 1 个网格时才使用 `All` 的索引。同时加入 `Application.UnhandledException` 处理器与 `error.log`（见 6.6、K22）。

---

## 15. 开放问题

| 编号 | 问题 | 影响 | 需要谁决定 |
|---|---|---|---|
| Q1 | 测试模型是否提交到仓库 | 新克隆能否跑测试 | 已定：不提交、也不忽略（D13）；新克隆自行补 `test-models/player.mdl` |
| Q2 | 设置放 exe 目录还是 `%LOCALAPPDATA%` | MSI 安装目录与 Portable 语义 | 项目负责人 |
| Q3 | MSI 每用户还是每机器 | 安装权限与写入权限 | 已定（2026-12-01）：每用户，装到 `%LOCALAPPDATA%\Programs`，免管理员；不做每机器安装。因未签名，分发以 Portable 为主、MSI 为可选 |
| Q4 | 编辑功能优先级 | WP8 子项顺序 | 已定：整个编辑方向排最后（§1.5）；WP8 内部 8.2 → 8.7 的顺序仍待项目负责人确认 |
| Q5 | 是否需要 Free/FirstPerson 相机 | WP12 范围 | 项目负责人 |
| Q6 | 是否需要纹理导入/导出 | WP8.5 范围 | 项目负责人 |
| Q7 | 是否注册 `.mdl` 文件关联 | 安装包行为 | 已定（2026-12-17）：程序不自写注册表；Inno Setup 安装向导的「附加任务」页提供「将本程序注册为 .mdl 文件的默认打开程序」复选框（默认勾选，任务名 `associatemdl`），写入 HKCU 的 ProgID 与关联信息并在卸载时移除；Windows 已保护的用户默认选择需用户在设置中确认 |
| Q8 | 是否需要中文界面 | 本地化范围 | 项目负责人 |
| Q9 | 是否需要事件音效 | 额外资源查找与播放 | 项目负责人 |
| Q10 | `StbImageSharp` 保留还是移除 | 依赖体积 | WP8.5 |

---

## 16. 变更记录

| 版本 | 日期 | 内容 |
|---|---|---|
| v1.0 | 2026-11-28 | 初始执行文档（已删除） |
| v2.0 | 2026-11-29 | 按当前 32 个提交重写：记录 WP0–WP7 完成、WP8–WP12 剩余工作、实际接口、构建测试状态、已知问题与交接规则 |
| v2.1 | 2026-11-29 | WP11 夹具修正：`TestPaths` 改用 `Directory.Build.props` 定位仓库根；更新测试计数为 42/42、信息页表格、K1/K21 关闭、下一步建议 |
| v2.2 | 2026-11-29 | WP8.1 撤销基础：新增 6.1.1 接口契约、编辑命令流程、WP8 状态与 K8；测试计数 49/49 |
| v2.3 | 2026-11-29 | Textures 页：贴图预览、倍率、UV 线框、标志与名称编辑、玩家颜色；`SceneRenderer.ReloadTextures/SetColormap`；测试计数 56/56 |
| v2.4 | 2026-11-29 | 记录 `bf87d6d`、`0d4b439`、`4a9d769` 三个提交；贴图预览默认居中、滚轮按光标缩放、拖动平移 |
| v2.5 | 2026-11-29 | 修复 Textures 页 Mesh 下拉框越界崩溃；加入未处理异常处理器与 `error.log`；记录 `ac1105d`、`9a34cd2`；新增 K22 与点击验证记录 |
| v2.6 | 2026-11-30 | Textures 页去掉分组标题、复选框一行两个、属性合并成摘要；贴图视图移到三维视图上（`TextureView`，`SceneView.TextureViewActive`），与参考项目一致：打开 Textures 页时模型隐藏，贴图居中，左键拖动平移，右键拖动或滚轮缩放 |
| v2.7 | 2026-11-30 | 记录 `9b0f3ba`：导航栏 12 个信息页与工具栏 Undo/Redo 更换图标码位；修正 1.3 节对贴图预览位置的描述；13.5 的分支说明改为实际做法；变更记录按版本排序 |
| v2.8 | 2026-11-30 | WP8.2 模型数据编辑与 WP8.3 序列编辑（未提交）：文件头向量与模型标志、序列数值/向量/循环、事件增删改；`InspectorPageBase` 增加数值框、向量、文本行与两列复选框的辅助方法；`SceneView.RefreshDocument` 处理 Sequences；测试计数 76/76；下一步建议改为 8.4/8.5 |
| v2.9 | 2026-11-30 | 回退到基线 `9b0f3ba`：删除 WP8.2/8.3 与写回功能的 7 个新增文件（4 个源文件 + 3 个测试文件），其中 `StudioModelWriter` 违反 D1（K23）；还原 8 个改动文件；恢复 6.1.1、7.2、8.2、11.2、13.6 的“编辑未实现”描述，测试计数回到 56/56。新增 §1.5 优先级：模型编辑（WP8.2–8.7）排最后，顺序为 WP10 → WP12 → WP9 → WP11 → WP8；§8.1 加优先级列，§9 里程碑按新顺序重排（M7 发布、M8 相机、M9 设置、M10–M11 编辑、M12 验收；旧顺序为 M7 撤销基础+模型/序列编辑、M8 结构编辑、M9 纹理与变换、M10 相机、M11 发布、M12 验收），§14 下一步建议与 Q4 同步改写 |
| v3.0 | 2026-11-30 | WP12 相机与视图 P1（`8c6e3c6`）：`CameraState` 增加按类型的平移/缩放、`SetKind` 切换换算偏航/俯仰、FOV 截断与角度常量、`GetRight`/`GetUp`/`Move`/`MoveTo`/`Look`/`LookTo`；`SceneView` 增加 `SetCamera`/`SetCameraKind`/`SetProjection`/`SetFieldOfViewDegrees`/`SetCameraToEyePosition`，正交投影下的平移尺度按视口高度换算；Cameras 页重写为类型与投影下拉框、FOV 滑块、角度显示、视点与重置按钮（关闭 K6、K9）；新增 `CameraStateTests`（18 项），测试计数 74/74；M8 标记达成 |
| v3.1 | 2026-11-30 | 记录提交 `8c6e3c6`（5 个文件、44 个提交）；1.1、8.1、8.2、10.3、13.6、14 的“未提交”改为提交哈希 |
| v3.2 | 2026-11-30 | 新增 D13：`docs/` 与根目录 `player.mdl` 默认不跟踪、也不写入 `.gitignore`；同步 重要事项、5.7、11.3、12 的 K2、13.5 提交规则、14 下一步与 Q1（Q1 关闭） |
| v3.3 | 2026-11-30 | 界面调整（`3f2daec`）：Model Data 移到 Model 分组第一位（仍是默认页）；Textures 页的尺寸、来源、标志、像素/调色板长度、皮肤引用从合并摘要改为每项独占一行，并删除不再使用的 `TextSecondaryBrush` 与 `AddSummary`。同步 7.1 导航分组、7.2 信息页表 |
| v3.4 | 2026-11-30 | 场景设置整理（`5b5301b`）：坐标轴默认关闭；删除无效果的 “Show Background” 与 “Mirror Model” 两个复选框，`RenderSettings` 去掉 `ShowBackground`/`GroundMirror` 字段，`DrawBackground` 不再需要 settings、地面固定用 LinearWrap；Scene 页背景色改为 `ColorPicker`（无 alpha，拖动即时重绘）；设置页新增“启动默认背景色”调色器，`AppSettings.BackgroundColor`（`#RRGGBB`）经 `SceneColor` 规范化，新标签打开时应用。同步 1.2/1.3、5.6、6.5、6.7、7.2 与 8.2 的 WP9 剩余项 |
| v3.5 | 2026-11-30 | 设置页（`00bfec2`）：背景色项改名为 `Background Color`，说明文字独立一行；底部按钮顺序改为 Cancel / OK / Apply，Apply 使用 `AccentButtonStyle`。同步 5.6 |
| v3.6 | 2026-11-30 | 界面外壳（`1ad7110`）：标题栏改为 XAML 自定义（`ExtendsContentIntoTitleBar` + `SetTitleBar`，按 `RightInset / 光栅化比例` 给系统按钮留位），窗口按钮仍由系统绘制；最小化左侧新增深色模式切换按钮，并按主题显式设置系统按钮颜色；状态栏两段文字统一 13 px，浅色黑、深色白。同步 1.2、1.3、7.1 |
| v3.7 | 2026-11-30 | 标题栏主题按钮（`02aae62`）：按钮改为顶端对齐、32 DIP 高，与系统窗口按钮同高；主题改为“跟随系统 / 浅色 / 深色”三态循环（`RequestedTheme` 为 `Default`/`Light`/`Dark`），图标用显示器 `E7F4` / 太阳 `E706` / 月亮 `E708` 表示当前模式，提示显示当前模式与下一次切换。同步 1.2、1.3、7.1 |
| v3.8 | 2026-11-30 | 主题持久化（`8e146de`）：`AppSettings.Theme`（System/Light/Dark）+ `AppTheme` 互转与非法值收敛；设置页新增 Appearance 分组与 Theme 下拉框；标题栏主题按钮点击即保存；启动时按设置应用；设置页与标题栏按钮双向同步（`SettingsView.RefreshTheme`）。同步 1.2、1.3、5.6、6.7、7.1 |
| v3.9 | 2026-11-30 | 主题扩散揭幕动画（`e522384`）：新增 `Services/WindowCapture`（`PrintWindow` + GDI 取客户区，后台线程避免死锁）；点击主题按钮时先截旧画面，切换后用偶奇几何 `Path` + `ImageBrush` 挖圆洞，460 ms cubic ease-out 放大到最远角，逐帧改 `EllipseGeometry` 半径；截屏失败时直接切换。同步 1.2、4、7.1 |
| v3.10 | 2026-11-30 | 修复扩散动画（`859a1ca`）：`Path` 显式设窗口尺寸、`Stretch = None`、左上对齐，避免几何包围盒随圆变大导致 `ImageBrush` 重铺、旧画面被放大变形。同步 7.1 |
| v3.11 | 2026-11-30 | 删除主题扩散动画（`63836f1`）：遮罩层方案在真实窗口上仍出现画面缩放，按反馈整体移除，主题切换恢复为即时生效；删除 `Services/WindowCapture.cs`、动画相关方法与未用 using。同步 1.2、4、7.1 |
| v3.12 | 2026-11-30 | Lighting 导航图标改为 EA80（灯泡），`InspectorPage.GetGlyph` 同步；同时修正 v3.7 那次全局替换误把 Lighting 图标改成 E7F4（显示器）的问题 |
| v3.13 | 2026-11-30 | 结构页显示全部与单独选中（`8087b0d`）：`RenderSettings` 新增 `ShowBoneControllers` 与四个 `int?` 选中字段（`SelectedBone`/`SelectedBoneController`/`SelectedAttachment`/`SelectedHitbox`，`null` 表示未选）；`SceneHelperRenderer` 的 `AddBones`/`AddBoneControllers`/`AddAttachments`/`AddHitboxes` 改为接收 `(showAll, selected)`，选中项用青色 `0.2,1,1` 高亮并加十字/中心标记，Show All 关闭时只画选中项；四个 Structure 页统一为 `Show All` 复选框 + 条目下拉框（首项 `None`，`InspectorPageBase.AddEntrySelector`），详情跟随选中；`DocumentView.ShowInspector` 切换页时清掉非当前页的选中；Model Display 页新增 Bone Controllers 开关，关掉某类时同时清掉它的选中；新增 `RenderSettingsTests`（3 项），Rendering 33/33、合计 77 项 |
| v3.14 | 2026-11-30 | Lighting 光源方向与光色（`b046bd2`）：新增 `LightAngles`（水平/垂直角度 ↔ 单位方向向量，夹紧 ±180°/±89°，非有限值与零向量回退 (0, 0)）；Lighting 页把方向改成 Horizontal/Vertical 两个滑条，下方显示角度读数，Direction 行随拖动实时更新；`Light Color` 改为 `ColorPicker`（无 alpha，改完立即重绘），`Ambient Color` 保持只读；`SceneColor` 增加 `Vector3` 与调色器颜色的互转；新增 `LightAnglesTests`（18 项），Rendering 51/51、合计 95 项。同步 1.2、6.5、7.2、10.3、11.2 |
| v3.15 | 2026-11-30 | 去掉滑条下方的角度读数（`986b26e`）：滑条本身已表达位置，删除 `-36.0°` / `28.0°` 两行文本与相关字段，Direction 行继续随拖动更新。同步 7.2 |
| v3.16 | 2026-11-30 | 调色板改为轻量光谱面板（`b901417`）：新增 `Controls/Inspectors/ColorPanel`（`ColorSpectrum` 色相/饱和度 + Brightness 滑条 + 十六进制输入），替换模板沉重的 `ColorPicker`；拖动期间 `ColorChanged` 合并到 30 ms 一次、十六进制文本在停止拖动 250 ms 后刷新、松开鼠标立即写出最终颜色；`SceneColor` 增加 `TryParseRgb`；Scene 页与 Lighting 页改用该面板。实测拖动时 FPS 135–151 → 161–165。同步 7.2、10.3 与 K24 |
| v3.17 | 2026-11-30 | 信息面板字号统一并加大（`67468a7`）：`InspectorPageBase` 新增 `SectionFontSize=14`、`BodyFontSize=13`，键值行行高 18→20、标签列 104→112；分组标题、键值行、复选框、下拉框、滑块标签、按钮统一引用常量，各页硬编码 `FontSize=12` 全部替换；DocumentView 的信息页标题 13→16，形成 16/14/13 三级层次；ColorPanel 的十六进制与 Brightness 标签同步为 13。同步 7.1 |
| v3.18 | 2026-11-30 | Textures 页改为就地回填（`f9c1ce8`）：`Refresh` 先试 `SyncInPlace`（同步名称、标志摘要与 6 个标志复选框）而不清空重建，只有纹理数量或皮肤族引用变化时才走 `Build`；`TextureView` 增加 `Texture` 属性，切页往返后按需重新 `Show` 同一张纹理。修复勾选一个标志时其余选项的勾选动画重播一遍（整页重建导致），同时不再重置贴图视图的平移/缩放，也保留名称框里未提交的输入。10.3 记录 RuntimeId 与截图验证 |
| v3.21 | 2026-12-01 | 结构条目选中跨页保留：删除 `DocumentView.ShowInspector` 里“切换信息页清掉非当前页选中”的代码；骨骼/控制器/附件/碰撞盒的 `Selected*` 与 `Show*` 在切页后保持，三维视图里的高亮不再消失，多类高亮可同时存在；关掉某一类的显示仍由 Model Display 页清除该类选中。同步 1.2、6.5、7.2、10.3 |
| v3.22 | 2026-12-01 | 序列事件编辑与写回（`7ed37a7`）：新增 `Core/Editing/SequenceEventCommands.cs`（改/增/删命令与 `SequenceEventEdit` 校验：选项 63 字节 Windows-1252、帧号限制在序列帧范围内）；`StudioModelWriter` 写回事件表——数量不变时原地改写 76 字节表项，增删时把该序列的整张表追加到文件末尾并更新序列头偏移、文件头 `length`，全部删光只改数量；`SequencesPage` 改为只构建一次、文档变化就地回填，新增事件下拉框、添加/删除按钮与 `Frame`/`Id`/`Options` 编辑器；`SequenceEventCommandsTests`（7 项）与 `SequenceEventWriterTests`（8 项），测试 Core 69/69。同步 重要事项、§1.1/1.2/1.3/1.4/1.5、D1/D14、§5.9、§6.1.1/6.1.2、§7.2、§8.1/8.2、§11.2/11.3、K8 |
| v3.23 | 2026-12-01 | 项目结构整理（`5effcf8`）：App 工程从仓库根移到 `src/HalfLifeModelViewer-Next/`（工程名、程序集名与 exe 名不变；更新 `.slnx` 的 `/src/` 分组、`build/*.ps1` 与 `HalfLifeModelViewer-Next.csproj` 的 `ProjectReference`）；`player.mdl`、`hgrunt.mdl` 收进 `test-models/`，两个测试工程的 `TestPaths` 改为取 `test-models/player.mdl`；`.gitignore` 换成 github/gitignore 的 VisualStudio（C#/.NET）模板（`artifacts/` 由模板覆盖）并只补说明注释；`README.md` 重写为环境要求、目录结构、构建/测试/运行/发布与可编辑范围。D13 同步为「`docs/` 与 `test-models/` 不跟踪、不忽略」。同步 重要事项、§1.1/1.3、D13、§4（结构树）、§5.7、§10.3、§11.1/11.3、K2、§13.1/13.5、§14、Q1 |
| v3.24 | 2026-12-01 | 碰撞盒 Hitgroup 编辑（`b933468`）：新增 `Core/Editing/HitboxCommands.cs` 的 `SetHitboxGroupCommand`（非负整数、Kind = Metadata，`IsValidGroup` 校验）；`StudioModelWriter` 就地写回碰撞盒表（表项 32 字节，Hitgroup 在 +4，只在值不同时动字节；碰撞盒数量与磁盘不一致时拒绝保存）；Hitboxes 页把 Hitgroup 换成数值框，新增只读 `Hitgroup Name`（0–7 映射 GoldSrc 分组），QC 串与名称随修改实时更新，页面改为只构建一次、文档变化只回填数值；`HitboxCommandsTests`（3 项）与 `HitboxWriterTests`（4 项），测试 Core 76/76（共 127 项）。同步 §1.1/1.2/1.3/1.4、§5.9、§6.1.1/6.1.2、§7.2、§8.1/8.2、§10.3、§11.2、§13.6 |
| v3.25 | 2026-12-01 | 关窗未保存提示（`2d96326`）：`MainWindow` 订阅 `AppWindow.Closing`，有未保存标签时取消关闭并弹出 `Unsaved changes`（列出模型名，按钮 `Save All` / `Don't Save` / `Cancel`）；`Save All` 逐个保存、失败时留在窗口并在状态栏报错，`Don't Save` 直接退出，`Cancel` 保留窗口；保存逻辑抽成 `TrySaveTab`，顶栏 Save 与关窗流程共用；防重复弹框（`_closePromptOpen`）与确认标记（`_closeConfirmed`）。同步 §1.2、§5.9、§7.1、§7.4、§10.3 |
| v3.28 | 2026-12-01 | 三维点选与高亮（`f0c5caf`，README 说明见 `6f45b24`）：新增 `Rendering/Scene/ScenePicker.cs`（`ScenePickKind`/`ScenePickHit`；`TryProject`、`DistanceToSegment`、`TryIntersectBox`；点状条目按 6 像素判定、碰撞盒按射线与骨骼空间盒求交，统一按沿射线距离取最先碰到的一项）；`SceneView` 在左键单击且移动不超过 3 像素时反投影拾取，按镜像与模型偏移换到辅助对象所在空间，结果写入 `RenderSettings` 的四个 `Selected*` 并清掉其余三类，点空白清空全部，新增 `PickChanged` 事件；`DocumentView` 收到事件后刷新当前信息页，下拉框与详情跟随高亮；新增 `ScenePickerTests` 9 项，Rendering 60/60、合计 136 项。同时按项目负责人 2026-12-01 的决定缩小范围：WP10（干净机验收）与 WP11（夹具脚本、`TEST_CHECKLIST`、GPU/UI 自动化、干净环境验收）取消，WP12 只保留点选，键盘飞行、F11 全屏、背景图与光照编辑取消；§1.5 优先级改为 WP9 → WP8。同步 头部、§1.1/1.2/1.3/1.4、§6.5、§7.2、§8.1/8.2、§9、§10.3、K18、§14、§16 |
| v3.27 | 2026-12-01 | Q3 定案与分发策略（`f8b3231`）：MSI 固定每用户安装到 `%LOCALAPPDATA%\Programs`，不做每机器安装；不做代码签名，默认分发 Portable ZIP、MSI 作为可选（需要开始菜单与卸载项时）。README 增加「分发建议（未签名）」并修正目录树注释；同步 §1.3、§8.2 WP10、§10.5、§12、§14、Q3 |
| v3.26 | 2026-12-01 | MSI 安装工程（`9f55316`）：新增 `installer/HalfLifeModelViewer.wxs`（WiX v4 架构、WiX 5 构建；`Scope="perUser"` 装到 `%LOCALAPPDATA%\Programs`，开始菜单快捷方式、卸载项、`ARPPRODUCTICON`、随包 `LICENSE.txt`、`MajorUpgrade`、`ARPNOREPAIR`；`Files` 元素收发布目录）；`build-msi.ps1` 传 `-d Version/PublishDir/RepoRoot` 并自动定位 dotnet 全局安装的 wix；README 补 MSI 构建与安装说明。本机安装-启动-卸载回归与 Portable 中文/空格路径验收通过（见 §10.3）；K3 关闭，WP10 剩余干净机验收、代码签名与 Q3 拍板。同步 §1.1/1.2/1.3、§4、§8.1、§10.5、§12、§14、Q3、§16 |
| v3.20 | 2026-11-30 | 保存写回（`1fc23c0`）：新增 `Core/Mdl/StudioModelWriter`（就地补丁写回纹理名称与标志；外部纹理改 `T.mdl`；临时文件 + `File.Replace`）、`MdlSaveException`、`StudioModelDocument.MarkSaved`；`NameDecoder` 改为 `NameCodec` 并加 Windows-1252 编码，同目录资源查找抽到 `ModelFiles` 供加载与保存共用；`RenameTextureCommand.IsValidName` 拒绝不可编码名称；顶栏 Save 按钮 + Ctrl+S，保存成功后清除标题的 `*`，状态栏提示保留 4 秒（失败 8 秒）；About 去掉“只读工具”说明，改为可编辑说明；D1 改为允许写回并新增 D14；`test-models/v_fishrod.mdl` 作为保存测试副本（D13 加入允许的未跟踪项）；测试 Core 54/54（新增 `StudioModelWriterTests` 10 项）。同步 重要事项、§1.2/1.3/1.5、§5.7/5.9、§6.1.1/6.1.2、§7.1/7.3、§8.2、§10.3、§11.2/11.3、K23、§13.5 |
| v3.19 | 2026-11-30 | 单实例与从资源管理器打开（`eaec405`）：新增 `Program.cs` 自己实现入口点（csproj 定义 `DISABLE_XAML_GENERATED_MAIN`），在 `Application.Start` 前判断本次启动的去向；`Services/SingleInstance` 用命名互斥体（`Local\…<目录哈希>`）选主实例、命名管道（`CurrentUserOnly`）转发模型路径，转发的进程以 0 退出，主实例在新标签页打开并 `Activate`/`SetForegroundWindow`；`AppSettings.OpenInNewInstance` + 设置页 `Files → Opening a model from Explorer`（`New tab in the running window` / `New window (separate instance)`），下一次启动生效。新增 §5.8，更新 §1.2/1.3、§5.6、§6.7、§10.3、Q7 |
| v3.29 | 2026-12-05 | 绝对整体变换与 Mirror 迁移：新增 `Core/Editing/ModelTransform.cs`（旋转/缩放/位移 + 缩放部件开关）、`ModelGeometrySnapshot.cs`（加载基线、撤销快照）、`ModelTransformer.cs`（始终从基线重算，重复应用同一目标不累积）、`TransformModelCommand.cs`（每次 Apply 一条可撤销命令），`StudioModelDocument` 保存 `TransformBaseline` / `Transform` 并在命令撤销/重做时同步；`StudioEuler` 提供 GoldSrc 欧拉角与四元数/矩阵互转；`StudioModelWriter` 新增顶点、碰撞盒 Min/Max、序列包围盒写回；`TransformationPage` 重写为 Rotate / Scale / Move 分段 + Apply / Reset Transform，`ModelDisplayPage` 接收 Mirror X/Y/Z 开关。新增 `ModelTransformTests`（7 项）与 `Save_WritesTransform_ThatReloadsFromDisk`，测试 Core 135/135、Rendering 61/61（共 196 项）。同步 README 与 §1.1/1.2/1.3/1.4、§6.7、§8.2 |
| v3.30 | 2026-12-05 | GUI 源码工程改名：`src/HalfLifeModelViewer-Next/` → `src/HalfLifeModelViewer.GUI/`，工程文件 → `HalfLifeModelViewer.GUI.csproj`，`RootNamespace` 与全部 C#/XAML 命名空间、`x:Class` 改为 `HalfLifeModelViewer.GUI`；`.slnx` 工程路径、`build/*.ps1` 的工程路径、README 源码目录同步。**最终产物名保持 `HalfLifeModelViewer-Next`**：`AssemblyName`/exe、窗口标题、`app.manifest`、单实例互斥体与管道名、ZIP/MSI 产物名、MSI 产品名/安装目录/快捷方式/注册表键均未改。解决方案名与仓库目录仍是 `HalfLifeModelViewer-Next` |
| v3.31 | 2026-12-05 | MSI 打包修复：`AppFiles` 已包含发布目录的 `LICENSE.txt`，删除重复的显式 `LicenseFile` 组件与 `ComponentRef`，消除 WIX0369 重复 GUID；`build-msi.ps1` 重新验证通过，产物为 `artifacts/HalfLifeModelViewer-Next-0.1.0-x64.msi` 与对应 Portable ZIP |
| v3.32 | 2026-12-06 | 分发体积与运行时升级：全项目目标框架 `net8.0` → `net10.0`（App 为 `net10.0-windows10.0.19041.0`）；`SceneView.GetPanelNative` 的 `Marshal.QueryInterface` 由 `ref iid` 改为 `in iid`（.NET 10 起该参数是 `in Guid`，否则触发 CS9191，在 TreatWarningsAsErrors 下直接失败）；`Microsoft.WindowsAppSDK` 元包换成 Base/Foundation/InteractiveExperiences/WinUI/Runtime/DWrite 组件包，去掉用不到的 AI/ML（onnxruntime 23.6 MB、DirectML 18.7 MB）、Search、Widgets，省约 53 MB；关闭 `PublishReadyToRun`（启动无可测差异：553 ms 对 567 ms，却让 `Microsoft.Windows.SDK.NET.dll` 56.7 → 24.9 MB，省约 50 MB）；`publish-portable.ps1` 新增 `-Mode SelfContained|FrameworkDependent` 与 `-SevenZip`：精简版目录 40 MB（ZIP 11.2 MB / 7z 6.5 MB，要求 .NET 10 Desktop Runtime 与 Windows App Runtime 2.7），自包含版目录 174 MB（ZIP 70.3 MB）；`build-msi.ps1` 固定用自包含发布。实测 Core 140 + Rendering 74 全部通过，两种形态均能打开 `player.mdl`（119 FPS）。裁剪版（86 MB）因 Vortice/COM 被裁后 Direct3D 初始化失败，确认不可用。同步 §1.1/1.2/1.4、§2 D15、§3、§4、§10.2/10.4、README |
| v4.0 | 2026-12-08 | 版本 0.2.0：性能与可测试性改造。蒙皮按姿态版本去重（每帧 3 次 → 1 次，实测 3.0×）；`IModelCommand.AffectedTextures` + `ModelChangedEventArgs.AffectedTextures` 让单张纹理编辑只重传该纹理（45 纹理模型实测 11.7×，11 纹理 3.6×）；`SkinBatch` 抽为纯函数 `Rendering/Scene/Skinner`。可测性抽层：`Core/Presentation/ModelQcFormat`（QC 串）、`Core/Presentation/MeshComboModel`（下拉框索引）、`Core/Mdl/GroundOffset`（离地偏移）、`Rendering/Device/BufferUpload`（上传 Box）。删除 10 个全库无引用成员（73 行）。测试 214 → 284（新增 QC 格式、网格下拉框、离地偏移、上传范围、不变量、模糊测试、撤销代数律、名称编解码穷举、引用完整性），新增 `bench/` 基准工程与 `docs/BUG_PROPERTY_MAP.md`、`docs/DELETION_AUDIT.md`、`docs/INVARIANTS.md` |
| v4.1 | 2026-12-10 | 启动耗时优化：新增 `Services/StartupProbe`（由 `HLMV_STARTUP_LOG` 环境变量开启，未设置时零开销）与 `bench/startup/measure-startup.ps1`、`capture-window.ps1`；主窗口把不影响首帧的工作推迟到首帧之后（`DeferUntilFirstFrame`：工具栏提示、复制支持、语言按钮文案、标题栏图标、Mica 背景、系统绘制按钮颜色、单实例管道订阅）；`TabView` 改为打开第一个标签时才创建（`CreateTabs`）；`settings.json` 进程内只读一次（`SettingsService` 缓存，`Save` 同步更新）；`ApplyThemeMode` 仅在取值变化时写 `RequestedTheme`，并可推迟系统按钮颜色；`GraphicsDevice` 只在 Debug 构建且挂了调试器时才请求 D3D 调试层；Mica 只在 `MicaController.IsSupported()` 为真时挂上；`ModifiedTabs` 与 `RelocalizeShell` 在 `_tabs` 为空时不碰 `TabView`。窗口外观拆成两段：`backdrop`（图标与 Mica）紧跟首帧，`system-colors`（10 次同步 DWM 调用）走低优先级队列，带模型时让三维视图初始化先跑。Release 自包含版实测（同机交替各 3 轮 × 7 次、取中位数）：空启动窗口出现 374 → 358 ms、首帧 466 → 451 ms；带模型窗口出现 482 → 469 ms、模型首帧 853 → 853 ms（无变化，D3D 建设备与着色器编译本来就在首帧之后）。测试 284/284 通过，构建 0 警告。同步 README「启动耗时」与 `bench/startup/README.md` |
| v4.2 | 2026-12-10 | 外部纹理 `T.mdl` 适配：`StudioModelLoader.ReadTextures` 的触发条件由「`numtextures > 0` 且纹理表偏移为 0」改为「`numtextures <= 0` 或纹理表偏移为 0」，覆盖 studiomdl 的两种外部纹理形态。Sven Co-op 的 `babygarg.mdl` 主文件 `numtextures`/`textureindex`/`texturedata` 与皮肤表三项全是 0，贴图全在 `babygargT.mdl`（`numtextures=20`、`numskinref=20`、`numskinfamilies=1`），旧条件对这类模型永远不成立，因此以前只能显示白模。现在按大小写不敏感查找加载 T 文件的纹理表与皮肤表（`IsExternal = true`）；T 文件缺失或损坏（`MdlFormatException` / `IOException` / `UnauthorizedAccessException`）时给出告警并回退白模（着色器 `Options.x == 0` 时基色纯白）。`StudioModelWriter` 的外部纹理判定同步改为「主文件纹理数量为 0 或纹理表偏移为 0」，编辑 T 模型贴图后保存只写 `T.mdl`、不动主文件。新增 `ModelWithoutTextureTable_LoadsTexturesFromSiblingTFile`、`ModelWithoutTextureTable_MissingTFile_FallsBackToWhiteModel`、`ModelWithoutTextureTable_CorruptTFile_FallsBackToWhiteModel` 与 `Save_ModelWithoutTextureTable_WritesTextureFileOnly`；测试 Core 201/201、Rendering 87/87，构建 0 警告。真实模型实测：带 T 文件 20 张纹理全部解析（`file[0] refs=20`，20 个网格 SkinRef 无一落空，窗口截图见纹理正常），删掉 T 文件后同一模型显示白模。同步 README、§1.2、§5.9、§11.2、`docs/INVARIANTS.md` |
| v4.3 | 2026-12-11 | 分发产物不再生成调试符号：`Directory.Build.props` 增加 Release 段 `DebugType=none` / `DebugSymbols=false`，exe/dll 在编译阶段就不产出 `.pdb`，打包不再依赖 `publish-portable.ps1` 事后删除（脚本保留一次清理作兜底、注释同步）；实测 `dotnet clean -c Release` 后用自包含参数发布到临时目录，得到 462 个文件、0 个 `.pdb`（正式包 463 个，多出的是脚本复制的 `LICENSE.txt`），Debug 配置不受影响，Core 测试 202/202 通过。同步 §10.4 |

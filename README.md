# HalfLifeModelViewer-Next

GoldSrc StudioModel（IDST v10）模型的查看与编辑工具：WinUI 3 桌面应用，D3D11 渲染，
可打开 Half-Life、Counter-Strike 1.6、Sven Co-op 等游戏的 `.mdl`，播放序列、查看 13 个信息页，
在三维视图里勾选 Structure 页对应条目的 `Selectable` 后左键点选骨骼、控制器、附件与碰撞盒，并就地修改纹理名称/标志、序列事件、骨骼控制器、附件与 Hitgroup 后写回原文件。

## 环境要求

- Windows 10 1809 或更高（x64）
- .NET SDK 8 或更高（开发时使用 `10.0.402`；目标框架 `net8.0-windows10.0.19041.0`）
- Visual Studio 2022 17.10+（可选，命令行构建不需要）

## 目录结构

```
HalfLifeModelViewer-Next/
├─ src/
│  ├─ HalfLifeModelViewer-Next/      # WinUI 3 应用（exe 名 HalfLifeModelViewer-Next）
│  ├─ HalfLifeModelViewer.Core/      # MDL 解析、动画、编辑命令、写回
│  └─ HalfLifeModelViewer.Rendering/ # D3D11 渲染、相机、纹理
├─ tests/
│  ├─ HalfLifeModelViewer.Core.Tests/
│  └─ HalfLifeModelViewer.Rendering.Tests/
├─ build/
│  ├─ build.ps1                      # 构建解决方案
│  ├─ publish-portable.ps1           # 自包含 Portable 目录 + ZIP
│  └─ build-msi.ps1                  # MSI 安装包（每用户）
├─ test-models/                      # 测试模型，未跟踪（见下）
├─ docs/                             # 执行文档，未跟踪
└─ HalfLifeModelViewer-Next.slnx
```

`docs/EXECUTION_PLAN.md` 记录当前实现、接口契约、剩余工作与决策，改动前应先读一遍。

## 构建 / 测试 / 运行

```powershell
dotnet build .\HalfLifeModelViewer-Next.slnx -c Debug -p:Platform=x64
dotnet test  .\HalfLifeModelViewer-Next.slnx -c Debug -p:Platform=x64
dotnet run   --project .\src\HalfLifeModelViewer-Next\HalfLifeModelViewer-Next.csproj -c Debug -p:Platform=x64
```

也可以直接用 `build/build.ps1`。构建开启了 `TreatWarningsAsErrors`，任何警告都会失败。

## 发布

```powershell
powershell -ExecutionPolicy Bypass -File .\build\publish-portable.ps1   # 自包含目录 + ZIP
powershell -ExecutionPolicy Bypass -File .\build\build-msi.ps1          # 先发布，再打 MSI
```

产物在 `artifacts/`（已忽略）：

- `artifacts/app-win-x64/HalfLifeModelViewer-Next.exe`：自包含目录，可直接运行
- `artifacts/HalfLifeModelViewer-Next-<version>-win-x64-portable.zip`
- `artifacts/HalfLifeModelViewer-Next-<version>-x64.msi`

### MSI 安装包

- 安装脚本是 `installer/HalfLifeModelViewer.wxs`（WiX v4 架构，用 WiX 5 构建）。
- 构建前需要 WiX CLI：`dotnet tool install --global wix --version 5.*`；装 v7 会要求接受 OSMF 协议，脚本会报错提示。
  没加入 PATH 时脚本会自动找 `%USERPROFILE%\.dotnet\tools\wix.exe`。
- 固定每用户安装到 `%LOCALAPPDATA%\Programs\HalfLifeModelViewer-Next`（文档 Q3 已定），不需要管理员权限；
  带开始菜单快捷方式、卸载项（应用和功能）和随包的 `LICENSE.txt`；模型旁边的 `T.mdl`、序列组与 `settings.json` 不受影响。
- 不装到 `Program Files`、不写机器级位置，也不注册 `.mdl` 关联（Q7）；单实例转发已经可用（见执行文档 §5.8）。

### 分发建议（未签名）

安装包和 exe 都没有代码签名，Windows 会提示「未知发布者」，SmartScreen 也可能拦一次。所以：

- **默认发 Portable ZIP**：解压即用、不留注册表与安装痕迹，升级就是覆盖目录。
- **MSI 作为可选**：需要开始菜单入口、应用和功能里的卸载项时再用；只装到当前用户目录，不需要管理员。
- 以后要正式签名，再决定是否把 MSI 提为默认分发方式。

## 测试模型

测试与手工验收需要模型文件，它们**不纳入版本控制、也不忽略**（见执行文档的 D13），
请自行放到 `test-models/`：

- `test-models/player.mdl`：单元测试必需，缺失时测试抛 `FileNotFoundException`
- 其它 `.mdl`（如 `v_fishrod.mdl`、`hgrunt.mdl`）供手工与自动化冒烟使用

用法：`HalfLifeModelViewer-Next.exe <path-to-model.mdl>`，或直接拖进窗口。

## 可编辑的内容

- 纹理名称（Windows-1252，最多 63 字节）与纹理标志
- 序列事件：帧号、事件编号、选项（最多 63 字节）
- 骨骼控制器：Start、End、Rest、Index（Controller 0–3 / Mouth 0–3）以及驱动的骨骼与轴（Bone / Axis）
- 附件：名称（Windows-1252，最多 31 字节且不与其他附件重名）、所挂骨骼与 Origin；Type 与 Vectors 只读
- 整体变换（Transformation 页）：绝对旋转、绝对缩放（可选择网格、骨骼、碰撞盒、序列包围盒、视点与附件）与绝对位移。
  数值始终相对加载时的模型计算，重复应用同一个值不会累积；每次 Apply 是一条可撤销命令。
  Mirror X/Y/Z 属于显示开关，在 Model Display 页。

Bone Controllers 页的 `Value` 滑条用于实时预览控制器姿态（普通控制器取 Start–End，嘴部取 0–64），只改变当前视图，不写入 `.mdl`。
Attachments 页的名称在回车或失焦时提交，非法名称会回退；Bone 与 Origin 改动即提交。

`Save` / Ctrl+S 就地写回 `.mdl`：固定长度字段原地改写；事件增删时把该序列的事件表追加到
文件末尾并更新序列头与文件头长度。不做整文件重写，也不提供「另存为」。详见执行文档 §5.9。

## 许可

MIT License，见 `LICENSE`。本项目按格式规范重新实现，不包含 Valve 或第三方受限代码。

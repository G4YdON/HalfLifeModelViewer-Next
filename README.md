# HalfLifeModelViewer-Next

GoldSrc StudioModel（IDST v10）模型的查看与编辑工具。WinUI 3 桌面应用，Direct3D 11 渲染，
可打开 Half-Life、Counter-Strike 1.6、Sven Co-op 等游戏的 `.mdl`，播放动画、检查模型数据，并修改部分字段后写回原文件。

> **注意**：本项目是完全 vibe coding 的产物，稳定性和可用性未经严格测试，可能存在问题。

## 功能

- **打开与解析**：文件选择器、拖放、命令行参数或 Ctrl+O；可一次打开多个模型，每个模型一个标签页。从资源管理器打开时
  默认转到已运行实例的新标签页，可在 Settings → Files 中改为新窗口。
  主文件缺少纹理表时会加载同目录的 `<name>T.mdl`，T 文件不存在则按白模显示；也会读取 `<name>01.mdl`
  序列组，直接打开序列组文件时转到主模型。Body Parts 按 `nummodels`/`base` 读取全部子模型，加载问题显示在诊断中。
- **渲染**：纹理、平滑、平面、线框四种模式，可叠加线框；支持遮罩透明、加法混合、铬面球面映射和 FlatShade，
  不透明度、背面剔除、X/Y/Z 镜像、光照与阴影可调。
- **相机**：轨道、自由、第一人称；透视或正交，FOV 可调，加载时自动取景。
- **动画**：播放、暂停、逐帧、时间轴拖动、循环与 FPS 显示；支持 2/4/9 向混合、骨骼控制器和嘴部控制器。
- **场景辅助**：坐标轴、骨骼、附件、视点、碰撞盒、包围盒、裁剪盒、法线、玩家碰撞盒、准星、参考线、地面与背景色。
- **信息页**：共 13 个，分别为 Cameras、Scene、Model Display、Lighting、Model Data、Sequences、Body Parts、
  Textures、Bones、Bone Controllers、Attachments、Hitboxes、Transformation。结构相关页勾选 `Show All` 后，
  可以在三维视图中点击选择骨骼、控制器、附件和碰撞盒，选中项高亮，切换页面后保留。
- **编辑与保存**：可改的字段见下文。Ctrl+Z / Ctrl+Y 撤销或重做，Ctrl+S 保存；关闭前会提示未保存的改动。
- **截图**：F10 把当前画面保存为 BMP，放在模型所在目录。
- **界面**：Mica 背景、自定义标题栏；主题可在跟随系统、浅色、深色之间切换，界面语言支持跟随系统、简体中文和 English，
  另可设置抗锯齿、帧率上限、启动背景色和统计信息显示。
- **资源管理器缩略图**：在 **Settings → Files** 点击 **Register as default for .mdl**（中文界面为「注册为 .mdl 默认打开方式」），
  或在安装时勾选关联任务，把本程序设为 `.mdl` 的默认打开方式后，资源管理器会用
  [GoldSrcModelThumbnailProvider](https://github.com/G4YdON/GoldSrcModelThumbnailProvider) 显示模型缩略图。

## 可编辑的内容

- 纹理：名称、标志，以及 BMP 的导入和导出（支持单张或批量）。
- 序列：名称、FPS、循环、Activity、Activity Weight、Linear X/Y/Z，以及两组混合的轴和起止值；
  事件可增删，也可修改帧号、事件编号和选项。
- 骨骼：名称、Position、PositionScale、Rotation 和 RotationScale。
- 骨骼控制器：Start、End、Rest、Index（Controller 0–3 / Mouth 0–3）、所驱动的骨骼和轴。
  `Value` 只用于预览当前姿态，不写入文件。
- 附件：名称、所挂骨骼和 Origin；Type 与 Vectors 只读。
- 碰撞盒：Hitgroup。
- 模型数据：视点、运动包围盒、裁剪盒和模型 Flags。
- 整体变换：绝对旋转、缩放和位移。缩放可分别作用于网格、骨骼、碰撞盒、序列包围盒、视点和附件；
  数值始终相对加载时的模型计算，重复应用同一个值不会累积。每次 Apply 是一条可撤销命令。
  Mirror X/Y/Z 是显示开关，位于 Model Display 页。

写入模型的改动都可以撤销和重做。保存直接更新原文件，没有「另存为」：定长字段原位改写；新增事件或导入不同尺寸的纹理会把新数据追加到末尾，再更新相关偏移和长度。写入时先保存到同目录的临时文件，再替换原文件。

## 环境要求

- Windows 10 1809 或更高版本（x64）。
- .NET SDK 10 或更高版本（当前使用 `11.0.101`；应用的目标框架为 `net10.0-windows10.0.19041.0`）。
- 构建托管项目、运行单元测试只需要 .NET SDK；构建缩略图组件还需要 Visual Studio 2022 或更新版本的「使用 C++ 的桌面开发」工作负载（x64 MSVC v143 / v145）。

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

也可以直接用 `build/build.ps1`，默认 Debug / x64。构建开启了 `TreatWarningsAsErrors`，出现警告就会失败。

`HalfLifeModelViewer.Core` 负责 MDL 解析、动画、编辑与写回，`HalfLifeModelViewer.Rendering` 负责 D3D11 渲染、相机与纹理，
`HalfLifeModelViewer.GUI` 是 WinUI 3 应用。`third_party/GoldSrcModelThumbnailProvider` 是独立的原生 C++ COM 缩略图组件，版本由子模块固定。

## 发布

运行前需要安装 [Windows App Runtime 2.7](https://learn.microsoft.com/windows/apps/windows-app-sdk/downloads)
（x64，运行 `WindowsAppRuntimeInstall-x64.exe`）；目标机无需安装 .NET。

```powershell
powershell -ExecutionPolicy Bypass -File .\build\publish-portable.ps1
powershell -ExecutionPolicy Bypass -File .\build\build-installer.ps1
```

`publish-portable.ps1` 输出便携目录（`artifacts/app-win-x64/`）和 ZIP，加 `-SevenZip` 可额外生成 `.7z`（需要 7-Zip）；
`build-installer.ps1` 生成 `artifacts/HalfLifeModelViewer-NextSetup-v<version>.exe`，需要 Inno Setup 6.7+。
两个脚本都会构建并带上缩略图组件，首次构建需要联网还原原生依赖。

便携版解压即用，不写注册表。安装程序无需管理员权限，默认安装到 `%LOCALAPPDATA%\Programs\HalfLifeModelViewer-Next`，
会创建开始菜单快捷方式，并默认勾选桌面快捷方式和 `.mdl` 默认关联（同时启用缩略图）。
Windows 已指定其他默认应用时需到系统设置确认，卸载时会清理指向本次安装目录的关联和缩略图注册。

主程序和安装包都未签名，Windows 可能提示「未知发布者」或触发 SmartScreen。

## 参考

本项目参考了 [HalfLifeAssetManager](https://github.com/SamVanheer/HalfLifeAssetManager)。
MDL 数据按 IDST v10 格式规范自行解析与写回，不包含 Valve 或第三方受限代码。

## 许可

MIT License，见 `LICENSE`。

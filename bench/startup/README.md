# 启动耗时测量

两个脚本配合程序内置的启动探针使用：`measure-startup.ps1` 测耗时，`capture-window.ps1`
截窗口画面核对启动后的界面。探针在 `src/HalfLifeModelViewer.GUI/Services/StartupProbe.cs`。

## 探针

未设置环境变量 `HLMV_STARTUP_LOG` 时探针是空操作：不写文件、不订阅渲染事件、不影响启动。
设置后每个阶段追加一行「阶段、距进程创建毫秒、距上一阶段毫秒」，因此包含第一次标记之前
的 CLR 与运行时初始化时间。

空启动的阶段顺序：

`main` → `single-instance` → `app-language` → `app-ctor` → `app-resources` →
`app-config` → `launched` → `window-ctor` → `window-xaml` → `window-chrome` →
`bar-extend` → `bar-set` → `bar-padding` → `theme-set` → `bar-theme` →
`window-titlebar` → `section-selected` → `window-ready` → `activated` →
`window-loaded` → `first-frame` → `backdrop` → `system-colors`

带模型时另有 `model-load-start`、`model-load-end`、`view-built`、`view-load-start`、
`view-scene`、`view-inspector`、`view-load-end`、`view-loaded`、`window-built`，以及首帧
之后的 `scene-init`、`d3d-device`、`d3d-swapchain`、`d3d-renderers`、`scene-graphics`、
`scene-first-render`。`backdrop`、`system-colors` 与 `scene-*` 在 `first-frame` 之后，
属于被推迟的工作，不该算进首帧耗时；`system-colors` 走低优先级队列，带模型时会落在
`scene-first-render` 之后，好让三维视图先初始化。

## 用法

```powershell
# 发布（测量必须用发布产物，Debug 的代码生成不可比）
dotnet publish .\src\HalfLifeModelViewer.GUI\HalfLifeModelViewer.GUI.csproj -c Release -r win-x64 `
  --self-contained true -p:WindowsAppSDKSelfContained=true -p:Platform=x64 -o .\artifacts\startup\cur

# 空启动
pwsh -File .\bench\startup\measure-startup.ps1 -Exe .\artifacts\startup\cur\HalfLifeModelViewer-Next.exe -Runs 11

# 带模型启动（结束点换成 scene-first-render）
pwsh -File .\bench\startup\measure-startup.ps1 -Exe .\artifacts\startup\cur\HalfLifeModelViewer-Next.exe `
  -Runs 11 -File .\test-models\player.mdl

# 截一张启动后的画面（核对标题栏、侧栏选中项、信息面板）
pwsh -File .\bench\startup\capture-window.ps1 -Exe .\artifacts\startup\cur\HalfLifeModelViewer-Next.exe `
  -File .\test-models\player.mdl -Out .\artifacts\shots\model.png
```

## 注意事项

- 每次运行前脚本会结束同名进程：第二个实例会走单实例转发直接退出，测出来的数没有意义。
- 第一个样本常被文件缓存拖慢，看中位数；对比两个构建时交替跑多轮（例如 A、B、A、B 各 3 轮）。
- 这里测到的是热启动。真正的冷启动（重启后首次）只能重启机器再测，数值明显更高，
  且主要由磁盘读取与系统缓存决定，与代码改动关系不大。
- 带模型时 `d3d-device`、`d3d-renderers` 发生在首帧之后：窗口先出现，模型随后渲染。

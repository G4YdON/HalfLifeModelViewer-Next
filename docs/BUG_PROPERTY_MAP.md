# Bug → 可执行性质 映射表

> 生成方式：只读分析。`git log --oneline`（116 个提交）→ 关键词筛选（修复 / 修正 / 错误 / 崩溃 / 越界 / 错位 / 闪烁 / 避免 / bug）→ 逐个 `git show <sha>` 读 diff → 回读 `docs/EXECUTION_PLAN.md` §6.1.1 / §6.3 / §6.5 与 `src/`、`tests/` 现状。
> 唯一写入的文件是本文件；`src/` 与 `tests/` 未做任何改动。
> 基线：`main` @ `d15a963`，工作区另有未提交改动（见 §1.3 的说明）。

---

## 1. 摘要

### 1.1 统计

| 项 | 数量 |
|---|---|
| 全部提交（`main`） | 116 |
| 判定为 bug 修复的提交 | **26**（23 个以修 bug 为主体的提交 + 3 个内嵌在功能提交里的修复） |
| 已有 xUnit 断言覆盖 | **5**（其中 2 个只覆盖了修复的一半） |
| 目前没有性质测试保护 | **21** |

### 1.2 五个已有覆盖的提交

| sha | 覆盖测试 |
|---|---|
| `58b8407` | `TriangleDecoderTests.PlayerModel_UvCoordinates_FitTextureBounds`（`tests/HalfLifeModelViewer.Rendering.Tests/TriangleDecoderTests.cs:77`）+ 同文件 `:30` 的纹素断言 |
| `df439a1` | `AnimationTests.LookIdle_FirstFrame_MatchesReferencePose`（`tests/HalfLifeModelViewer.Core.Tests/AnimationTests.cs:138`）——只覆盖采样步长，**没覆盖**离地偏移 |
| `c3d71c7` | `AnimationTests.DefaultControllerInput_UsesNeutralAngle`（`AnimationTests.cs:170`） |
| `835ab18` | `FrameRateLimiterTests`（`tests/HalfLifeModelViewer.Rendering.Tests/FrameRateLimiterTests.cs`，4 项） |
| `2fe21ce` | `SkinnerTests.Skin_IdentityBone_OnlyScaleUv_AndKeepsPositionAndNormal`（`tests/HalfLifeModelViewer.Rendering.Tests/SkinnerTests.cs:44`）——只覆盖"UV 归一化"，没覆盖采样器平铺；且该测试文件目前**未提交**（`git status` 显示 `??`） |

### 1.3 分析前必须知道的两个约束

1. **测试工程没有引用 GUI 工程。** `tests/HalfLifeModelViewer.Core.Tests` 只引用 `Core`，`tests/HalfLifeModelViewer.Rendering.Tests` 只引用 `Rendering`。所以 26 个提交里凡是改在 `src/HalfLifeModelViewer.GUI/**` 的修复（约一半），现有工程结构下**不可能**直接被 xUnit 断言。下文的"建议性质"对这类修复一律标注 **[需抽层]**：必须先把逻辑从 `Control` / `Page` 里提取成 `Core` 或 `Rendering` 的纯函数，才谈得上测试。`ScenePicker`、`LightAngles`、`Skinner`、`FrameRateLimiter`、`InspectorFormat` 之外，GUI 层目前几乎没有可测的纯函数。
2. **工作区有未提交改动。** `git status` 显示 `SceneRenderer.cs`、`SceneView.xaml.cs`、`MainWindow.xaml.cs`、`ModelChangeKind.cs` 等被修改，`Skinner.cs`、`SkinnerTests.cs`、`bench/` 未跟踪。本文按**工作区当前内容**判断"现在是否被覆盖"，并在受影响处显式标注。

---

## 2. 总表

| # | sha | 标题（简） | 层级 | 性质测试 |
|---|---|---|---|---|
| 1 | `967c0a6` | 测试夹具改用 `Directory.Build.props` 定位仓库根 | 测试基建 | ❌ 无（本身即测试基建） |
| 2 | `58b8407` | 修正 studio UV 缩放错误 | Rendering | ✅ 有（全） |
| 3 | `bbb2070` | 修正导入模型贴图呈纯色色块 | Rendering+HLSL | ❌ 无 |
| 4 | `df439a1` | 修复动画采样步长 + 按序列包围盒离地 | Core+Rendering+GUI | ⚠️ 半有 |
| 5 | `c3d71c7` | 修正骨骼控制器默认值为中性角度 | Core | ✅ 有（全） |
| 6 | `0450142` | 修正 Attachment/Hitbox 的 QC 串格式 | GUI | ❌ 无 [需抽层] |
| 7 | `e7e759f` | 修复拖入文件时重复打开多个标签页 | GUI | ❌ 无 |
| 8 | `a0adbf4` | 关闭标签前切换到相邻标签避免空白闪烁 | GUI | ❌ 无 |
| 9 | `65303cf` | 切换标签保留三维资源、避免反复切换 | GUI | ❌ 无 |
| 10 | `2fe21ce` | 修复普通贴图平铺 | Rendering | ⚠️ 半有（测试未提交） |
| 11 | `a2186e8` | 修复空窗口右侧拖放 | GUI | ❌ 无 |
| 12 | `c9ab594` | 修复 Textures 页下拉框越界崩溃 | GUI | ❌ 无 [需抽层] |
| 13 | `8de5e61` | 修复主题扩散动画旧画面被放大 | GUI | ❌ 无（代码已被删除） |
| 14 | `10409e5` | 修正 Lighting 图标被误改 | GUI | ❌ 无 [需抽层] |
| 15 | `46d32b6` | 重构侧边栏布局消除收起后空白 | GUI/XAML | ❌ 无 |
| 16 | `e85f39c` | 修正收起后空白区域与快捷键提示 | GUI/XAML | ❌ 无（已被 15 取代） |
| 17 | `a44c95b` | 修正时间轴不贴底（R18） | GUI/XAML | ❌ 无 |
| 18 | `18b9a8e` | 调色板改为轻量光谱面板，消除掉帧 | GUI | ❌ 无 |
| 19 | `4b406be` | Textures 页就地回填 | GUI | ❌ 无 |
| 20 | `28e161b` | 修复 flags 叠排与导入/导出按钮回调越界 | GUI | ❌ 无 [需抽层] |
| 21 | `6ff111c` | 修复 MSI 中 LICENSE.txt 重复打包 | installer | ❌ 无 |
| 22 | `835ab18` | 修复帧率上限受合成节拍量化 | Rendering | ✅ 有（全） |
| 23 | `365cc1a` | 按参考查看器修正 FLATSHADE/FULLBRIGHT | Rendering+HLSL | ❌ 无 [需抽层] |
| 24 | `dafa36d` | （内嵌）合成交换链不支持 `SetMaximumFrameLatency` | Rendering | ❌ 无 |
| 25 | `36d8e24` | （内嵌）像素着色器未绑定常量缓冲 | Rendering | ❌ 无 |
| 26 | `ab2ba0f` | （内嵌 R15）`UpdateSubresource` 未指定 Box 越界读 | Rendering | ❌ 无 [需抽层] |

---

## 3. 逐条分析

### 3.1 核心渲染 / 数据层

#### `58b8407` 修正 studio UV 缩放错误 ✅ 有覆盖

- **根因**：GoldSrc 三角形命令里的 `short s/t`（`mstudiomesh_t` 命令流 +2/+3 位置）**本来就是纹素坐标**，但 `TriangleDecoder` 里留了一个 `TexCoordScale = 1f/64f` 并乘了上去（注释写"GoldSrc 的 UV 以 1/64 纹素为单位"，是错的）。结果是所有 UV 被压进纹理左上角 64 纹素见方的区域，花纹错乱。
- **可执行性质**：
  > 对任意 `StudioMesh` m 与引用它纹理 t，`Decode(m)` 的每个顶点满足 `0 ≤ TexCoord.X ≤ t.Width ∧ 0 ≤ TexCoord.Y ≤ t.Height`，且 `TexCoord` 等于命令流里的原始 short 值（不做任何比例缩放）。
- **现状**：`TriangleDecoderTests.PlayerModel_UvCoordinates_FitTextureBounds` 用 `player.mdl` 全量遍历 body part / sub model / mesh 断言了范围；`Strip_DecodesTriangles_WithFlippedWinding` 断言了原始纹素 `(0, 64)`。**已覆盖。**

#### `bbb2070` 修正贴图呈纯色色块 ❌ 无覆盖

- **根因**：两个独立缺陷。(a) 铬面纹理（`STUDIO_NF_CHROME`）在模型文件里的三角形 UV 恒为 `(0,0)`——参考实现靠**视线相关球面映射**现算 UV；旧 `PSMain` 直接采样 `input.TexCoord`，整块表面只取到同一个纹素，于是显示成纯色块（`player.mdl` 约 42% 三角形受影响）。(b) 同一文件里 `lambert = dot(normal, normalize(-LightDirection))` 把光照方向取了负，正面偏暗。
- **可执行性质**：
  > 对任意两个"铬面"三角形，若其视图空间法线不共线，则由球面映射得到的 UV 不相等（映射不是常函数）；且对任意法线 n 与光照方向 L，`lambert(n, L)` 关于 `n·L` 单调递增（`n` 对准光源时取最大值）。
- **现状**：无。着色分支写在 `Model.hlsl`，CPU 侧只有 `batch.Chrome` 一个 bool（`SceneRenderer.cs:508`），没有可断言的纯函数。**[需抽层]** 才可测：把 `ChromeUv(viewNormal)` 与 `Lambert(normal, lightDir)` 提成 `Rendering` 的静态函数。

#### `df439a1` 修复动画采样步长 + 按序列包围盒离地 ⚠️ 半有覆盖

- **根因**：(a) `mstudioanimvalue_t` 是 **2 字节**——`valid`/`total` 放在值与"下一段"复用同一 16 位空间里；`BoneAnimator` 却写 `AnimationValueSize = sizeof(int)`（4 字节）。所有 `cursor + k * AnimationValueSize` 的偏移都翻倍推进，采样落到相邻记录上，姿态完全错乱。(b) 序列动画把模型原点放在身体中心，渲染时没有抬回地面，模型沉进 `Z=0` 平面。
- **可执行性质**：
  > (a) 对 `player.mdl` 的每条序列、每一帧，`BoneAnimator.Evaluate` 输出的骨骼平移必须等于参考实现的固定基准值（采样步长错了会立即失败）。
  > (b) 对任意序列 s，模型整体偏移满足 `offset = (0, 0, -s.BoundsMin.Z)`，即变换后所有顶点 `Z ≥ 0` 且最低点与地面相切。
- **现状**：(a) 已覆盖——`AnimationTests.LookIdle_FirstFrame_MatchesReferencePose`（`AnimationTests.cs:138`）钉死了 `Bip01` / `Bip01 L Hand` / `Bip01 Head` / `Bip01 R Foot` 四个平移值，注释明写"采样步长一旦出错（例如把 mstudioanimvalue_t 当成 4 字节），这里会立即失败"。**(b) 完全没覆盖**：`offset` 的计算在 `SceneView.GetModelOffset()`（`Controls/SceneView.xaml.cs:525`）里，是 GUI 私有方法，GUI 不可测；`Rendering` 侧只有 `SceneRenderer.SetModelOffset`（`:266`）接收现成向量。**[需抽层]** 到 `Core` 或 `Rendering`。

#### `c3d71c7` 修正骨骼控制器默认值为中性角度 ✅ 有覆盖

- **根因**：`PoseInputs.Controller0..3` 是不可空 `byte`，未指定时默认 0 → 经 `t = raw/255` 映射后落在 `Start`（`player.mdl` 的脊柱控制器是 ±30°，即 −30°），每根受控骨骼都多转 −30°，模型整体扭转。参考实现用 `SetController(i, 0)` 表示"角度 0"，对应字节 `255 * (0 - Start) / (End - Start)`（±30° 时为 127）。
- **可执行性质**：
  > 对任意 `StudioBoneController` c，未显式给输入时取用的字节 b 满足 `c.Start + b/255 * (c.End - c.Start) ≈ 0`（即反解出的角度为中性值），且 `b = clamp(255 * (0 - c.Start) / (c.End - c.Start), 0, 255)`；对 `Start == End` 的退化区间返回 0 而不是除零。
- **现状**：已覆盖——`AnimationTests.DefaultControllerInput_UsesNeutralAngle`（`AnimationTests.cs:170`）断言"默认姿态 == 显式 127 的姿态"且"≠ 原始字节 0 的姿态"。实现见 `BoneAnimator.cs:254 / :300`。**边界情形（`Start == End`、`Loop` 型控制器）仍未单独断言**，`NeutralControllerValue` 的 `MathF.Abs(span) < 1e-4f` 分支没有测试。

#### `2fe21ce` 修复普通贴图平铺 ⚠️ 半有覆盖

- **根因**：`58b8407` 把 UV 改成纹素坐标后，`CreateBatch` 在**创建时**乘了 `1/Width, 1/Height`，但 `SkinBatch` 每次重蒙皮时又用原始 `vertex.TexCoord` 重写顶点缓冲——于是任何一次姿态变化都会把纹素坐标塞回 GPU，采样器是 `LinearWrap`，纹素坐标 > 1 就平铺成马赛克。修法是把归一化比例 `UvScale` 存在 `MeshBatch` 上，两条路径共用。
- **可执行性质**：
  > 对任意顶点 v、任意骨骼矩阵 M，蒙皮输出的 `TexCoord` 恒等于 `v.TexCoord * (1/Width, 1/Height)`，与"是否发生过重蒙皮"无关；等价地：蒙皮结果只依赖 `(v, M, UvScale)`，不依赖批次创建顺序或姿态版本。
- **现状**：半覆盖。`SkinnerTests.Skin_IdentityBone_OnlyScaleUv_AndKeepsPositionAndNormal`（`SkinnerTests.cs:44`）断言了 UV 乘以 `UvScale`，`Skin_IsPointwise_EachVertexDependsOnlyOnItsOwnBone`（`:17`）断言了逐顶点独立性——两者合起来正好是上面这条性质。但 **`SkinnerTests.cs` 与 `Skinner.cs` 目前都还是未跟踪文件**（`git status` 的 `??`），所以严格说"仓库里没有已提交的保护"。采样器平铺行为（`LinearWrap`）本身没有任何测试。

#### `365cc1a` 修正 FLATSHADE / FULLBRIGHT 着色 ❌ 无覆盖 [需抽层]

- **根因**：`FLATSHADE` 与 `FULLBRIGHT` 是**贴图标志**，但旧代码在 `TextureShaded` 模式下用 `flatShade = wireframe || mode == FlatShaded || (batch.FitsFlatShade && mode == TextureShaded)` 让带标志的贴图**无条件**走平面着色（哪怕根本没采样它），`FULLBRIGHT` 干脆完全没参与。参考查看器的语义是：标志只在该贴图真正被采样时生效；FULLBRIGHT 不参与光照，FLATSHADE 用"环境光 + 0.8 倍平行光再按总量压缩"。
- **可执行性质**：
  > 对任意渲染模式 M、任意纹理标志集合 F、任意 `useTexture`，
  > `shading(M, F, useTexture)` 选择的分支只由 `(M == TextureShaded, useTexture, F 中对应位)` 三者共同决定：`wireframe` 或 `M == FlatShaded` 时恒为平面着色路径；否则仅当 `useTexture ∧ F ⊃ FLATSHADE` 时走平面贴图路径；`useTexture ∧ F ⊃ FULLBRIGHT` 时输出的 `lighting` 恒为 `(1,1,1)`（不与法线、光照方向相关）。
- **现状**：无。分支写在 `Model.hlsl:81–95` 与 `SceneRenderer.cs:431–443`，后者是实例方法且要 `IDeviceContext`。**[需抽层]**：把 `(useTexture, flatShade, chrome, flatShadeTexture, fullBrightTexture)` 的计算提成纯函数 / `record`，就能在 `Rendering.Tests` 里表驱动断言。

#### `28e161b` 修复 Model Data flags 叠排 + 导入/导出按钮回调越界 ❌ 无覆盖 [需抽层]

- **根因**：两个独立缺陷（同一提交）。
  (a) `ModelDataPage.AddFlagChecks` 建了 2 列 `ColumnDefinitions` 但**没有建任何 `RowDefinition`**；`Grid.SetRow(check, i/2)` 写到隐式行上，隐式行在 `Measure` 前高度为 0，结果 11 个复选框全挤在第 0 行叠排。
  (b) `TexturesPage.AddTextureIoButtons`（`TexturesPage.cs:541` 附近）写的是 `button.Click += async (_, _) => await actions[i].Action();`——`i` 是 **`for` 循环变量**（整个循环共用一个变量，只有 `foreach` 才是每次迭代新建），闭包捕获的是变量本身，回调真正执行时 `i == actions.Length`，`actions[4]` 越界抛 `IndexOutOfRangeException`。
- **可执行性质**：
  > (a) 对任意 `n` 个复选项排成 2 列，`Grid.RowDefinitions.Count == ceil(n/2)`，且任意两个复选框的 `(Row, Column)` 不同。
  > (b) 对每个下标 `i`，第 `i` 个按钮的 `Click` 处理器被执行时调用的是 `actions[i]`（而不是 `actions.Length`）。
- **现状**：无。(a) 是 XAML 布局，(b) 在 `TexturesPage` 内部。**[需抽层]**：(b) 可以抽成 `static void WireActions(IReadOnlyList<T> actions, Action<int, T> wire)` 之类的纯函数后断言捕获语义；(a) 可以抽成 `static (int Row, int Column) CellOf(int index, int columns)`。

#### `6ff111c` 修复 MSI 中 LICENSE.txt 重复打包 ❌ 无覆盖

- **根因**：`<ComponentGroup Id="AppFiles"><Files Include="$(var.PublishDir)\**" /></ComponentGroup>` 已经用通配把发布目录里的 `LICENSE.txt` 收进组件组（`publish-portable.ps1` 会把根目录 `LICENSE` 复制成 `LICENSE.txt`），但 `installer/HalfLifeModelViewer.wxs` 里**又**声明了一个独立 `<Component Id="LicenseFile" Guid="*">` 指向 `$(var.RepoRoot)\LICENSE` 并 `Name="LICENSE.txt"`，同一个目标文件被两个组件（其中一个是自动 GUID）打包 → WIX0369 / 组件冲突。
- **可执行性质**：
  > 对 `.wxs` 里所有 `File` 声明，按 `(Directory, Name)` 归并后每个键恰好出现一次；即 `LicenseFile` 组件存在时 `AppFiles` 的 `Files` 通配不得再覆盖同名目标。
- **现状**：无。`tests/` 里没有任何 `.wxs` / installer 相关断言（`grep wxs\|Wix tests/` 为空）。可加一个解析 `installer/HalfLifeModelViewer.wxs` 的 XDocument 测试——不需要 WiX 工具链。

### 3.2 动画 / 帧循环

#### `835ab18` 修复帧率上限受合成节拍量化 ✅ 有覆盖

- **根因**：旧判断是 `if (now - _lastPresentedTime < minInterval) return;`，`_lastPresentedTime` 每次绘制都被重置为"现在"。当合成节拍（165 Hz ≈ 6.06 ms）**短于**目标间隔（144 FPS ≈ 6.944 ms）时，下一拍永远差一点点够不着间隔 → 被丢；再下一拍才够 → 呈现。于是每两拍才画一帧，144 上限退化成 82、30 上限退化成 27。修法是改成**累计额度**：`_budget += now - _lastTick`，够 `1/limit` 才画，并保留跨节拍余量（最多留一个间隔），另加 `min(1 ms, 0.1 * interval)` 的容差。
- **可执行性质**：
  > 对任意显示器刷新率 `r ∈ {60, 144, 165, 240}` 与任意上限 `L`，用固定节拍 `1/r` 驱动 N 秒，实测帧率 `f` 满足 `min(r, L) - 1 ≤ f ≤ min(r, L) + 1`，且 `L = 0` 时 `f == r`；对抖动节拍（相邻间隔 6.36 / 5.76 ms 交替）`f` 仍落在 `[L-1, L+1]` 而不是腰斩。
- **现状**：已覆盖——`FrameRateLimiterTests` 的 4 个测试：`AverageRateReachesLimitWhenRefreshAllows`（8 组 Theory）、`RateNeverExceedsRefreshRate`（3 组）、`UnlimitedLimitRendersEveryTick`、`JitteredTicksDoNotDropToHalfRate`。实现见 `src/HalfLifeModelViewer.Rendering/FrameRateLimiter.cs:30`。**未覆盖的边界**：`Reset()` 之后连续补帧的上限（注释说"最多多留一个间隔，避免恢复渲染后连续补帧"，没有断言）。

#### `ab2ba0f`（内嵌 R15）`UpdateSubresource` 未指定 Box 导致越界读 ❌ 无覆盖 [需抽层]

- **根因**：D3D11 的 `UpdateSubresource` 在 `pBox == null` 时按**整个资源大小**从源指针复制，而 `EnsureBuffer` 分配的辅助线缓冲带增长余量（capacity > 实际顶点数）。源 `Span` 只覆盖 `count` 个顶点，D3D 却按 capacity 字节去读 → 越界读已被回收的托管数组 → GC 压缩后崩溃。修法是显式构造 `Box(0,0,0, bytes,1,1)` 限定本次写入范围。
- **可执行性质**：
  > 对任意 `ReadOnlySpan<T>` 源与任意 `capacity ≥ count` 的目标缓冲，上传字节数 `bytes` 恒等于 `count * sizeof(T)` 且 `bytes ≤ capacity * sizeof(T)`；`count == 0` 时不上传。
- **现状**：无。`UploadVertices`（`SceneHelperRenderer.cs:792`）是 `private static unsafe`，要 GPU 上下文才能跑。**[需抽层]**：把 `Box` 的计算抽成 `static Box UploadBox<T>(int count)` 就能纯 CPU 断言；真正的越界读只能靠 GPU 层测试。
- ⚠️ 需要留意：同一原则在 `SceneRenderer.DrawPrepared` 里**没有**照做——`context.UpdateSubresource(batch.SkinnedVertices, batch.VertexBuffer)`（`SceneRenderer.cs:456`）仍然是省略 `pBox` 的重载。目前 `SkinnedVertices` 与 `SourceVertices` 同长、缓冲按同长创建，所以暂时安全，但这是同一个坑的第二次踩点。

#### `dafa36d`（内嵌）合成交换链不支持 `SetMaximumFrameLatency` ❌ 无覆盖

- **根因**：`CreateSwapChainForComposition` 创建的交换链不支持 `IDXGISwapChain2::SetMaximumFrameLatency`（返回 unsupported HRESULT），旧代码无脑调用后把失败当成致命错误；同时"手工函数指针调用 `SetSwapChain`"会阻塞 UI 线程。修法是删掉这个调用（帧延迟交给 XAML 合成器），改用经典 COM 互操作 `ISwapChainPanelNative.SetSwapChain`。
- **可执行性质**：
  > `SwapChainTarget.Create` 对支持的 sample count 集合 `{1,2,4,8}` 中的任意值都必须成功返回，且不得调用已知不被合成交换链支持的 `SetMaximumFrameLatency`。
- **现状**：无（`SceneRendererTests` 之类根本不存在，所有 D3D 相关代码都没有测试——`§11.2` 明确写了"没有 GPU/UI 自动化测试"）。这是**长期缺口**，不是这条提交的疏漏。

#### `36d8e24`（内嵌）像素着色器未绑定常量缓冲 ❌ 无覆盖

- **根因**：`Render()` 里只调了 `VSSetConstantBuffer(0, _constantBuffer)`，漏了 `PSSetConstantBuffer`。像素着色器读到的 `FrameConstants` 全是 0 → `Options.x == 0` 表示"不用纹理"，`LightColor/AmbientColor` 全零 → 无纹理 + 全黑光照。同时蒙皮必须在 GoldSrc 空间完成后才转 D3D，否则法线变换错。
- **可执行性质**：
  > 对任意渲染路径（主绘制 / 线框叠加 / 辅助对象），在 `DrawIndexed` 之前，像素着色器阶段 `b0` 槽位绑定的必须是本帧已上传的常量缓冲（非 null，且与顶点阶段同一实例）。
  > 蒙皮不变量：`Skin(v, M).Position` 在 GoldSrc 空间计算，D3D 转换只发生在最终写入 / 投影阶段。
- **现状**：无。蒙皮那一半现在由 `Skinner` + `SkinnerTests` 间接保证（`Skin_TranslationBone_MovesPositionByTranslationOnly` 等），但"常量缓冲已绑定"是纯 GPU 管线不变量，没有测试。可以作为**代码审查清单项**而不是 xUnit 性质——除非引 D3D 调试层 / WARP 截图测试。

### 3.3 标签页 / 拖放 / 生命周期（全部为 GUI，均无覆盖）

#### `e7e759f` 修复拖入文件时重复打开多个标签页 ❌ 无覆盖

- **根因**：一次拖放会沿视觉树冒泡。`DragOver` / `Drop` 被绑在**多个嵌套元素**上（`DocumentView` 自己的 `Grid`、信息面板、三维视图、外层 `MainWindow.Root`），而处理器里没有 `e.Handled = true`，于是一次拖放被 N 个处理器各处理一遍 → N 个重复标签页。
- **可执行性质**：
  > 对任意拖放目标（窗口根 / 占位区 / 文档区）与任意 `.mdl` 路径集合 P，一次 `Drop` 事件结束后新增标签数恰为 `|P|`（不因冒泡重复），且每个路径只打开一次。
- **现状**：无。修法是在 4 个处理器里各补一行 `e.Handled = true`（`DocumentView.xaml.cs:495,506`；`MainWindow.xaml.cs:1062,1073`）。这是 XAML 路由事件，xUnit 无法直接驱动。**[需抽层]** 可把"待打开的路径 → 是否已打开过"的**幂等判断**抽成 `Core` 的纯函数（例如 `OpenPlan.Coalesce(paths, alreadyOpen)`），但目前 `MainWindow.OpenModel` 不做去重，语义是"同一模型重复打开得到多个标签"（`EXECUTION_PLAN.md` §1.3 明列为已知限制），所以这条性质的正确表述只能是"一次拖放不因冒泡而重复"，不是"同一路径只开一个标签"。

#### `a0adbf4` 关闭标签前切换到相邻标签避免空白闪烁 ❌ 无覆盖

- **根因**：关闭当前选中的标签时，代码先把该标签的 `DocumentView` 卸载、交换链释放，**此时它仍是 `Tabs.SelectedItem`**。交换链释放后合成器会先呈现一帧空白背景，用户看到闪白。修法是先 `Tabs.SelectedItem = 相邻标签`（没有相邻就切到占位区），再释放。
- **可执行性质**：
  > 对任意标签集合 T（`|T| ≥ 1`）与任意被关闭的当前标签 t，关闭流程中 `Tabs.SelectedItem` 从未指向一个已释放的 `DocumentView`；等价地：任意一帧呈现的交换链都属于当时仍然存活的标签。
- **现状**：无（`MainWindow.xaml.cs:580–593`）。这是渲染帧时序，只能靠 UI 自动化 / 截帧验证，单元测试做不了。

#### `65303cf` 切换标签保留三维资源、避免反复切换 ❌ 无覆盖

- **根因**：`SceneView.OnUnloaded` 走 `Shutdown()`，把交换链与渲染器全释放；`OnLoaded` 重建。切走再切回时，新交换链在第一帧 `Present` 之前是空的 → 空白帧闪烁。另外一次打开多个文件时每个文件都 `Tabs.SelectedItem = item`，导致逐个切换、反复重建。修法：`PauseRendering` / `ResumeRendering` 只摘挂 `CompositionTarget.Rendering`，资源保活，恢复时立即 `RenderFrame()` 补一帧；打开多文件时只激活第一个。
- **可执行性质**：
  > (a) 对任意"切走 → 切回"序列，`SceneView` 的交换链实例在切换前后是同一个（资源未被释放），且切回后第一帧立即有内容。
  > (b) 一次打开 n 个文件时，`OpenModel(activate: true)` 被调用的次数恰为 1（其余为 `false`），最终只有第一个成功打开的标签处于选中态。
- **现状**：无。(a) 由 `SceneView.xaml.cs:725–800` 的 `PauseRendering/ResumeRendering` 实现；(b) 是 `MainWindow.OpenModel(path, activate)` 的调用约定。两者都是 GUI。**(b) 的半条性质可以测**：如果 `activate` 逻辑抽成 `Core` 的 `OpenBatch` 类型（记录"第一个成功者激活"），就可以在 `Core.Tests` 里表驱动断言。

#### `a2186e8` 修复空窗口右侧拖放 ❌ 无覆盖

- **根因**：放拖放处理器的元素是"占位区 Grid"和 `DocumentView`，而窗口右侧那片空白属于外层 `Grid Grid.Row="1"`，它**没有** `AllowDrop`，于是文件拖到右侧根本没有 `DragOver`，系统显示禁止图标、`Drop` 不触发。修法是给那一行 `Grid` 补 `AllowDrop="True"` + `DragOver` + `Drop`。同一提交顺手删掉了自定义 `DragUIOverride.Caption`，改用系统原生提示。
- **可执行性质**：
  > 对窗口客户区内的任意点 p（排除标题栏与状态栏），`p` 处的命中元素链上至少存在一个 `AllowDrop == true` 且挂了 `Drop` 处理器的元素；且拖入 n 个 `.mdl` 后新增标签数恰为 `n`。
- **现状**：无。纯 XAML 结构，只能 UI 自动化。可做的最接近的静态断言：解析 `MainWindow.xaml`，断言承载 `TabView` 的那个 `Grid` 带 `AllowDrop="True"`——和 `6ff111c` 的 `.wxs` 断言同一类"解析 XAML 做结构不变量"的做法。

#### `c9ab594` 修复 Textures 页下拉框越界崩溃 ❌ 无覆盖 [需抽层]

- **根因**：`FillMeshCombo` 无条件写 `combo.SelectedIndex = _meshIndex < 0 ? allIndex : _meshIndex;`，而 `allIndex = _meshes.Count` 只有在 `_meshes.Count > 1` 时才真的 `Items.Add("All")`。当贴图只被 **1 个网格**引用时，`Items.Count == 1`，`SelectedIndex` 被设成 1 → `ComboBox` 抛 `ArgumentException`（"Value does not fall within the expected range"），UI 线程无处理器 → 进程直接退出。打开不同模型后点 Textures 页必然复现。修法：只有 `hasAll` 时才用 `allIndex`，否则落到 0；并补 `Application.UnhandledException` + `error.log`（`Services/ErrorLog.cs`）。
- **可执行性质**：
  > 对任意网格数 `n ≥ 0` 与任意 `meshIndex ∈ {-1} ∪ [0, n)`，下拉框填充后满足 `0 ≤ SelectedIndex < Items.Count`；并且当 `n == 1` 时 `Items.Count == 1` 且 `SelectedIndex == 0`，当 `n > 1` 时 `Items.Count == n + 1` 且"All"在末位。
- **现状**：无（`TexturesPage.cs:926–965`）。**这条最适合抽层**：`(int meshCount, int meshIndex) → (int itemCount, int selectedIndex, bool hasAll)` 是纯函数，抽到 `Core` 后就是一条 5 行的表驱动 `[Theory]`。当前形态因为 `ComboBox` 实例化无法在 `Rendering.Tests` 里跑。

#### `4b406be` Textures 页就地回填 ❌ 无覆盖

- **根因**：`Refresh()` 每次文档变化都 `ClearContent()` + 重建整页，于是：勾选一个纹理标志时**其余 9 个复选框**的勾选动画全部重播；贴图视图的平移/缩放被重置回居中；名称框里没提交的输入丢失。修法是先试 `SyncInPlace()`，只同步值，只有纹理数量或皮肤族引用变了才重建。
- **可执行性质**：
  > 对任意文档变化事件 e，若 `Textures.Count` 与皮肤族引用集合未变，则页面上每个复选框 / 名称框 / 下拉框的**对象引用与刷新前相同**（`ReferenceEquals` 为真），且贴图视图的平移量与缩放倍率不变。
- **现状**：无。判据"控件实例保活"当初是靠 UIAutomation 对比 `RuntimeId` 手工验证的（`EXECUTION_PLAN.md` §10.3，2026-11-30 那行）。可自动化的部分：`SyncInPlace` 返回的 bool 语义（"是否可以就地回填"）可以抽成纯函数并表驱动断言，不需要真的建控件。

### 3.4 界面 / 视觉缺陷

#### `0450142` 修正 Attachment 与 Hitbox 的 QC 串格式 ❌ 无覆盖 [需抽层]

- **根因**：`InspectorFormat.AttachmentQc` / `HitboxQc` 输出的是自定义格式 `attachment <名字> <骨骼> <x, y, z>`（逗号分隔、无 `$`、用名字不用索引、无引号），而 GoldSrc QC 的真实写法是索引式的 `$attachment <索引> "<骨骼名>" x y z` 与 `$hitbox <组号> "<骨骼名>" min max`，坐标是空格分隔的定点数。用户把面板里的串复制进 `.qc` 会直接编译失败。同一提交还把 Attachment 列表从"按名字"改成"按索引编号"（名字可重复，索引唯一）。
- **可执行性质**：
  > 对任意 `StudioAttachment a`，`AttachmentQc(a)` 匹配 `^\$attachment [0-9]+ "[^"]+" (-?[0-9]+\.[0-9]{6} ){2}-?[0-9]+\.[0-9]{6}$`，且第一个捕获的数字等于 `a.Index`、引号内等于 `a.Bone.Name`。
  > 对任意 `StudioHitbox h`，`HitboxQc(h)` 匹配 `^\$hitbox [0-9]+ "[^"]+" (…){5}…$`，且第一个数字等于 `h.Group`。
  > 格式必须在 `CultureInfo.InvariantCulture` 下稳定（小数点永远是 `.`，不受所在机器区域设置影响）。
- **现状**：无。`InspectorFormat` 在 `src/HalfLifeModelViewer.GUI/Controls/Inspectors/InspectorFormat.cs`，是 GUI 工程的 `internal static class`，测试工程**无法引用**。**[需抽层]**：把它（至少 `AttachmentQc` / `HitboxQc` / `Vector` / `Color` 这几个纯字符串函数）移到 `Core`（或一个新的 `Core/Formatting`），`Core.Tests` 就能直接断言。这是投入产出比最高的一条。

#### `10409e5` 修正 Lighting 导航图标被误改 ❌ 无覆盖 [需抽层]

- **根因**：给标题栏主题按钮换图标（`E793 → E7F4` 显示器）时做的是**全局查找替换**，同一次替换把 Lighting 导航项的 `Glyph="&#xE793;"` 也改成了 `&#xE7F4;`，Lighting 页显示成显示器图标。修法：Lighting 用灯泡 `EA80`，同时 `InspectorPage.GetGlyph` 与 `MainWindow.xaml` 两处同步。
- **可执行性质**：
  > (a) 对每个 `InspectorPage` 枚举值 p，`InspectorPageInfo.GetGlyph(p)` 与 `MainWindow.xaml` 里 `Tag="{p}"` 的 `NavigationViewItem` 的 `FontIcon.Glyph` 相等（单一事实来源）。
  > (b) 所有页面的 glyph 两两不同（防止再次全局替换撞车），且标题栏主题按钮的 glyph 不属于这个集合。
- **现状**：无。`LocalizationTests` 只校验 `.resw` 的键集合与占位符，不碰 glyph。这条同样可以做成"解析 XAML + 反射枚举"的测试，和 `LocalizationTests.XamlUidsHaveResources` 是同一种模式——但 `GetGlyph` 在 GUI 工程，**[需抽层]** 或改成由测试直接解析两个文件（可行，因为测试已经会读 `src/HalfLifeModelViewer.GUI/**` 的文本）。

#### `46d32b6` / `e85f39c` 侧边栏收起后留空白 ❌ 无覆盖

- **根因**（`e85f39c` 先修、`46d32b6` 重写）：`NavigationView` 在 `Left` / `LeftCompact` 模式下收起后，**自身宽度仍然是 `OpenPaneLength`**（面板只是视觉上滑走），外层 `Grid` 的 `Auto` 列不会回缩，于是在 `OpenPaneLength(176)` 与 `CompactPaneLength(48)` 之间留下一条空白。`e85f39c` 的解法是监听 `IsPaneOpenProperty` 手动改列宽；`46d32b6` 干脆把 `TabView` 塞进 `NavigationView.Content`，去掉外层两列 Grid。`e85f39c` 里的 `PaneColumn` 现在已不存在（`grep PaneColumn` 无结果），属于被后续提交取代。
- **可执行性质**：
  > 对 `IsPaneOpen ∈ {true, false}`，内容区左边界恒等于当前位置的窗格宽度（展开为 `OpenPaneLength`，收起为 `CompactPaneLength`），中间不存在宽度为 `OpenPaneLength - CompactPaneLength` 的空白。
- **现状**：无。`e85f39c` 引入的 `PaneColumn` 同步代码已被 `46d32b6` 删除，性质只对当前结构有意义（当前靠"无外层列"天然成立）。**属于已消灭的缺陷**，不建议补测试，建议作为 XAML 结构不变量（"TabView 的父级不含固定宽度列"）写进审查清单。

#### `a44c95b` 修正时间轴不贴底（R18） ❌ 无覆盖

- **根因**：`TabView` 与 `TabViewItem` 的默认对齐是 `Top`，`Content` 按自身高度停在顶部而不是拉伸到可用高度。于是最大化窗口后，时间轴浮在中间，下面空一大块。
- **可执行性质**：
  > 对任意窗口尺寸 (w, h)（含最大化），`TabViewItem.Content` 的 `ActualHeight` 等于可用内容高度，时间轴的 `Y + Height` 等于内容区底边（误差 0 DIP）。
- **现状**：无。修法是在 XAML 与 `MainWindow.OpenModel` 里都显式设 `VerticalAlignment="Stretch"` / `VerticalContentAlignment="Stretch"`（`MainWindow.xaml:315–319`）。同 `46d32b6`，属 XAML 结构不变量。

#### `8de5e61` 主题扩散动画旧画面被放大 ❌ 无覆盖（且代码已删除）

- **根因**：主题切换的"从按钮扩散揭幕"用了偶奇几何 `Path`（整窗矩形 + 逐渐变大的圆）配合 `ImageBrush`（`Stretch = Fill`）盖旧画面。`Path` 没显式设尺寸，于是**按几何的包围盒自适应**——圆长大后"矩形 + 圆"的包围盒跟着变大，`ImageBrush` 就按新包围盒重新铺图，旧画面看起来被放大变形。修法是给 `Path` 显式 `Width/Height = 窗口大小`、`Stretch = None`、左上对齐，让画刷固定映射到窗口矩形。
- **可执行性质**（历史意义）：
  > 在整个动画期间，遮罩层的 `ActualWidth/ActualHeight` 恒等于窗口客户区尺寸，`ImageBrush` 的变换矩阵恒为单位矩阵（画面不缩放）。
- **现状**：**不适用**。该动画在 `d2c5f48`（"删除主题切换的扩散动画"）里被整体移除，`Services/WindowCapture.cs` 也删了（`grep WindowCapture` 无结果）。这条只作为"同一个坑的教训"保留：**凡是让元素按几何包围盒自适应、又用 `ImageBrush` 铺位图的组合，都会在包围盒增长时缩放画面**。不建议补测试。

#### `18b9a8e` 调色板改为轻量光谱面板，消除拖动掉帧 ❌ 无覆盖

- **根因**：渲染循环挂在 `CompositionTarget.Rendering`（**UI 线程**）。模板自带的 `ColorPicker` 在每次指针移动时都写颜色 + 触发一次完整布局/重绘，把 UI 线程占满，渲染循环拿不到节拍 → 拖动时 FPS 从 165 掉到 135–151。修法：换成自绘 `ColorPanel`（色相/饱和度光谱 + 亮度滑条 + 十六进制），并把拖动期间的 `ColorChanged` **合并到 30 ms 一次**，十六进制文本延迟 250 ms 刷新。
- **可执行性质**：
  > 对任意一段持续 T 秒的拖动，`ColorChanged` 的触发次数 ≤ `T / 30ms + 2`；松手时立即补发一次最终颜色（不丢失最后一次输入）。
  > 拖动期间帧率 ≥ 空闲帧率的 95%（这是性能性质，需 UI 自动化或合成层计时）。
- **现状**：无。`ColorPanel.cs:20` 有 `UpdateInterval = 30ms`，`_pending`（`:32`）做合并，但**没有任何单元测试**。"拖动期间最多每 30 ms 一次"这条其实可以纯 CPU 测：把合并逻辑抽成 `static bool ShouldEmit(TimeSpan now, TimeSpan lastEmit)` 或直接喂假时钟。**当前 `ColorPanel` 与 WinUI 控件耦合，[需抽层]。**

#### `28e161b`（另一半）见 §3.1 末

---

## 4. 跨切面结论

### 4.1 21 个没有性质保护的提交，按"可测难度"分三档

| 档 | 说明 | 提交 |
|---|---|---|
| **A. 抽层即可测**（逻辑已是纯计算，只缺提取） | 最高优先级 | `0450142`（QC 串）、`c9ab594`（下拉框索引）、`28e161b`(b)（闭包捕获）、`10409e5`（glyph 一致性）、`365cc1a`（着色分支选择）、`ab2ba0f`（上传 Box）、`18b9a8e`（30 ms 合并）、`2fe21ce`（UV 只剩未提交的测试） |
| **B. 解析静态文件即可测**（XAML / .wxs 结构不变量） | 中 | `6ff111c`（.wxs 文件唯一性）、`a2186e8`（AllowDrop 覆盖）、`a44c95b`（Stretch）、`46d32b6`（无固定宽度列） |
| **C. 只能 UI 自动化 / 无法单元测** | 低（`EXECUTION_PLAN.md` §1.3 已决定不再做 GPU/UI 自动化） | `e7e759f`、`a0adbf4`、`65303cf`、`4b406be`、`bbb2070`、`dafa36d`、`36d8e24` |

### 4.2 一个反复出现的模式

26 个提交里有 **6 个**属于同一族的"**没守住边界/范围**"问题：

- `58b8407`：UV 多乘了 1/64（比例错）
- `2fe21ce`：归一化只在一条路径上做（两条路径不一致）
- `c9ab594`：`SelectedIndex` 越过 `Items.Count`
- `28e161b`(b)：`actions[i]` 越过 `actions.Length`
- `ab2ba0f`：`UpdateSubresource` 按 capacity 而非 count 读
- `df439a1`：步长用了 4 而不是 2，索引整体翻倍

它们全部可以归约成一条元性质：**"任何用索引 / 长度 / 比例表达的位置，都必须由同一处单一事实来源导出，且对边界值（0、1、count、count-1）成立"**。建议把这条写成 `Core.Tests` 的一个共享 `Theory` 数据源（边界值集合），逐个接入现有纯函数，比逐条补测试更省力。

### 4.3 一条已经存在但没被复用的经验

`AnimationTests.LookIdle_FirstFrame_MatchesReferencePose` 是**唯一**一条用"参考实现数值"钉死行为的测试（`AnimationTests.cs:138`）。`bbb2070`（铬面球面映射）、`365cc1a`（FLATSHADE/FULLBRIGHT 亮度）、`0450142`（QC 串）都缺这种基准，而它们恰好都是"看起来对但和参考查看器不一致"的缺陷——这类缺陷靠自洽性断言抓不到，只能靠基准值。

---

## 5. 附：未纳入的提交及理由

| sha | 标题 | 不纳入原因 |
|---|---|---|
| `90b39ff` | 场景改用 GoldSrc 坐标系 | 架构变更，不是修 bug（虽然后续喂出了 `df439a1`） |
| `285d684` | Revert "标签页标题与关闭按钮垂直居中" | 回退上一条错误改动，属于"1 个 bug 的收尾"，不单独计 |
| `d2c5f48` | 删除主题切换的扩散动画 | 功能移除，不是修复（它消灭了 `8de5e61` 的适用对象） |
| `39ab2a0` / `872f683` / `815e2c8` 等 | 同一提交在其它分支 / rebase 后的副本 | `git log --all` 里的重复项，只按 `main` 计一次 |
| `967c0a6` | 测试夹具定位 | 计入主表（它修的是"新克隆跑不了测试"），但它本身就是测试基础设施，不宜再叠一层测试 |
| `e75223a`、`1814d83` 等 | 按钮风格统一 / 未选中也显示控件 | 交互改进，不是缺陷修复 |

---

*本文件由只读分析生成，未修改 `src/` 与 `tests/`。*

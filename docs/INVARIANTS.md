# 隐含不变量：形式化、证明与反例搜索

> 目标：把代码里“默认成立但从未写下来”的前提，变成**可执行的命题**，并区分
> 哪些是**穷举可证明**、哪些只是**在现有模型上经验成立**、哪些**已被证伪或按设计不成立**。
>
> 全部断言位于 `tests/HalfLifeModelViewer.Core.Tests/` 与 `tests/HalfLifeModelViewer.Rendering.Tests/`。

---

## 1. 方法与判定等级

| 等级 | 含义 | 手段 |
|---|---|---|
| **P（证明）** | 输入域有限，逐值检查即构成穷举证明 | 256 个字节全遍历、枚举全遍历 |
| **E（经验成立）** | 在仓库现有全部 `.mdl` 上验证，未发现反例，但输入域无限 | 对 `player.mdl` / `hgrunt.mdl` / `v_fishrod.mdl` 全量扫描 |
| **F（证伪）** | 找到反例，或按设计本就不成立 | 显式断言反例 |
| **A（假设）** | 无法在本仓库内证明，依赖格式约定或外部实现 | 记为假设，并用测试守住可观测部分 |

---

## 2. 不变量清单

### I1. 骨骼父下标严格小于子下标 — E

**命题**：`∀i ∈ [0, Bones.Count): Bones[i].ParentIndex < i`。

**为什么必须成立**：`BoneAnimator` 按数组顺序单趟累乘父矩阵，父骨骼若排在后面，该帧姿态会用上一层旧矩阵。
**验证**：`ModelInvariantTests.Invariant_BoneParentsAlwaysComeBeforeChildren`，三个模型全部通过。
**备注**：GoldSrc 格式本身不强制，这是**导入工具**的约定；故只能算 E 而非 P。

---

### I2. 所有外部下标的指向存在 — E

**命题**：hitbox / attachment / bone controller / mesh 的 `BoneIndex`、`SkinRef`、`SequenceGroup`、
`MotionBone`、`SubModel` 顶点骨骼引用均落在对应集合范围内。

**验证**：`ReferenceIntegrityTests`（4 个测试）+ `ModelInvariantTests.Invariant_EveryReferencedBoneIndexIsInRange`。
三个模型全部通过。这类下标越界在渲染层会以“贴图纯色 / 骨骼错位”等无关症状出现，
所以单独立项而不是并进加载器测试。

---

### I3. 序列事件帧号与选项宽度 — E

**命题**：`∀e ∈ sequence.Events: 0 ≤ e.Frame < max(1, FrameCount)` 且 `len(e.Options) ≤ 63`。

**验证**：`ModelInvariantTests.Invariant_SequenceEventFramesStayInsideTheSequence`。
**备注**：63 字节是写回字段宽度（64 字节含结尾零），两者必须一致，故同时覆盖加载与保存两侧的假设。

---

### I4. 文件头声明长度等于文件实际长度 — E

**命题**：`Header.Length == new FileInfo(path).Length`。

**验证**：`ModelInvariantTests.Invariant_HeaderDeclaredLengthMatchesActualFileSize`。
**备注**：保存时事件表追加会同步更新该字段，这条不变量正是“保存后文件仍可被引擎读取”的判据。

---

### I5. 纹理尺寸与像素/调色板长度自洽 — E

**命题**：`Pixels.Length ≥ Width × Height` 且 `Palette.Length ≥ 768`。

**验证**：`ModelInvariantTests.Invariant_TexturePixelAndPaletteLengthsMatchDeclaredDimensions`。
**备注**：`TextureConverter` 对不满足者抛 `ArgumentException`；这里的断言把“不满足就不会进入渲染”提前到加载后。

---

### I6. 骨骼矩阵正交且行列式为 +1 — E

**命题**：对每条序列的采样帧，每根骨骼矩阵的三行均为单位正交基，`det(M₃ₓ₃) = +1`。

**为什么必须成立**：GoldSrc 骨骼只有旋转（无缩放/剪切）；一旦出现剪切，蒙皮后的法线需要重新归一化才不至于变形，
而 `Skinner.Skin` 确实做了归一化——但那只是兜底，不能替代矩阵本身正确。
**验证**：`ModelInvariantTests.Invariant_BoneMatricesAreOrthonormalForEverySequenceAndFrame`，
每条序列取 8 个采样帧、容差 2e-3。三个模型全部通过。
**与已有测试的区别**：`AnimationTests` 断言“矩阵有限且正交”使用固定序列；这里覆盖**所有序列**。

---

### I7. 未修改的文档保存后字节不变 — P（对空写入路径）

**命题**：若 `document.IsModified == false` 且没有任何字段与磁盘不一致，则 `StudioModelWriter.Save` 返回空列表且不改变文件字节。

**验证**：`ModelInvariantTests.Invariant_SavingAnUnmodifiedDocumentWritesNothing`（对副本做逐字节比较）。
**备注**：这条是“就地补丁”设计的核心承诺；`StudioModelWriter` 只在值确实不同时写字节。

---

### I8. Windows-1252 编解码往返 — P（穷举 256 值）

**命题**：`∀b ∈ [0,255] \ {0x00, 0x81, 0x8D, 0x8F, 0x90, 0x9D}: Encode(Decode([b])) == [b]`。

**证明**：字节域只有 256 个值，测试逐个遍历即穷举证明。例外面解释如下：

- `0x00` 是名称字段终止符（`Decode` 在此截断）；
- `0x81/0x8D/0x8F/0x90/0x9D` 是 Windows-1252 的**未定义码位**，解码为 `U+FFFD`，
  编码时按设计拒绝（`TryEncode` 返回 `false`），因此不可能往返。

**验证**：`NameCodecInvariantTests.EveryDefinedByte_RoundTripsThroughDecodeThenEncode`
与 `UndefinedBytes_DecodeToReplacementCharacter_AndAreRejectedOnEncode`。

---

### I9. 撤销/重做代数律 — P（对有限命令集）+ E（对更大命令集）

**命题**：
1. `Undo*(Execute*(D₀)) = D₀`（全量快照逐字段相等）；
2. `Redo*(Undo*(D)) = D`；
3. `Execute` 在 `Undo` 之后必须清空重做栈；
4. 容量满载时只丢弃最旧记录，最近 `capacity` 条始终可撤销。

**验证**：`UndoRedoLawTests`（4 个测试），快照覆盖纹理名/标志、碰撞盒分组与包围盒、
序列名/FPS/标志/事件表、骨骼控制器数值。
**备注**：只看被改的那一个字段会漏掉“命令改到了不该改的字段”，所以用全量快照。

---

### I10. 加载器对畸形输入只抛文档化异常 — E（+ 模糊测试）

**命题**：对任意截断长度 `L` 或任意头部单比特翻转，`StudioModelLoader.Load` 只会
(a) 正常返回，或 (b) 抛 `MdlFormatException` / `IOException`；**不得**抛
`IndexOutOfRangeException`、`ArgumentOutOfRangeException`、`NullReferenceException`、`OverflowException`。

**搜索方式**（`LoaderRobustnessTests`）：

- 截断：0–1023 每 7 字节一个点 + 之后每 4099 字节一个点，共约 **680 个**输入；
- 变异：头部 4–511 字节区间内 200 次随机单比特翻转；
- 结果：**0 个非文档化异常**。

**为什么是 E 而不是 P**：输入空间是 2^(8×1.5M)，无法穷举；但“边界检查集中在 `MdlBuffer`”
这一结构性事实使失败快速收敛到 `MdlFormatException`。若要升级为 P，需要形式化
`MdlBuffer.EnsureArray` 的前置条件并做符号执行，超出本仓库范围。

---

### I11. 蒙皮逐顶点独立 — P（对实现成立）

**命题**：`Skin` 的输出第 `i` 项只依赖 `source[i]`、`boneMatrices[source[i].BoneIndex]`、`uvScale`。

**证明**：函数体是单层循环，无跨迭代状态；逐顶点单独调用与整体调用逐位相等（测试直接对比）。
**验证**：`SkinnerTests.Skin_IsPointwise_EachVertexDependsOnlyOnItsOwnBone`。
附带：越界骨骼索引回退单位矩阵、退化法线回退 `+Z`、目标缓冲不足抛 `ArgumentException`。

---

### I12. 上传范围由 count 而非 capacity 决定 — P（对 Box 计算）

**命题**：`ComputeBox<T>(n).Width == n × sizeof(T)`；`n = 0` 时不产生 Box。

**证明**：纯算术，逐值验证 `n ∈ [1,64]` 即覆盖实现所有分支。
**验证**：`BufferUploadTests`（5 个测试）。
**备注**：真正的越界读发生在 D3D 内部，单元测试只能钉住“喂给 D3D 的范围是对的”；
这也是提交 `ab2ba0f` 能用纯函数防住的部分。

---

### I13. 离地偏移 — P（定义式）

**命题**：`GroundOffset.ForSequence(s) = (0, 0, -s.BoundsMin.Z)`，因此 `s.BoundsMin.Z + offset.Z == 0`。

**验证**：`GroundOffsetTests`（5 个测试）。
**备注**：更弱的“变换后所有顶点 Z ≥ 0”并不成立——序列包围盒是**声明值**，
个别动画的实际顶点可能略微超出；把它写成断言会产生假阳性，故只断言定义式。

---

### I14. 下拉框选中项恒在范围内 — P（穷举小整数域）

**命题**：`∀ meshCount ∈ [0,40], ∀ meshIndex ∈ [-3, meshCount+3]: 0 ≤ SelectedIndex < ItemCount`。

**证明**：测试对 40×47 的组合穷举。这正是提交 `c9ab594` 崩溃的条件
（`meshCount == 1` 时旧代码给出 `SelectedIndex == 1`）。
**验证**：`MeshComboModelTests`（含 `ExhaustiveGrid_SelectedIndexNeverEscapesBounds`）。

---

### I15. QC 串与文化无关且符合 GoldSrc 语法 — P（正则 + 区域设置遍历）

**命题**：`Attachment` / `Hitbox` 输出匹配 GoldSrc 索引式语法，且小数点恒为 `.`，
与 `CurrentCulture` 无关（`de-DE` / `fr-FR` / `zh-CN` 下断言）。
**验证**：`QcFormatTests`。
**备注**：这是提交 `0450142` 的回归守护；语法用正则固定，索引与分组号用捕获组核对。

---

### I16. 纹理编辑的变更范围精确 — P（对命令实现）

**命题**：`SetTextureFlagsCommand(i).AffectedTextures == [i]`；
`RenameTextureCommand`（不改像素）为 `null`；`Changed` 事件在 Execute/Undo/Redo 三次都携带同一范围。

**验证**：`TextureCommandsTests` 新增 4 项。
**备注**：这条是本次性能改动的正确性前提——渲染层只重传列表内的纹理，范围给错就会显示旧像素。

---

## 3. 已证伪 / 明确不成立的命题

| 命题 | 结论 | 依据 |
|---|---|---|
| “任意字节都能解码后原样编码” | **F** | `0x81/0x8D/0x8F/0x90/0x9D` 解码为 `U+FFFD`，不可逆（I8） |
| “序列声明包围盒包住所有动画顶点” | **F（不保证）** | 包围盒是声明值，渲染层只用于抬升脚底，不能当作顶点上界 |
| “`Action` 闭包捕获总是当前迭代值” | **F** | `for` 循环变量共用一个闭包槽，这正是 `28e161b` 的 `actions[4]` 越界根因 |
| “`UpdateSubresource` 省略 Box 只写 count 字节” | **F** | 省略时按整资源容量读取，即 `ab2ba0f` 的越界读 |

---

## 4. 已知无法在本仓库证明的假设

| 假设 | 影响 | 守护方式 |
|---|---|---|
| 骨骼父下标先于子下标（I1） | 姿态错乱 | 三个模型的 E 级断言 |
| `mstudioanimvalue_t` 记录在 `valid/total` 边界处不跨越骨骼表 | 采样错位 | `AnimationTests` 的参考姿态基准值 |
| 外部 `T.mdl` / `01.mdl` 与主文件命名一致 | 资源缺失告警，模型按白模显示 | 加载器按大小写不敏感查找 + 诊断 + 白模回退 |
| 序列事件表不与其它序列共享 | 保存时改一条破坏另一条 | `StudioModelWriter` 保存前校验，冲突则拒绝 |
| D3D11 驱动对 `Box` 的解释符合规范 | 上传越界 | `BufferUploadTests` 钉住传入值 |

---

## 5. 测试总量

| 工程 | 数量 |
|---|---:|
| `HalfLifeModelViewer.Core.Tests` | 197 |
| `HalfLifeModelViewer.Rendering.Tests` | 87 |
| **合计** | **284**（基线 214 → +70） |

# 代码删除审计

> 结论先行：**在不破坏任何功能的前提下，无法删除 50%。** 实测可安全删除的上限约为 **1%**（73 行 / 26,755 行基线），
> 加上可合并的重复样板约 **2–3%**。要达到 50% 必须删除功能本身，与“不破坏任何功能”直接冲突。
> 所有数字可用文中命令复现。

---

## 1. 基线规模

`git ls-tree -r HEAD` 统计已提交的源码（`.cs` / `.xaml` / `.hlsl` / `.ps1` / `.wxs`，排除 `bin/`、`obj/`）：

| 区域 | 行数 | 占比 |
|---|---:|---:|
| `src/HalfLifeModelViewer.GUI` | 10,677 | 41% |
| `src/HalfLifeModelViewer.Core` | 6,670 | 25% |
| `src/HalfLifeModelViewer.Rendering` | 3,786 | 14% |
| `tests/` | 5,442 | 20% |
| `build/` + `installer/` | 233 | 1% |
| **合计** | **26,755** | 100% |

其中 GUI 的信息页部分（`src/HalfLifeModelViewer.GUI/Controls/Inspectors`）单独就有 **5,964 行**，
占全库 22%，是唯一体量上有可能触及“一半”的模块。

50% 的目标 = **13,377 行**。

---

## 2. 实际删除了什么

删除了 11 个**全仓库无任何引用**的成员（`grep` 计数为 1，即只有声明本身；已排除 XAML 事件处理器这类反射引用）：

| 符号 | 文件 | 类型 |
|---|---|---|
| `DocumentTab.DiagnosticCount` | `GUI/Models/DocumentTab.cs` | 未使用计算属性 |
| `ModelTransform.HasScale` | `Core/Editing/ModelTransform.cs` | 未使用计算属性 |
| `CommonStates.LinearMirror` + `_linearMirror` 字段/创建/释放 | `Rendering/Device/CommonStates.cs` | 未使用采样器（连带 4 处） |
| `BoneControllerState.OnBoneAxis` | `Core/Editing/BoneControllerCommands.cs` | 未使用工厂方法 |
| `SegmentedControl.SelectFirst` | `GUI/Controls/SegmentedControl.cs` | 未使用公开方法 |
| `CopySupport.SetCopyValue` | `GUI/Controls/CopySupport.cs` | 未使用公开方法 |
| `StudioAttachment.VectorCount` | `Core/Mdl/StudioAttachment.cs` | 未使用常量 |
| `InspectorPageBase.SetSettings` | `GUI/Controls/Inspectors/InspectorPageBase.cs` | 未使用受保护方法 |
| `InspectorFormat.ModelFlags` | `GUI/Controls/Inspectors/InspectorFormat.cs` | 未使用格式化函数（已被 Core 版取代） |
| `InspectorFormat.AxisCode` | 同上 | 迁入 Core 后删除重复实现 |

**删除量：73 行。** 删除后 `dotnet build` 0 警告、`dotnet test` 284/284 通过。

### 2.1 为什么只有这么点

对 `src/` 的 1,458 个声明名做了全库引用计数（含 `tests/`、`*.xaml`、`*.hlsl`）：

- 计数 ≤ 1（疑似完全未引用）的只有 **16 个**；
- 其中 5 个是误报：`OnLaunched`（框架 override）、`NativeDevice`/`NativeContext`（文档 §6.5 列为公开 API）、
  `SceneView.SetCamera`/`SceneRenderer.UpdateTexture`（文档明确写为“预留接口”，删掉会让文档失真）。
- 其余 11 个即上表。

**推论：这个代码库没有大规模死代码。** 唯一接近“死”的是 `SmokeSceneRenderer`（235 行），
但它在“未加载模型”的空状态下仍是可达路径（`SceneView` 在 `_modelRenderer == null` 时渲染测试立方体与参考几何），
删除会改变空窗口的显示行为，属于功能变更，不计入。

---

## 3. 重复代码：可合并，但不是“删除”

对规范化后的 8 行滑窗做重复检测：**57 个窗口出现 ≥2 次**，集中在信息页的控件搭建代码：

```csharp
var grid = new Grid { ColumnSpacing = 8 };
grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelColumnWidth) });
grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
```

`AddNameEditor`、`AddEntrySelector`、`AddRow` 等在 5 个信息页里重复了 4 次。

- 8 行滑窗重复行数上界约 **528 行**，重叠去重后的真实重复体量估计 **300–600 行**。
- 合并它们属于**重构**（抽出 `InspectorPageBase` 的构建方法），不是删除；收益是少写样板，
  代价是改动 5 个页面的构造逻辑，并需要重新跑 UI 冒烟。**本次未做**，因为收益（约 1–2%）与回归风险不成比例。

---

## 4. 要删到 50% 必须删什么

按模块体量排列，凑到 13,377 行只能这样切：

| 删除对象 | 行数 | 后果 |
|---|---:|---|
| 全部 13 个信息页 + 纹理视图 | ≈5,964 | 丢失全部检查与编辑 UI |
| 全部测试工程 | 5,442 | 丢失全部回归防线（且现有 284 项测试归零） |
| 撤销/编辑子系统 | 1,994 | 丢失所有编辑与撤销能力 |
| 合计 | **13,400** | 恰好 50%，但功能已不成立 |

也就是说，**“删一半”与“不破坏任何功能”在算术上不可同时满足**：
仅信息页 + 测试就已是 42%，再删任何一块都必然带走一项用户可见能力。

---

## 5. 结论

| 问题 | 回答 |
|---|---|
| 能删掉 50% 吗？ | **不能。** 需要 13,377 行，而全库无引用代码只有 73 行。 |
| 实际安全删除量 | 73 行（0.27%），构建 0 警告、284 项测试全绿。 |
| 加上重复样板合并的理论上限 | 约 400–700 行（1.5–2.6%），且属于重构而非删除。 |
| 真实结论 | 该库的“体积问题”不是死代码，而是**功能密度**：13 个信息页 + 编辑/撤销 + D3D11 渲染 + 解析/写回。想显著瘦身只能砍功能。 |

### 复现命令

```bash
# 基线规模
git ls-tree -r HEAD --name-only | grep -E '\.(cs|xaml|hlsl|ps1|wxs)$' \
  | grep -v /obj/ | xargs -I{} sh -c 'git show HEAD:{} 2>/dev/null | wc -l' | awk '{s+=$1} END {print s}'

# 无引用成员（Python 脚本见仓库历史；核心思路是按声明正则提取标识符后全库计数）
# 验证
dotnet build HalfLifeModelViewer-Next.slnx -c Debug -p:Platform=x64 -p:NuGetAudit=false
dotnet test  HalfLifeModelViewer-Next.slnx -c Debug -p:Platform=x64 -p:NuGetAudit=false
```

namespace HalfLifeModelViewer.Core.Presentation;

/// <summary>
/// 纹理页“网格”下拉框的条目模型。抽成纯函数，使“选中索引必落在条目范围内”这条
/// 不变量可以被单元测试覆盖（历史缺陷：只有一个网格时把 SelectedIndex 设成 1，越界崩溃）。
/// </summary>
public readonly record struct MeshSelection(int ItemCount, int SelectedIndex, bool HasAll, int AllIndex);

public static class MeshComboModel
{
    /// <summary>
    /// 计算下拉框应有多少条目、选中第几项。
    /// </summary>
    /// <param name="meshCount">引用当前纹理的网格数量。</param>
    /// <param name="meshIndex">视图请求的网格下标；<c>-1</c> 表示“全部”。</param>
    public static MeshSelection For(int meshCount, int meshIndex)
    {
        if (meshCount <= 0)
        {
            // 没有网格时只有一个占位项，且禁用下拉框。
            return new MeshSelection(ItemCount: 1, SelectedIndex: 0, HasAll: false, AllIndex: -1);
        }

        bool hasAll = meshCount > 1;
        int itemCount = hasAll ? meshCount + 1 : meshCount;
        int allIndex = hasAll ? meshCount : -1;

        int selected = meshIndex >= 0 && meshIndex < meshCount
            ? meshIndex
            : (hasAll ? allIndex : 0);

        return new MeshSelection(itemCount, selected, hasAll, allIndex);
    }

    /// <summary>把下拉框选中项反解为视图的网格下标（<c>-1</c> = 全部）。</summary>
    public static int ToMeshIndex(in MeshSelection selection, int selectedIndex)
        => selection.HasAll && selectedIndex == selection.AllIndex ? -1 : selectedIndex;
}

using HalfLifeModelViewer.Core.Presentation;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

/// <summary>
/// 回归自提交 <c>c9ab594</c>：只有一个网格时把下拉框 SelectedIndex 设为 1，
/// 而条目只有 1 个 → ComboBox 抛 ArgumentException，进程直接退出。
/// 性质：对任意 (meshCount, meshIndex)，选中项恒在 [0, ItemCount) 内。
/// </summary>
public sealed class MeshComboModelTests
{
    [Theory]
    [InlineData(0, -1)]
    [InlineData(1, -1)]
    [InlineData(1, 0)]
    [InlineData(2, -1)]
    [InlineData(2, 0)]
    [InlineData(2, 1)]
    [InlineData(45, -1)]
    [InlineData(45, 44)]
    public void SelectedIndex_IsAlwaysInRange(int meshCount, int meshIndex)
    {
        MeshSelection selection = MeshComboModel.For(meshCount, meshIndex);

        Assert.InRange(selection.SelectedIndex, 0, selection.ItemCount - 1);
    }

    [Fact]
    public void MeshCountZero_YieldsSingleDisabledPlaceholder()
    {
        MeshSelection selection = MeshComboModel.For(0, -1);

        Assert.Equal(1, selection.ItemCount);
        Assert.Equal(0, selection.SelectedIndex);
        Assert.False(selection.HasAll);
    }

    [Fact]
    public void MeshCountOne_HasNoAllEntry_AndSelectsZero()
    {
        // 这正是崩溃场景：旧代码在这里给出 SelectedIndex = 1。
        MeshSelection selection = MeshComboModel.For(1, -1);

        Assert.Equal(1, selection.ItemCount);
        Assert.Equal(0, selection.SelectedIndex);
        Assert.False(selection.HasAll);
        Assert.Equal(-1, selection.AllIndex);
    }

    [Fact]
    public void MeshCountAboveOne_AppendsAllAtTheEnd()
    {
        MeshSelection selection = MeshComboModel.For(3, -1);

        Assert.Equal(4, selection.ItemCount);
        Assert.True(selection.HasAll);
        Assert.Equal(3, selection.AllIndex);
        Assert.Equal(3, selection.SelectedIndex);
    }

    [Fact]
    public void OutOfRangeMeshIndex_FallsBackInsteadOfOverflowing()
    {
        MeshSelection selection = MeshComboModel.For(2, 99);

        Assert.InRange(selection.SelectedIndex, 0, selection.ItemCount - 1);
        Assert.Equal(selection.AllIndex, selection.SelectedIndex);
    }

    [Fact]
    public void ToMeshIndex_MapsAllEntryToMinusOneAndOthersToThemselves()
    {
        MeshSelection selection = MeshComboModel.For(4, -1);

        Assert.Equal(-1, MeshComboModel.ToMeshIndex(selection, selection.AllIndex));
        Assert.Equal(0, MeshComboModel.ToMeshIndex(selection, 0));
        Assert.Equal(3, MeshComboModel.ToMeshIndex(selection, 3));
    }

    [Fact]
    public void ExhaustiveGrid_SelectedIndexNeverEscapesBounds()
    {
        for (int meshCount = 0; meshCount <= 40; meshCount++)
        {
            for (int meshIndex = -3; meshIndex <= meshCount + 3; meshIndex++)
            {
                MeshSelection selection = MeshComboModel.For(meshCount, meshIndex);

                Assert.True(selection.ItemCount >= 1);
                Assert.True(selection.SelectedIndex >= 0);
                Assert.True(
                    selection.SelectedIndex < selection.ItemCount,
                    $"meshCount={meshCount} meshIndex={meshIndex} 越界");
            }
        }
    }
}

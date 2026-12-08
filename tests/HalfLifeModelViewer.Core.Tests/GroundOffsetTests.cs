using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

/// <summary>
/// 回归自提交 <c>df439a1</c>（后半）：序列动画把原点放在身体中心，
/// 渲染时须按序列包围盒把脚底抬回 <c>Z = 0</c>。
/// 性质：施加偏移后，序列包围盒的最低点恰好落在地面，且不改变 X/Y。
/// </summary>
public sealed class GroundOffsetTests
{
    [Fact]
    public void ForSequence_LiftsBoundsMinimumToZero()
    {
        var sequence = new StudioSequence { BoundsMin = new(3f, -4f, -12.5f) };

        var offset = GroundOffset.ForSequence(sequence);

        Assert.Equal(0f, offset.X);
        Assert.Equal(0f, offset.Y);
        Assert.Equal(0f, sequence.BoundsMin.Z + offset.Z);
    }

    [Fact]
    public void ForSequence_Null_IsZero()
    {
        Assert.Equal(System.Numerics.Vector3.Zero, GroundOffset.ForSequence(null));
    }

    [Fact]
    public void ForSequence_AlreadyOnGround_IsZero()
    {
        var sequence = new StudioSequence { BoundsMin = new(0f, 0f, 0f) };

        Assert.Equal(System.Numerics.Vector3.Zero, GroundOffset.ForSequence(sequence));
    }

    [Fact]
    public void ForSequence_AboveGround_MovesModelDown()
    {
        var sequence = new StudioSequence { BoundsMin = new(0f, 0f, 5f) };

        Assert.Equal(-5f, GroundOffset.ForSequence(sequence).Z);
    }

    [Fact]
    public void ForSequence_IsIdempotentlyDefinedByBoundsOnly()
    {
        var sequence = new StudioSequence { BoundsMin = new(1f, 2f, -7f) };

        var first = GroundOffset.ForSequence(sequence);
        var second = GroundOffset.ForSequence(sequence);

        Assert.Equal(first, second);
        Assert.Equal(-sequence.BoundsMin.Z, first.Z);
    }
}

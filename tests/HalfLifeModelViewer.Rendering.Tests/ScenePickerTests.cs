using System.Numerics;
using Xunit;

namespace HalfLifeModelViewer.Rendering.Tests;

/// <summary>三维点选的几何部分：射线与盒求交、点到线段距离、屏幕投影。</summary>
public sealed class ScenePickerTests
{
    [Fact]
    public void Box_RayFromFront_ReturnsEntryDistance()
    {
        bool hit = ScenePicker.TryIntersectBox(
            new Vector3(-10f, 0f, 0f),
            Vector3.UnitX,
            new Vector3(-1f, -1f, -1f),
            new Vector3(1f, 1f, 1f),
            out float distance);

        Assert.True(hit);
        Assert.Equal(9f, distance, 3);
    }

    [Fact]
    public void Box_RayThatMisses_ReturnsFalse()
    {
        bool hit = ScenePicker.TryIntersectBox(
            new Vector3(-10f, 5f, 0f),
            Vector3.UnitX,
            new Vector3(-1f, -1f, -1f),
            new Vector3(1f, 1f, 1f),
            out _);

        Assert.False(hit);
    }

    [Fact]
    public void Box_RayStartingInside_ReturnsZero()
    {
        bool hit = ScenePicker.TryIntersectBox(
            Vector3.Zero,
            Vector3.UnitZ,
            new Vector3(-1f, -1f, -1f),
            new Vector3(1f, 1f, 1f),
            out float distance);

        Assert.True(hit);
        Assert.Equal(0f, distance, 5);
    }

    [Fact]
    public void Box_RayPointingAway_ReturnsFalse()
    {
        bool hit = ScenePicker.TryIntersectBox(
            new Vector3(10f, 0f, 0f),
            Vector3.UnitX,
            new Vector3(-1f, -1f, -1f),
            new Vector3(1f, 1f, 1f),
            out _);

        Assert.False(hit);
    }

    [Fact]
    public void DistanceToSegment_UsesPerpendicularAndEndpoints()
    {
        var from = new Vector2(-1f, 0f);
        var to = new Vector2(1f, 0f);

        Assert.Equal(0f, ScenePicker.DistanceToSegment(new Vector2(0f, 0f), from, to), 5);
        Assert.Equal(2f, ScenePicker.DistanceToSegment(new Vector2(0f, 2f), from, to), 5);
        // 投影落在端点外侧时按端点距离计算：点 (4,0) 到端点 (1,0) 是 3。
        Assert.Equal(3f, ScenePicker.DistanceToSegment(new Vector2(4f, 0f), from, to), 5);
    }

    [Fact]
    public void DistanceToSegment_DegenerateSegment_IsPointDistance()
    {
        var point = new Vector2(3f, 4f);

        Assert.Equal(5f, ScenePicker.DistanceToSegment(point, Vector2.Zero, Vector2.Zero), 5);
    }

    [Fact]
    public void TryProject_MapsCentreAndCorner()
    {
        // 单位矩阵下 NDC 等于传入坐标：原点投到视口中心，右上角投到 (0, 0) 像素。
        Assert.True(ScenePicker.TryProject(Vector3.Zero, Matrix4x4.Identity, 800f, 600f, out var centre, out var depth));
        Assert.Equal(new Vector2(400f, 300f), centre);
        Assert.Equal(1f, depth, 5);

        Assert.True(ScenePicker.TryProject(new Vector3(1f, 1f, 0f), Matrix4x4.Identity, 800f, 600f, out var corner, out _));
        Assert.Equal(new Vector2(800f, 0f), corner);
    }

    [Fact]
    public void TryProject_BehindCamera_ReturnsFalse()
    {
        // 把齐次 w 变成负数，模拟相机背后的点。
        var matrix = Matrix4x4.Identity;
        matrix.M44 = -1f;

        Assert.False(ScenePicker.TryProject(Vector3.Zero, matrix, 800f, 600f, out _, out _));
    }

    [Fact]
    public void DistanceToSegment_IsCaseInsensitiveToArgumentOrder()
    {
        var from = new Vector2(0f, 0f);
        var to = new Vector2(0f, 4f);
        var point = new Vector2(3f, 2f);

        Assert.Equal(
            ScenePicker.DistanceToSegment(point, from, to),
            ScenePicker.DistanceToSegment(point, to, from),
            5);
    }
}

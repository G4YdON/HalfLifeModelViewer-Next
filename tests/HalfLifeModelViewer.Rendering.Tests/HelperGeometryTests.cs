using System.Numerics;
using Xunit;

namespace HalfLifeModelViewer.Rendering.Tests;

public sealed class HelperGeometryTests
{
    [Fact]
    public void CreateBoxEdges_ReturnsTwelveEdgesInsideBounds()
    {
        var min = new Vector3(-1f, -2f, -3f);
        var max = new Vector3(4f, 5f, 6f);

        var edges = HelperGeometry.CreateBoxEdges(min, max);

        Assert.Equal(12, edges.Count);
        foreach (var edge in edges)
        {
            AssertWithin(edge.From, min, max);
            AssertWithin(edge.To, min, max);
            Assert.NotEqual(edge.From, edge.To);
        }
    }

    [Fact]
    public void CreateAspectRectangle_WideViewport_FitsHeight()
    {
        var rectangle = HelperGeometry.CreateAspectRectangle(1920f, 1080f, 4f / 3f, fill: 1f);

        Assert.Equal(2f, rectangle.Top - rectangle.Bottom, 5);
        float width = rectangle.Right - rectangle.Left;
        float height = rectangle.Top - rectangle.Bottom;
        Assert.Equal(4f / 3f, width / height * (1920f / 1080f), 4);
    }

    [Fact]
    public void CreateAspectRectangle_NarrowViewport_FitsWidth()
    {
        var rectangle = HelperGeometry.CreateAspectRectangle(1000f, 1000f, 4f / 3f, fill: 1f);

        Assert.Equal(2f, rectangle.Right - rectangle.Left, 5);
        float width = rectangle.Right - rectangle.Left;
        float height = rectangle.Top - rectangle.Bottom;
        Assert.Equal(4f / 3f, width / height, 4);
    }

    [Fact]
    public void CreateAspectRectangle_InvalidInputs_FallBackToDefaults()
    {
        var rectangle = HelperGeometry.CreateAspectRectangle(0f, 0f, 0f);

        Assert.True(rectangle.Right > rectangle.Left);
        Assert.True(rectangle.Top > rectangle.Bottom);
    }

    [Fact]
    public void ToNdc_MapsCornersAndCenter()
    {
        Assert.Equal(Vector2.Zero, HelperGeometry.ToNdc(new Vector2(50f, 50f), 100f, 100f));
        Assert.Equal(new Vector2(-1f, 1f), HelperGeometry.ToNdc(Vector2.Zero, 100f, 100f));
        Assert.Equal(new Vector2(1f, -1f), HelperGeometry.ToNdc(new Vector2(100f, 100f), 100f, 100f));
    }

    [Fact]
    public void CreateShadowProjection_ProjectsOntoPlaneAndOffsetsAwayFromLight()
    {
        var light = Vector3.Normalize(new Vector3(1f, 0f, 1f));
        var matrix = HelperGeometry.CreateShadowProjection(light, height: 2f);

        // 沿光线落向 Z=0 平面：阴影背离光源，落在地面高度。
        var shadow = Vector3.Transform(new Vector3(0f, 10f, 10f), matrix);

        Assert.Equal(2f, shadow.Z, 4);
        Assert.Equal(-8f, shadow.X, 4);
        Assert.Equal(10f, shadow.Y, 4);
    }

    [Fact]
    public void CreateMirror_ReturnsIdentityWhenNoAxisEnabled()
    {
        Assert.Equal(Matrix4x4.Identity, HelperGeometry.CreateMirror(false, false, false));
    }

    [Fact]
    public void CreateMirror_NegatesOnlyEnabledAxes()
    {
        var mirror = HelperGeometry.CreateMirror(mirrorX: true, mirrorY: false, mirrorZ: true);

        Assert.Equal(new Vector3(-1f, 1f, -1f), Vector3.Transform(Vector3.One, mirror));
    }

    private static void AssertWithin(Vector3 value, Vector3 min, Vector3 max)
    {
        Assert.InRange(value.X, min.X, max.X);
        Assert.InRange(value.Y, min.Y, max.Y);
        Assert.InRange(value.Z, min.Z, max.Z);
    }
}

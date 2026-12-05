using System.Numerics;
using Xunit;

namespace HalfLifeModelViewer.Rendering.Tests;

public sealed class CameraStateTests
{
    private const float Tolerance = 1e-4f;

    [Fact]
    public void CreateDefault_OrbitPlacesEyeAtDistanceAndLooksAtCenter()
    {
        var camera = CameraState.CreateDefault();

        var eye = camera.GetEyePosition();
        AssertNear(camera.OrbitCenter, eye + (camera.GetForward() * camera.Distance), 3);

        var toCenter = Vector3.Normalize(camera.OrbitCenter - eye);
        Assert.Equal(1f, Vector3.Dot(camera.GetForward(), toCenter), 4);
    }

    [Fact]
    public void Look_ClampsPitchToAllowedRange()
    {
        var camera = CameraState.CreateDefault().Look(0f, 10f);

        Assert.Equal(
            CameraState.MaximumPitchDegrees * CameraState.DegreesToRadians,
            camera.Pitch,
            4);

        camera = camera.Look(0f, -10f);
        Assert.Equal(
            CameraState.MinimumPitchDegrees * CameraState.DegreesToRadians,
            camera.Pitch,
            4);
    }

    [Fact]
    public void SetKind_OrbitToFree_KeepsEyeAndForward()
    {
        var orbit = CameraState.CreateDefault().Look(0.4f, -0.2f);

        var free = orbit.SetKind(CameraKind.Free);

        AssertNear(orbit.GetEyePosition(), free.GetEyePosition(), 4);
        AssertNear(orbit.GetForward(), free.GetForward(), 4);
        Assert.Equal(CameraKind.Free, free.Kind);
    }

    [Fact]
    public void SetKind_FreeToOrbit_KeepsEyeAndForward()
    {
        var free = CameraState.CreateDefault()
            .SetKind(CameraKind.Free)
            .Move(new Vector3(24f, -8f, 12f))
            .Look(0.3f, 0.15f);

        var orbit = free.SetKind(CameraKind.Orbit);

        AssertNear(free.GetEyePosition(), orbit.GetEyePosition(), 3);
        AssertNear(free.GetForward(), orbit.GetForward(), 4);
        Assert.Equal(CameraKind.Orbit, orbit.Kind);
    }

    [Fact]
    public void SetKind_FirstPerson_FixesCameraAtOriginFacingX()
    {
        var orbit = CameraState.CreateDefault().Look(0.4f, 0.2f);

        var person = orbit.SetKind(CameraKind.FirstPerson);

        Assert.Equal(CameraKind.FirstPerson, person.Kind);
        AssertNear(Vector3.Zero, person.GetEyePosition(), 4);
        AssertNear(Vector3.UnitX, person.GetForward(), 4);
        Assert.Equal(0f, person.Yaw);
        Assert.Equal(0f, person.Pitch);
    }

    [Fact]
    public void FirstPerson_IgnoresLookPanMoveAndZoom()
    {
        var person = CameraState.CreateDefault().SetKind(CameraKind.FirstPerson);

        Assert.Equal(person, person.Look(0.5f, 0.2f));
        Assert.Equal(person, person.LookTo(1f, 0.3f));
        Assert.Equal(person, person.Pan(10f, -5f));
        Assert.Equal(person, person.Move(new Vector3(10f, 4f, -2f)));
        Assert.Equal(person, person.MoveTo(new Vector3(100f, 0f, 0f)));
        Assert.Equal(person, person.Zoom(0.5f));
    }

    [Fact]
    public void SetKind_FirstPersonToOrbit_KeepsEyeAndForward()
    {
        var person = CameraState.CreateDefault().SetKind(CameraKind.FirstPerson);

        var orbit = person.SetKind(CameraKind.Orbit);

        AssertNear(person.GetEyePosition(), orbit.GetEyePosition(), 3);
        AssertNear(person.GetForward(), orbit.GetForward(), 4);
        Assert.Equal(CameraKind.Orbit, orbit.Kind);
    }

    [Fact]
    public void Pan_OrbitMovesCenter_FreeMovesPosition()
    {
        var orbit = CameraState.CreateDefault();
        var movedOrbit = orbit.Pan(10f, 0f);
        Assert.NotEqual(orbit.OrbitCenter, movedOrbit.OrbitCenter);
        Assert.Equal(orbit.Position, movedOrbit.Position);

        var free = orbit.SetKind(CameraKind.Free);
        var movedFree = free.Pan(10f, 0f);
        Assert.Equal(free.OrbitCenter, movedFree.OrbitCenter);
        Assert.NotEqual(free.Position, movedFree.Position);
        Assert.Equal(10f, Vector3.Distance(free.Position, movedFree.Position), 3);
    }

    [Fact]
    public void Zoom_OrbitChangesDistance_FreeMovesAlongForward()
    {
        var orbit = CameraState.CreateDefault();
        var zoomedOrbit = orbit.Zoom(0.5f);
        Assert.Equal(orbit.Distance * 0.5f, zoomedOrbit.Distance, 3);
        Assert.Equal(orbit.Position, zoomedOrbit.Position);

        var free = orbit.SetKind(CameraKind.Free);
        var zoomedFree = free.Zoom(0.5f);
        // factor < 1 时前进；距离（正交参考尺寸）不变。
        Assert.Equal(free.Distance, zoomedFree.Distance);
        var delta = zoomedFree.Position - free.Position;
        Assert.True(Vector3.Dot(delta, free.GetForward()) > 0f);
    }

    [Fact]
    public void Zoom_OrthographicFree_ChangesExtentInsteadOfMoving()
    {
        var free = CameraState.CreateDefault()
            .SetKind(CameraKind.Free)
            .Zoom(0.5f);
        var ortho = (free with { Projection = ProjectionKind.Orthographic }).Zoom(0.5f);

        Assert.Equal(free.Distance * 0.5f, ortho.Distance, 3);
        Assert.Equal(free.Position, ortho.Position);
    }

    [Fact]
    public void OrthographicProjection_UsesDistanceAndAspect()
    {
        var camera = CameraState.CreateDefault() with { Projection = ProjectionKind.Orthographic };
        var matrix = camera.CreateProjectionMatrix(2f);

        // 正交矩阵：M22 = 2 / 高，M11 = 2 / 宽；宽 = 高 × 宽高比。
        Assert.Equal(matrix.M22 / 2f, matrix.M11, 4);
        Assert.Equal(2f / (camera.Distance * 0.6f), matrix.M22, 4);
    }

    [Fact]
    public void PerspectiveProjection_MatchesFieldOfView()
    {
        var camera = CameraState.CreateDefault() with
        {
            FieldOfView = 90f * CameraState.DegreesToRadians,
        };
        var matrix = camera.CreateProjectionMatrix(1f);

        // 90 度视场角、1:1 宽高比时，M11 = 1 / tan(45°) = 1。
        Assert.Equal(1f, matrix.M11, 4);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(1000f)]
    public void ClampFieldOfView_StaysInsideRange(float degrees)
    {
        var radians = CameraState.ClampFieldOfView(degrees * CameraState.DegreesToRadians);

        Assert.InRange(
            radians,
            CameraState.MinimumFieldOfViewDegrees * CameraState.DegreesToRadians,
            CameraState.MaximumFieldOfViewDegrees * CameraState.DegreesToRadians);
    }

    [Fact]
    public void ClampFieldOfView_NonFiniteFallsBackToDefault()
    {
        var radians = CameraState.ClampFieldOfView(float.NaN);

        Assert.Equal(60f * CameraState.DegreesToRadians, radians, 4);
    }

    [Fact]
    public void CreateViewMatrix_DegenerateTargetStillProducesFiniteMatrix()
    {
        var camera = CameraState.CreateDefault()
            .SetKind(CameraKind.Free)
            .LookTo(0f, 0f)
            .MoveTo(Vector3.Zero);

        var matrix = camera.CreateViewMatrix();
        Assert.True(IsFinite(matrix));
        Assert.True(IsOrthonormal(matrix));
    }

    [Fact]
    public void CreateViewMatrix_ForAllKindsIsOrthonormal()
    {
        foreach (var kind in Enum.GetValues<CameraKind>())
        {
            foreach (var projection in Enum.GetValues<ProjectionKind>())
            {
                var camera = CameraState.CreateDefault() with
                {
                    Kind = kind,
                    Projection = projection,
                };

                Assert.True(IsFinite(camera.CreateViewMatrix()));
                Assert.True(IsOrthonormal(camera.CreateViewMatrix()));
                Assert.True(IsFinite(camera.CreateProjectionMatrix(16f / 9f)));
            }
        }
    }

    [Fact]
    public void MoveTo_OrbitKeepsEyeOffsetToCenter()
    {
        var orbit = CameraState.CreateDefault();
        var moved = orbit.MoveTo(new Vector3(500f, 0f, 0f));

        var before = orbit.OrbitCenter - orbit.GetEyePosition();
        var after = moved.OrbitCenter - moved.GetEyePosition();
        AssertNear(before, after, 3);
        Assert.Equal(500f, moved.GetEyePosition().X, 3);
    }

    private static void AssertNear(Vector3 expected, Vector3 actual, int precision)
    {
        Assert.Equal(expected.X, actual.X, precision);
        Assert.Equal(expected.Y, actual.Y, precision);
        Assert.Equal(expected.Z, actual.Z, precision);
    }

    private static bool IsFinite(Matrix4x4 matrix)
        => float.IsFinite(matrix.M11) && float.IsFinite(matrix.M12) && float.IsFinite(matrix.M13)
            && float.IsFinite(matrix.M14) && float.IsFinite(matrix.M21) && float.IsFinite(matrix.M22)
            && float.IsFinite(matrix.M23) && float.IsFinite(matrix.M24) && float.IsFinite(matrix.M31)
            && float.IsFinite(matrix.M32) && float.IsFinite(matrix.M33) && float.IsFinite(matrix.M34)
            && float.IsFinite(matrix.M41) && float.IsFinite(matrix.M42) && float.IsFinite(matrix.M43)
            && float.IsFinite(matrix.M44);

    /// <summary>视图矩阵的旋转部分应正交（没有缩放或镜像）。</summary>
    private static bool IsOrthonormal(Matrix4x4 matrix)
    {
        var right = new Vector3(matrix.M11, matrix.M12, matrix.M13);
        var up = new Vector3(matrix.M21, matrix.M22, matrix.M23);
        var back = new Vector3(matrix.M31, matrix.M32, matrix.M33);

        return MathF.Abs(right.Length() - 1f) < Tolerance
            && MathF.Abs(up.Length() - 1f) < Tolerance
            && MathF.Abs(back.Length() - 1f) < Tolerance
            && MathF.Abs(Vector3.Dot(right, up)) < Tolerance
            && MathF.Abs(Vector3.Dot(right, back)) < Tolerance
            && MathF.Abs(Vector3.Dot(up, back)) < Tolerance;
    }
}

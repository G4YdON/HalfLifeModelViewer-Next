using System.Numerics;
using Xunit;

namespace HalfLifeModelViewer.Rendering.Tests;

public sealed class LightAnglesTests
{
    [Theory]
    [InlineData(0.0, 0.0, 1f, 0f, 0f)]
    [InlineData(90.0, 0.0, 0f, 1f, 0f)]
    [InlineData(180.0, 0.0, -1f, 0f, 0f)]
    [InlineData(-90.0, 0.0, 0f, -1f, 0f)]
    public void FromAngles_MapsHorizontalCompass(double yaw, double pitch, float x, float y, float z)
    {
        var direction = LightAngles.FromAngles(yaw, pitch);

        Assert.Equal(x, direction.X, 4);
        Assert.Equal(y, direction.Y, 4);
        Assert.Equal(z, direction.Z, 4);
    }

    [Fact]
    public void FromAngles_PositiveVerticalPointsUp()
    {
        var up = LightAngles.FromAngles(30.0, 60.0);

        Assert.True(up.Z > 0.8f);
        Assert.Equal(0f, up.X * (float)Math.Tan(30.0 * Math.PI / 180.0) - up.Y, 4);
    }

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(57.5, 50.8)]
    [InlineData(-133.0, -22.5)]
    [InlineData(180.0, 30.0)]
    [InlineData(-180.0, 30.0)]
    [InlineData(45.0, 89.0)]
    [InlineData(45.0, -89.0)]
    public void AngleRoundTrip_IsStable(double yaw, double pitch)
    {
        var direction = LightAngles.FromAngles(yaw, pitch);
        var (roundYaw, roundPitch) = LightAngles.ToAngles(direction);

        Assert.Equal(yaw, roundYaw, 2);
        Assert.Equal(pitch, roundPitch, 2);
    }

    [Fact]
    public void FromAngles_AlwaysReturnsUnitVector()
    {
        foreach (double yaw in new[] { -180.0, -45.5, 0.0, 123.0, 180.0 })
        {
            foreach (double pitch in new[] { -89.0, -10.0, 0.0, 37.0, 89.0 })
            {
                var direction = LightAngles.FromAngles(yaw, pitch);

                Assert.Equal(1f, direction.Length(), 5);
            }
        }
    }

    [Fact]
    public void FromAngles_ClampsToSliderRange()
    {
        var tooFarRight = LightAngles.FromAngles(270.0, 0.0);
        Assert.Equal(-1f, tooFarRight.X, 4);

        var tooHigh = LightAngles.FromAngles(0.0, 120.0);
        Assert.Equal((float)Math.Sin(89.0 * Math.PI / 180.0), tooHigh.Z, 5);

        var notANumber = LightAngles.FromAngles(double.NaN, double.PositiveInfinity);
        Assert.Equal(Vector3.UnitX, notANumber);
    }

    [Theory]
    [InlineData(0f, 0f, 0f)]
    [InlineData(float.NaN, 0f, 1f)]
    [InlineData(float.PositiveInfinity, 1f, 0f)]
    public void ToAngles_DegenerateDirection_ReturnsZero(float x, float y, float z)
    {
        var (yaw, pitch) = LightAngles.ToAngles(new Vector3(x, y, z));

        Assert.Equal(0.0, yaw);
        Assert.Equal(0.0, pitch);
    }

    [Fact]
    public void ToAngles_NormalizesDirectionBeforeMapping()
    {
        var (yaw, pitch) = LightAngles.ToAngles(new Vector3(0f, 0f, 5f));

        Assert.Equal(0.0, yaw);
        Assert.Equal(90.0, pitch, 5);
    }
}

using System.Numerics;

namespace HalfLifeModelViewer.Rendering;

/// <summary>
/// 光源方向与“水平 / 垂直角度”的换算。GoldSrc 坐标：Z 轴竖直，XY 为水平面。
/// 角度用度表示，只在这里和界面层出现，渲染层内部始终用单位方向向量。
/// </summary>
public static class LightAngles
{
    public const double MinimumYawDegrees = -180.0;

    public const double MaximumYawDegrees = 180.0;

    /// <summary>垂直角度留 1° 余量，避免光源正好在正上方时水平角度失去意义。</summary>
    public const double MinimumPitchDegrees = -89.0;

    public const double MaximumPitchDegrees = 89.0;

    /// <summary>
    /// 由水平角度（绕 Z 轴，0° 指向 +X）与垂直角度（相对水平面，正值朝上）求单位方向向量。
    /// 超出范围的角度先夹紧，结果长度恒为 1。
    /// </summary>
    public static Vector3 FromAngles(double yawDegrees, double pitchDegrees)
    {
        double yaw = Clamp(yawDegrees, MinimumYawDegrees, MaximumYawDegrees) * Math.PI / 180.0;
        double pitch = Clamp(pitchDegrees, MinimumPitchDegrees, MaximumPitchDegrees) * Math.PI / 180.0;

        double horizontal = Math.Cos(pitch);
        return new Vector3(
            (float)(horizontal * Math.Cos(yaw)),
            (float)(horizontal * Math.Sin(yaw)),
            (float)Math.Sin(pitch));
    }

    /// <summary>
    /// 由方向向量反求水平 / 垂直角度。零向量或含非有限分量时返回 (0, 0)。
    /// </summary>
    public static (double YawDegrees, double PitchDegrees) ToAngles(Vector3 direction)
    {
        if (!float.IsFinite(direction.X) || !float.IsFinite(direction.Y) || !float.IsFinite(direction.Z))
        {
            return (0.0, 0.0);
        }

        float lengthSquared = direction.LengthSquared();
        if (!float.IsFinite(lengthSquared) || lengthSquared < 1e-12f)
        {
            return (0.0, 0.0);
        }

        var unit = direction / MathF.Sqrt(lengthSquared);
        double pitch = Math.Asin(Clamp(unit.Z, -1f, 1f)) * 180.0 / Math.PI;
        double yaw = Math.Atan2(unit.Y, unit.X) * 180.0 / Math.PI;

        // 规范化 -0，界面上不显示 “-0.0°”。
        return (yaw == 0.0 ? 0.0 : yaw, pitch == 0.0 ? 0.0 : pitch);
    }

    private static double Clamp(double value, double minimum, double maximum)
        => double.IsFinite(value) ? Math.Clamp(value, minimum, maximum) : 0.0;
}

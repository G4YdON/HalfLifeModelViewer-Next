using System.Numerics;

namespace HalfLifeModelViewer.Core.Animation;

/// <summary>
/// GoldSrc 的欧拉角约定：先绕 X、再绕 Y、最后绕 Z（<c>AngleQuaternion</c>），
/// 角度单位为弧度。骨骼表里存的旋转轴就是这套约定下的弧度值。
/// </summary>
public static class StudioEuler
{
    /// <summary>把欧拉角（弧度）转成四元数，与 GoldSrc 的 <c>AngleQuaternion</c> 一致。</summary>
    public static Quaternion ToQuaternion(Vector3 radians)
    {
        float sx = MathF.Sin(radians.X * 0.5f);
        float cx = MathF.Cos(radians.X * 0.5f);
        float sy = MathF.Sin(radians.Y * 0.5f);
        float cy = MathF.Cos(radians.Y * 0.5f);
        float sz = MathF.Sin(radians.Z * 0.5f);
        float cz = MathF.Cos(radians.Z * 0.5f);

        return new Quaternion(
            (sx * cy * cz) - (cx * sy * sz),
            (cx * sy * cz) + (sx * cy * sz),
            (cx * cy * sz) - (sx * sy * cz),
            (cx * cy * cz) + (sx * sy * sz));
    }

    /// <summary>
    /// 四元数对应的旋转矩阵，按列向量约定（与 <see cref="ToQuaternion"/> 配套）。
    /// 先转矩阵再相乘，避免依赖 <see cref="Quaternion"/> 乘法的连接顺序。
    /// </summary>
    public static Matrix4x4 ToMatrix(Quaternion quaternion)
    {
        float lengthSquared = quaternion.LengthSquared();
        if (lengthSquared < 1e-12f)
        {
            return Matrix4x4.Identity;
        }

        Quaternion q = Quaternion.Normalize(quaternion);
        float x = q.X;
        float y = q.Y;
        float z = q.Z;
        float w = q.W;

        return new Matrix4x4(
            1f - (2f * ((y * y) + (z * z))), 2f * ((x * y) - (w * z)), 2f * ((x * z) + (w * y)), 0f,
            2f * ((x * y) + (w * z)), 1f - (2f * ((x * x) + (z * z))), 2f * ((y * z) - (w * x)), 0f,
            2f * ((x * z) - (w * y)), 2f * ((y * z) + (w * x)), 1f - (2f * ((x * x) + (y * y))), 0f,
            0f, 0f, 0f, 1f);
    }

    /// <summary>
    /// 把旋转矩阵拆回 GoldSrc 的 X、Y、Z 欧拉角（弧度）。输入按列向量约定；
    /// 万向锁时把 X 固定为 0，把剩余旋转全部归到 Z。
    /// </summary>
    public static Vector3 ToEuler(Matrix4x4 matrix)
    {
        float sy = -matrix.M31;

        if (sy > 1f)
        {
            sy = 1f;
        }
        else if (sy < -1f)
        {
            sy = -1f;
        }

        float y = MathF.Asin(sy);

        // cos(y) 接近 0 时 X 与 Z 无法分离（万向锁）。
        if (MathF.Abs(matrix.M31) < 0.99999f)
        {
            float x = MathF.Atan2(matrix.M32, matrix.M33);
            float z = MathF.Atan2(matrix.M21, matrix.M11);
            return new Vector3(x, y, z);
        }

        float gimbalX = MathF.Atan2(-matrix.M23, matrix.M22);
        return new Vector3(gimbalX, y, 0f);
    }

    /// <summary>按欧拉角（弧度）构造旋转矩阵，与 <see cref="ToQuaternion"/> 同一约定。</summary>
    public static Matrix4x4 ToMatrix(Vector3 radians) => ToMatrix(ToQuaternion(radians));
}

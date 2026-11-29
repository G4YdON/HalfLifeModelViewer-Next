using System.Numerics;

namespace HalfLifeModelViewer.Rendering;

/// <summary>一条线段，辅助对象的基础图元。</summary>
public readonly record struct LineSegment(Vector3 From, Vector3 To);

/// <summary>NDC 中的矩形，Left/Right 为 X，Bottom/Top 为 Y。</summary>
public readonly record struct NdcRectangle(float Left, float Bottom, float Right, float Top);

/// <summary>辅助对象的纯几何计算，便于单元测试。</summary>
public static class HelperGeometry
{
    /// <summary>盒子的 12 条棱，次序固定便于测试。</summary>
    public static IReadOnlyList<LineSegment> CreateBoxEdges(Vector3 min, Vector3 max)
    {
        var corners = new Vector3[8];
        for (int i = 0; i < 8; i++)
        {
            corners[i] = new Vector3(
                (i & 1) == 0 ? min.X : max.X,
                (i & 2) == 0 ? min.Y : max.Y,
                (i & 4) == 0 ? min.Z : max.Z);
        }

        int[] pairs =
        [
            0, 1, 1, 3, 3, 2, 2, 0,
            4, 5, 5, 7, 7, 6, 6, 4,
            0, 4, 1, 5, 2, 6, 3, 7,
        ];

        var edges = new LineSegment[pairs.Length / 2];
        for (int i = 0; i < edges.Length; i++)
        {
            edges[i] = new LineSegment(corners[pairs[i * 2]], corners[pairs[(i * 2) + 1]]);
        }

        return edges;
    }

    /// <summary>
    /// 在视口中居中放置给定宽高比的矩形，<paramref name="fill"/> 为占视口的比例。
    /// 返回 NDC 坐标，Y 轴向上。
    /// </summary>
    public static NdcRectangle CreateAspectRectangle(float viewportWidth, float viewportHeight, float aspect, float fill = 0.94f)
    {
        if (!float.IsFinite(viewportWidth) || viewportWidth <= 0f
            || !float.IsFinite(viewportHeight) || viewportHeight <= 0f)
        {
            viewportWidth = 1f;
            viewportHeight = 1f;
        }

        if (!float.IsFinite(aspect) || aspect <= 0f)
        {
            aspect = 4f / 3f;
        }

        fill = Math.Clamp(fill, 0.05f, 1f);
        float viewportAspect = viewportWidth / viewportHeight;

        float width;
        float height;
        if (viewportAspect >= aspect)
        {
            height = 2f * fill;
            width = height * aspect / viewportAspect;
        }
        else
        {
            width = 2f * fill;
            height = width * viewportAspect / aspect;
        }

        return new NdcRectangle(-width / 2f, -height / 2f, width / 2f, height / 2f);
    }

    /// <summary>像素坐标（左上原点、Y 向下）转 NDC（中心原点、Y 向上）。</summary>
    public static Vector2 ToNdc(Vector2 pixel, float viewportWidth, float viewportHeight)
    {
        if (viewportWidth <= 0f || viewportHeight <= 0f)
        {
            return Vector2.Zero;
        }

        return new Vector2(
            (pixel.X / viewportWidth * 2f) - 1f,
            1f - (pixel.Y / viewportHeight * 2f));
    }

    /// <summary>
    /// 沿光线方向把模型投影到 Z=0 地面的矩阵（行向量约定，GoldSrc 坐标系）。
    /// <paramref name="lightDirection"/> 为表面指向光源的方向，Z 分量应大于 0。
    /// </summary>
    public static Matrix4x4 CreateShadowProjection(Vector3 lightDirection, float height)
    {
        float lz = MathF.Max(0.25f, MathF.Abs(lightDirection.Z));
        float lx = lightDirection.X / lz;
        float ly = lightDirection.Y / lz;

        return new Matrix4x4(
            1f, 0f, 0f, 0f,
            0f, 1f, 0f, 0f,
            -lx, -ly, 0f, 0f,
            lx * height, ly * height, height, 1f);
    }

    /// <summary>按 X/Y/Z 开关生成镜像矩阵；未开启任何轴时返回单位矩阵。</summary>
    public static Matrix4x4 CreateMirror(bool mirrorX, bool mirrorY, bool mirrorZ)
    {
        if (!mirrorX && !mirrorY && !mirrorZ)
        {
            return Matrix4x4.Identity;
        }

        return Matrix4x4.CreateScale(
            mirrorX ? -1f : 1f,
            mirrorY ? -1f : 1f,
            mirrorZ ? -1f : 1f);
    }
}

using System.Numerics;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Core.Textures;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>纹理预览位图。</summary>
/// <param name="Pixels">BGRA8，行优先，长度为 <c>Width * Height * 4</c>。</param>
internal readonly record struct TexturePreviewBitmap(int Width, int Height, byte[] Pixels);

/// <summary>把索引色纹理与 UV 线框合成为预览位图；全部在 CPU 上完成，不占用 GPU 资源。</summary>
internal static class TexturePreview
{
    /// <summary>位图单边上限：放大时按整数倍栅格化以保持像素锐利，超过上限后交给控件拉伸。</summary>
    public const int MaxRasterSize = 2048;

    /// <summary>当前显示倍率下的整数栅格倍率，至少为 1。</summary>
    public static int GetRasterScale(double scale, int width, int height)
    {
        int raster = (int)Math.Floor(scale + 1e-6);
        while (raster > 1 && (width * raster > MaxRasterSize || height * raster > MaxRasterSize))
        {
            raster--;
        }

        return Math.Max(1, raster);
    }

    /// <summary>
    /// 合成预览。<paramref name="triangles"/> 为纹素坐标下的三角形顶点；
    /// <paramref name="overlay"/> 为 false 时只画线框，不画纹理。
    /// </summary>
    public static TexturePreviewBitmap Compose(
        StudioTexture texture,
        int topColor,
        int bottomColor,
        IReadOnlyList<Vector2>? triangles,
        bool overlay,
        bool antiAlias,
        int raster)
    {
        ArgumentNullException.ThrowIfNull(texture);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(raster);

        int width = texture.Width;
        int height = texture.Height;
        var source = TextureConverter.Convert(texture, topColor, bottomColor).Bgra32;
        int targetWidth = width * raster;
        int targetHeight = height * raster;
        var target = new byte[targetWidth * targetHeight * 4];

        if (triangles is null || overlay)
        {
            Upscale(source, width, height, raster, target, targetWidth);
        }
        else
        {
            // 只显示线框时用固定深色底，避免线条颜色随主题失效。
            Array.Fill(target, (byte)40);
            for (int i = 3; i < target.Length; i += 4)
            {
                target[i] = 255;
            }
        }

        if (triangles is not null)
        {
            // UV 线统一画白色：叠在贴图上时深色/浅色都清晰，只显示线框时也保持高对比。
            bool black = false;
            for (int i = 0; i + 2 < triangles.Count; i += 3)
            {
                DrawLine(target, targetWidth, targetHeight, triangles[i], triangles[i + 1], raster, black, antiAlias);
                DrawLine(target, targetWidth, targetHeight, triangles[i + 1], triangles[i + 2], raster, black, antiAlias);
                DrawLine(target, targetWidth, targetHeight, triangles[i + 2], triangles[i], raster, black, antiAlias);
            }
        }

        return new TexturePreviewBitmap(targetWidth, targetHeight, target);
    }

    private static void Upscale(byte[] source, int width, int height, int raster, byte[] target, int targetWidth)
    {
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int sourceOffset = (y * width + x) * 4;
                for (int dy = 0; dy < raster; dy++)
                {
                    int rowStart = ((y * raster + dy) * targetWidth + x * raster) * 4;
                    for (int dx = 0; dx < raster; dx++)
                    {
                        Array.Copy(source, sourceOffset, target, rowStart + dx * 4, 4);
                    }
                }
            }
        }
    }

    private static void DrawLine(
        byte[] target, int width, int height, Vector2 a, Vector2 b, int raster, bool black, bool antiAlias)
    {
        float x0 = a.X * raster;
        float y0 = a.Y * raster;
        float x1 = b.X * raster;
        float y1 = b.Y * raster;

        if (antiAlias)
        {
            DrawAntialiased(target, width, height, x0, y0, x1, y1, black);
        }
        else
        {
            DrawHard(target, width, height, (int)MathF.Round(x0), (int)MathF.Round(y0),
                (int)MathF.Round(x1), (int)MathF.Round(y1), black);
        }
    }

    /// <summary>Bresenham 直线：每个像素只有画或不画两种状态。</summary>
    private static void DrawHard(byte[] target, int width, int height, int x0, int y0, int x1, int y1, bool black)
    {
        int dx = Math.Abs(x1 - x0);
        int dy = -Math.Abs(y1 - y0);
        int stepX = x0 < x1 ? 1 : -1;
        int stepY = y0 < y1 ? 1 : -1;
        int error = dx + dy;

        while (true)
        {
            Blend(target, width, height, x0, y0, black, 1f);
            if (x0 == x1 && y0 == y1)
            {
                return;
            }

            int twice = 2 * error;
            if (twice >= dy)
            {
                error += dy;
                x0 += stepX;
            }

            if (twice <= dx)
            {
                error += dx;
                y0 += stepY;
            }
        }
    }

    /// <summary>Wu 直线：按覆盖率混合相邻两个像素。</summary>
    private static void DrawAntialiased(byte[] target, int width, int height, float x0, float y0, float x1, float y1, bool black)
    {
        bool steep = MathF.Abs(y1 - y0) > MathF.Abs(x1 - x0);
        if (steep)
        {
            (x0, y0) = (y0, x0);
            (x1, y1) = (y1, x1);
        }

        if (x0 > x1)
        {
            (x0, x1) = (x1, x0);
            (y0, y1) = (y1, y0);
        }

        float gradient = x1 - x0 == 0 ? 1 : (y1 - y0) / (x1 - x0);

        float xEnd = MathF.Round(x0);
        float yEnd = y0 + (gradient * (xEnd - x0));
        float gap = 1 - Fraction(x0 + 0.5f);
        int x = (int)xEnd;
        int y = (int)MathF.Floor(yEnd);
        Blend(target, width, height, steep, x, y, black, (1 - Fraction(yEnd)) * gap);
        Blend(target, width, height, steep, x, y + 1, black, Fraction(yEnd) * gap);

        float yEnd2 = y1 + (gradient * (MathF.Round(x1) - x1));
        float gap2 = Fraction(x1 + 0.5f);
        int xLast = (int)MathF.Round(x1);
        int yLast = (int)MathF.Floor(yEnd2);
        Blend(target, width, height, steep, xLast, yLast, black, (1 - Fraction(yEnd2)) * gap2);
        Blend(target, width, height, steep, xLast, yLast + 1, black, Fraction(yEnd2) * gap2);

        float intery = yEnd + gradient;
        for (int i = x + 1; i < xLast; i++)
        {
            int iy = (int)MathF.Floor(intery);
            Blend(target, width, height, steep, i, iy, black, 1 - Fraction(intery));
            Blend(target, width, height, steep, i, iy + 1, black, Fraction(intery));
            intery += gradient;
        }
    }

    private static float Fraction(float value) => value - MathF.Floor(value);

    /// <summary>按覆盖率把像素混向黑色或白色；落在位图外的点跳过。</summary>
    private static void Blend(byte[] target, int width, int height, bool swap, int x, int y, bool black, float coverage)
    {
        if (swap)
        {
            (x, y) = (y, x);
        }

        Blend(target, width, height, x, y, black, coverage);
    }

    private static void Blend(byte[] target, int width, int height, int x, int y, bool black, float coverage)
    {
        if (coverage <= 0 || (uint)x >= (uint)width || (uint)y >= (uint)height)
        {
            return;
        }

        int offset = (y * width + x) * 4;
        byte targetValue = black ? (byte)0 : (byte)255;
        for (int channel = 0; channel < 4; channel++)
        {
            byte from = target[offset + channel];
            byte to = channel == 3 ? (byte)255 : targetValue;
            target[offset + channel] = (byte)MathF.Round(from + ((to - from) * coverage));
        }
    }
}

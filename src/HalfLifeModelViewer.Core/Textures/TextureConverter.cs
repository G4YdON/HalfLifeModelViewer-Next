using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer.Core.Textures;

/// <summary>BGRA8 像素缓冲，行优先，每像素 4 字节。</summary>
public readonly record struct TextureImage(int Width, int Height, byte[] Bgra32);

/// <summary>把索引色纹理转换成渲染层可直接上传的 BGRA8 图像。</summary>
public static class TextureConverter
{
    private const int PaletteEntryCount = 256;
    private const int PaletteStride = 3;
    private const int TransparentIndex = 255;

    /// <summary>
    /// 转换纹理。调色板索引 255 在 <see cref="StudioTextureFlags.Masked"/> 下输出完全透明。
    /// <paramref name="topColor"/> and <paramref name="bottomColor"/> 都非零时，
    /// 按两者在调色板中的颜色做线性重映射；两者为零表示保持原调色板。
    /// </summary>
    public static TextureImage Convert(StudioTexture texture, int topColor = 0, int bottomColor = 0)
    {
        ArgumentNullException.ThrowIfNull(texture);

        int width = texture.Width;
        int height = texture.Height;
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentException($"Texture {texture.Name} has invalid dimensions: {width}×{height}.", nameof(texture));
        }

        var pixels = texture.Pixels.Span;
        if (pixels.Length < width * height)
        {
            throw new ArgumentException(
                $"Texture {texture.Name} pixel count {pixels.Length} is less than {width}×{height}.",
                nameof(texture));
        }

        var palette = texture.Palette.Span;
        if (palette.Length < PaletteEntryCount * PaletteStride)
        {
            throw new ArgumentException(
                $"Texture {texture.Name} palette length {palette.Length} is less than 768 bytes.",
                nameof(texture));
        }

        var lookup = BuildLookup(palette, texture.Flags, topColor, bottomColor);
        var output = new byte[width * height * 4];

        for (int i = 0; i < width * height; i++)
        {
            int offset = i * 4;
            int entry = pixels[i] * 4;
            output[offset] = lookup[entry];
            output[offset + 1] = lookup[entry + 1];
            output[offset + 2] = lookup[entry + 2];
            output[offset + 3] = lookup[entry + 3];
        }

        return new TextureImage(width, height, output);
    }

    /// <summary>构建 256 项 BGRA 查找表，避免逐像素判断标志位。</summary>
    private static byte[] BuildLookup(
        ReadOnlySpan<byte> palette,
        StudioTextureFlags flags,
        int topColor,
        int bottomColor)
    {
        var lookup = new byte[PaletteEntryCount * 4];

        for (int i = 0; i < PaletteEntryCount; i++)
        {
            int offset = i * 4;
            lookup[offset] = palette[i * PaletteStride + 2];
            lookup[offset + 1] = palette[i * PaletteStride + 1];
            lookup[offset + 2] = palette[i * PaletteStride];
            lookup[offset + 3] = 255;
        }

        if ((flags & StudioTextureFlags.Masked) != 0)
        {
            lookup[TransparentIndex * 4 + 3] = 0;
        }

        int top = Math.Clamp(topColor, 0, PaletteEntryCount - 1);
        int bottom = Math.Clamp(bottomColor, 0, PaletteEntryCount - 1);
        if (top > 0 && bottom > top)
        {
            for (int i = top; i <= bottom; i++)
            {
                float t = (i - top) / (float)(bottom - top);
                int offset = i * 4;
                for (int channel = 0; channel < 3; channel++)
                {
                    // 查找表按 BGRA 排列，调色板按 RGB 排列，因此倒序取通道。
                    int paletteChannel = 2 - channel;
                    byte from = palette[(top * PaletteStride) + paletteChannel];
                    byte to = palette[(bottom * PaletteStride) + paletteChannel];
                    lookup[offset + channel] = (byte)MathF.Round(from + ((to - from) * t));
                }
            }
        }

        return lookup;
    }
}

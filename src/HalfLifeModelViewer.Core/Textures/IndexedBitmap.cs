namespace HalfLifeModelViewer.Core.Textures;

/// <summary>
/// 8 位索引色图像：行优先的调色板索引像素，加上 256 项 RGB 调色板（768 字节）。
/// 与 <c>.mdl</c> 纹理数据的内存布局一致，可直接用于导入纹理。
/// </summary>
public sealed class IndexedBitmap
{
    /// <summary>调色板 256 项 × RGB 3 字节。</summary>
    public const int PaletteSize = 768;

    /// <summary>调色板项数。</summary>
    public const int PaletteEntryCount = 256;

    public IndexedBitmap(int width, int height, byte[] pixels, byte[] palette)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentNullException.ThrowIfNull(pixels);
        ArgumentNullException.ThrowIfNull(palette);

        long expected = (long)width * height;
        if (expected > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(width), $"Image size {width}×{height} is too large.");
        }

        if (pixels.Length != expected)
        {
            throw new ArgumentException(
                $"Pixel count {pixels.Length} does not match {width}×{height} = {expected}.", nameof(pixels));
        }

        if (palette.Length != PaletteSize)
        {
            throw new ArgumentException(
                $"Palette must be {PaletteSize} bytes (256 RGB entries), actual {palette.Length}.", nameof(palette));
        }

        Width = width;
        Height = height;
        Pixels = pixels;
        Palette = palette;
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>每像素一个调色板索引，行优先，长度为 <c>Width * Height</c>。</summary>
    public byte[] Pixels { get; }

    /// <summary>256 项 RGB 调色板，长度为 768。</summary>
    public byte[] Palette { get; }
}

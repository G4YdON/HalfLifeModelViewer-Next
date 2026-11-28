using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Core.Textures;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

public sealed class TextureConverterTests
{
    [Fact]
    public void ConvertsPaletteToBgra()
    {
        var palette = new byte[768];
        palette[3] = 0x10;
        palette[4] = 0x20;
        palette[5] = 0x30;

        var texture = CreateTexture(2, 1, [1, 1], palette);

        var image = TextureConverter.Convert(texture);

        Assert.Equal(2, image.Width);
        Assert.Equal(1, image.Height);
        // 调色板为 RGB，输出为 BGRA。
        Assert.Equal(new byte[] { 0x30, 0x20, 0x10, 0xFF, 0x30, 0x20, 0x10, 0xFF }, image.Bgra32);
    }

    [Fact]
    public void MaskedTexture_Index255IsTransparent()
    {
        var palette = new byte[768];
        palette[765] = 0xFF;
        palette[766] = 0xFF;
        palette[767] = 0xFF;

        var texture = CreateTexture(2, 1, [0, 255], palette, StudioTextureFlags.Masked);

        var image = TextureConverter.Convert(texture);

        Assert.Equal(0xFF, image.Bgra32[3]);
        Assert.Equal(0x00, image.Bgra32[7]);
    }

    [Fact]
    public void UnmaskedTexture_Index255IsOpaque()
    {
        var texture = CreateTexture(1, 1, [255], new byte[768]);

        var image = TextureConverter.Convert(texture);

        Assert.Equal(0xFF, image.Bgra32[3]);
    }

    [Fact]
    public void Remap_InterpolatesBetweenTopAndBottomColors()
    {
        var palette = new byte[768];
        palette[(1 * 3) + 0] = 0;
        palette[(3 * 3) + 0] = 200;

        var texture = CreateTexture(3, 1, [1, 2, 3], palette);

        var image = TextureConverter.Convert(texture, topColor: 1, bottomColor: 3);

        // 索引 2 位于端点中间，红色通道约为 100。
        Assert.Equal(0, image.Bgra32[2]);
        Assert.InRange(image.Bgra32[6], 99, 101);
        Assert.Equal(200, image.Bgra32[10]);
    }

    [Fact]
    public void InvalidSize_Throws()
    {
        var texture = CreateTexture(2, 2, [0, 0, 0, 0], new byte[768]);
        texture.Width = 0;

        Assert.Throws<ArgumentException>(() => TextureConverter.Convert(texture));
    }

    private static StudioTexture CreateTexture(
        int width,
        int height,
        byte[] pixels,
        byte[] palette,
        StudioTextureFlags flags = StudioTextureFlags.None)
        => new()
        {
            Name = "test.bmp",
            Width = width,
            Height = height,
            Pixels = pixels,
            Palette = palette,
            Flags = flags,
        };
}

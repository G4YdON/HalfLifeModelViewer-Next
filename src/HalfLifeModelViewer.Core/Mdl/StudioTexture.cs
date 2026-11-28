namespace HalfLifeModelViewer.Core.Mdl;

public sealed class StudioTexture
{
    public int Index { get; set; }

    public string Name { get; set; } = string.Empty;

    public StudioTextureFlags Flags { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }

    /// <summary>每像素一个调色板索引，行优先，长度为 <c>Width * Height</c>。</summary>
    public ReadOnlyMemory<byte> Pixels { get; set; }

    /// <summary>256 项 RGB 调色板，长度为 768。</summary>
    public ReadOnlyMemory<byte> Palette { get; set; }

    /// <summary>是否来自外部 <c>&lt;name&gt;T.mdl</c> 文件。</summary>
    public bool IsExternal { get; set; }
}

[Flags]
public enum StudioTextureFlags
{
    None = 0,
    FlatShade = 0x0001,
    Chrome = 0x0002,
    FullBright = 0x0004,
    Mipmaps = 0x0008,
    Alpha = 0x0010,
    Additive = 0x0020,
    Masked = 0x0040,
}

public sealed class StudioSkinFamily
{
    public int Index { get; set; }

    /// <summary>每个皮肤引用对应的纹理序号。</summary>
    public IReadOnlyList<int> TextureIndices { get; set; } = Array.Empty<int>();
}

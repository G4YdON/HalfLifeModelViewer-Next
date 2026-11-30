using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer.Core.Editing;

/// <summary>修改一张纹理的名称；只在内存中生效。</summary>
public sealed class RenameTextureCommand(int textureIndex, string name) : IModelCommand
{
    /// <summary>名称字段固定 64 字节，含结尾零。</summary>
    public const int MaxNameBytes = 63;

    private string _oldName = string.Empty;

    public string Title => "Rename Texture";

    public ModelChangeKind ChangeKind => ModelChangeKind.Metadata;

    public void Execute(StudioModelDocument document)
    {
        StudioTexture texture = Get(document);
        _oldName = texture.Name;
        texture.Name = name;
    }

    public void Undo(StudioModelDocument document) => Get(document).Name = _oldName;

    /// <summary>
    /// 名称是否合法：非空、无首尾空白、长度不超过字段、能用 Windows-1252 写进名称字段、
    /// 不与其他纹理重名。
    /// </summary>
    public static bool IsValidName(StudioModelDocument document, int textureIndex, string name)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(name);

        if (name.Length is 0 or > MaxNameBytes || name != name.Trim())
        {
            return false;
        }

        // 保存时按 Windows-1252 写回，不能表示的字符会让保存失败，这里提前拒绝。
        if (!NameCodec.TryEncode(name, MaxNameBytes, out _))
        {
            return false;
        }

        for (int i = 0; i < document.Textures.Count; i++)
        {
            if (i != textureIndex && string.Equals(document.Textures[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private StudioTexture Get(StudioModelDocument document)
    {
        var textures = document.Textures;
        return (uint)textureIndex < (uint)textures.Count
            ? textures[textureIndex]
            : throw new ArgumentOutOfRangeException(nameof(textureIndex));
    }
}

using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer.Core.Editing;

/// <summary>修改一张纹理的标志位，例如 Chrome、Additive、Masked。</summary>
public sealed class SetTextureFlagsCommand(int textureIndex, StudioTextureFlags flags) : IModelCommand
{
    private StudioTextureFlags _oldFlags;

    public string Title => "Set Texture Flags";

    public ModelChangeKind ChangeKind => ModelChangeKind.Textures;

    public IReadOnlyCollection<int> AffectedTextures => [textureIndex];

    public void Execute(StudioModelDocument document)
    {
        StudioTexture texture = Get(document);
        _oldFlags = texture.Flags;
        texture.Flags = flags;
    }

    public void Undo(StudioModelDocument document) => Get(document).Flags = _oldFlags;

    private StudioTexture Get(StudioModelDocument document)
    {
        var textures = document.Textures;
        return (uint)textureIndex < (uint)textures.Count
            ? textures[textureIndex]
            : throw new ArgumentOutOfRangeException(nameof(textureIndex));
    }
}

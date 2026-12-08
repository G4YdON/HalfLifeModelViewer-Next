using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Core.Textures;

namespace HalfLifeModelViewer.Core.Editing;

/// <summary>
/// 导入一张 8 位索引色图像作为纹理。尺寸不变时只替换像素与调色板；
/// 尺寸变化时同时按比例缩放所有使用该纹理的网格的 S/T（GoldSrc 的 S/T 是绝对像素坐标），
/// 并由 <see cref="StudioModelWriter"/> 把新像素追加到文件末尾、更新纹理表。
/// </summary>
public sealed class ImportTextureCommand : IModelCommand
{
    private readonly int _textureIndex;
    private readonly IndexedBitmap _image;
    private TextureSnapshot _oldTexture;
    private MeshSnapshot[] _oldMeshes = [];
    private short[][] _newCommands = [];

    public ImportTextureCommand(int textureIndex, IndexedBitmap image)
    {
        ArgumentNullException.ThrowIfNull(image);
        _textureIndex = textureIndex;
        _image = image;
    }

    public string Title => "Import Texture";

    public ModelChangeKind ChangeKind => ModelChangeKind.Textures;

    public IReadOnlyCollection<int> AffectedTextures => [_textureIndex];

    /// <summary>
    /// 尺寸能否改变。多个皮肤族共用同一批网格的 S/T 时，如果该纹理只被其中一部分皮肤族使用，
    /// 改尺寸会让其它皮肤的 UV 错位，因此必须保持原尺寸（与参考项目的校验一致）。
    /// </summary>
    public static bool CanResize(StudioModelDocument document, int textureIndex)
    {
        ArgumentNullException.ThrowIfNull(document);

        var families = document.SkinFamilies;
        if (families.Count <= 1)
        {
            return true;
        }

        int slots = families[0].TextureIndices.Count;
        foreach (StudioSkinFamily family in families)
        {
            if (family.TextureIndices.Count != slots)
            {
                return false;
            }
        }

        for (int slot = 0; slot < slots; slot++)
        {
            int count = 0;
            foreach (StudioSkinFamily family in families)
            {
                if (family.TextureIndices[slot] == textureIndex)
                {
                    count++;
                }
            }

            if (count != 0 && count != families.Count)
            {
                return false;
            }
        }

        return true;
    }

    public void Execute(StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        StudioTexture texture = Get(document);
        _oldTexture = TextureSnapshot.From(texture);

        _oldMeshes = CaptureMeshes(document, _textureIndex);
        _newCommands = BuildScaledCommands(document, _textureIndex, texture, _image);

        ApplyTexture(texture, _image);
        if (_newCommands.Length > 0)
        {
            ApplyCommands(_oldMeshes, _newCommands);
        }
    }

    public void Undo(StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        ApplyTexture(Get(document), _oldTexture);
        ApplyCommands(_oldMeshes, _oldMeshes.Select(mesh => mesh.Commands.ToArray()).ToArray());
    }

    private static short[][] BuildScaledCommands(
        StudioModelDocument document,
        int textureIndex,
        StudioTexture texture,
        IndexedBitmap image)
    {
        if (texture.Width == image.Width && texture.Height == image.Height)
        {
            return [];
        }

        if (!CanResize(document, textureIndex))
        {
            throw new InvalidOperationException(
                $"Texture {texture.Name} is used by only some skin families; its size must stay "
                + $"{texture.Width}×{texture.Height} so the shared UV coordinates remain valid.");
        }

        if (texture.Width <= 0 || texture.Height <= 0)
        {
            throw new InvalidOperationException(
                $"Texture {texture.Name} has invalid size {texture.Width}×{texture.Height}.");
        }

        double scaleX = (double)image.Width / texture.Width;
        double scaleY = (double)image.Height / texture.Height;

        StudioMesh[] meshes = MeshesUsingTexture(document, textureIndex);
        var commands = new short[meshes.Length][];
        for (int i = 0; i < meshes.Length; i++)
        {
            commands[i] = ScaleCommands(meshes[i].TriangleCommands.Span, scaleX, scaleY, texture.Name);
        }

        return commands;
    }

    /// <summary>按比例缩放三角形命令里的 S/T，其余字段原样保留。</summary>
    private static short[] ScaleCommands(ReadOnlySpan<short> commands, double scaleX, double scaleY, string name)
    {
        var scaled = commands.ToArray();
        int cursor = 0;

        while (cursor < scaled.Length)
        {
            short count = scaled[cursor++];
            if (count == 0)
            {
                return scaled;
            }

            int corners = Math.Abs((int)count);
            if (cursor + (corners * 4) > scaled.Length)
            {
                throw new InvalidOperationException($"Texture {name} is referenced by a malformed mesh.");
            }

            for (int i = 0; i < corners; i++)
            {
                int offset = cursor + (i * 4);
                scaled[offset + 2] = ScaleCoordinate(scaled[offset + 2], scaleX);
                scaled[offset + 3] = ScaleCoordinate(scaled[offset + 3], scaleY);
            }

            cursor += corners * 4;
        }

        throw new InvalidOperationException($"Texture {name} is referenced by a mesh without an end marker.");
    }

    private static short ScaleCoordinate(short value, double scale)
        => (short)Math.Clamp(Math.Round(value * scale), short.MinValue, short.MaxValue);

    private static MeshSnapshot[] CaptureMeshes(StudioModelDocument document, int textureIndex)
    {
        var snapshots = new List<MeshSnapshot>();
        foreach (StudioMesh mesh in MeshesUsingTexture(document, textureIndex))
        {
            snapshots.Add(new MeshSnapshot(mesh, mesh.TriangleCommands));
        }

        return snapshots.ToArray();
    }

    private static StudioMesh[] MeshesUsingTexture(StudioModelDocument document, int textureIndex)
    {
        var meshes = new List<StudioMesh>();

        foreach (StudioBodyPart part in document.BodyParts)
        {
            foreach (StudioSubModel subModel in part.SubModels)
            {
                foreach (StudioMesh mesh in subModel.Meshes)
                {
                    if (UsesTexture(document, mesh, textureIndex))
                    {
                        meshes.Add(mesh);
                    }
                }
            }
        }

        return meshes.ToArray();
    }

    private static bool UsesTexture(StudioModelDocument document, StudioMesh mesh, int textureIndex)
    {
        if (document.SkinFamilies.Count == 0)
        {
            return mesh.SkinRef == textureIndex;
        }

        foreach (StudioSkinFamily family in document.SkinFamilies)
        {
            if ((uint)mesh.SkinRef < (uint)family.TextureIndices.Count
                && family.TextureIndices[mesh.SkinRef] == textureIndex)
            {
                return true;
            }
        }

        return false;
    }

    private static void ApplyTexture(StudioTexture texture, IndexedBitmap image)
    {
        texture.Width = image.Width;
        texture.Height = image.Height;
        texture.Pixels = image.Pixels;
        texture.Palette = image.Palette;
    }

    private static void ApplyTexture(StudioTexture texture, TextureSnapshot snapshot)
    {
        texture.Width = snapshot.Width;
        texture.Height = snapshot.Height;
        texture.Pixels = snapshot.Pixels;
        texture.Palette = snapshot.Palette;
    }

    private static void ApplyCommands(MeshSnapshot[] meshes, short[][] commands)
    {
        if (commands.Length != meshes.Length)
        {
            throw new InvalidOperationException("Mesh command stream count changed unexpectedly.");
        }

        for (int i = 0; i < meshes.Length; i++)
        {
            meshes[i].Mesh.TriangleCommands = commands[i];
        }
    }

    private StudioTexture Get(StudioModelDocument document)
    {
        var textures = document.Textures;
        return (uint)_textureIndex < (uint)textures.Count
            ? textures[_textureIndex]
            : throw new ArgumentOutOfRangeException(nameof(_textureIndex));
    }

    private readonly record struct TextureSnapshot(
        int Width,
        int Height,
        ReadOnlyMemory<byte> Pixels,
        ReadOnlyMemory<byte> Palette)
    {
        public static TextureSnapshot From(StudioTexture texture)
            => new(texture.Width, texture.Height, texture.Pixels, texture.Palette);
    }

    private readonly record struct MeshSnapshot(StudioMesh Mesh, ReadOnlyMemory<short> Commands);
}

using System.Buffers.Binary;
using System.IO;

namespace HalfLifeModelViewer.Core.Mdl;

/// <summary>
/// 把文档里可编辑的字段写回 <c>.mdl</c>。做法是「就地补丁」：按原文件布局把固定长度的
/// 字段覆盖掉，其余字节原样保留——不重新序列化整个文件，因此不会丢未知数据、不会打乱偏移，
/// 也不需要处理序列组等外部文件。
/// 目前可编辑字段是纹理名称与纹理标志；纹理在外部 <c>&lt;name&gt;T.mdl</c> 里时改的是那个文件。
/// </summary>
public static class StudioModelWriter
{
    /// <summary>只支持 IDST v10，与加载器一致。</summary>
    private const int SupportedVersion = 10;

    private const int TextureCountOffset = 180;
    private const int TextureTableOffset = 184;
    private const int TextureSize = 80;
    private const int TextureNameOffset = 0;
    private const int TextureNameBytes = 64;
    private const int TextureFlagsOffset = 64;

    /// <summary>
    /// 保存文档中可编辑的字段。返回实际写入的文件路径（主文件，或外部纹理文件）；
    /// 没有纹理、也就没有可写字段时返回空列表。成功后清除文档的修改标记。
    /// </summary>
    public static IReadOnlyList<string> Save(StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (document.Textures.Count == 0)
        {
            // 没有纹理就没有可写字段，不必重写文件。
            document.MarkSaved();
            return Array.Empty<string>();
        }

        string mainPath = document.FilePath;
        byte[] mainBytes = File.ReadAllBytes(mainPath);
        TextureLayout layout = ReadLayout(mainBytes, mainPath);

        if (layout.Count > 0 && layout.Index == 0)
        {
            // 纹理表在主文件之外：改 <name>T.mdl，主文件不动。
            string fileName = ModelFiles.SidecarName(mainPath, "T");
            string texturePath = ModelFiles.FindSibling(mainPath, fileName)
                ?? throw new MdlSaveException(
                    $"Cannot save {Path.GetFileName(mainPath)}: external texture file {fileName} is missing.");

            byte[] textureBytes = File.ReadAllBytes(texturePath);
            TextureLayout textureLayout = ReadLayout(textureBytes, texturePath);
            PatchTextures(textureBytes, textureLayout, document, texturePath);
            WriteAtomic(texturePath, textureBytes);
            document.MarkSaved();
            return new[] { texturePath };
        }

        PatchTextures(mainBytes, layout, document, mainPath);
        WriteAtomic(mainPath, mainBytes);
        document.MarkSaved();
        return new[] { mainPath };
    }

    /// <summary>把每张纹理的名称与标志写进纹理表。数量对不上说明磁盘上的文件已经被改过。</summary>
    private static void PatchTextures(
        byte[] bytes,
        TextureLayout layout,
        StudioModelDocument document,
        string path)
    {
        if (layout.Count != document.Textures.Count)
        {
            throw new MdlSaveException(
                $"Cannot save {Path.GetFileName(path)}: the file now contains {layout.Count} textures, "
                + $"but the loaded model has {document.Textures.Count}. The file changed on disk; reopen it and edit again.");
        }

        foreach (StudioTexture texture in document.Textures)
        {
            if ((uint)texture.Index >= (uint)layout.Count)
            {
                throw new MdlSaveException(
                    $"Texture index {texture.Index} is out of range 0–{layout.Count - 1} ({Path.GetFileName(path)}).");
            }

            if (!NameCodec.TryEncode(texture.Name, TextureNameBytes - 1, out byte[] name))
            {
                throw new MdlSaveException(
                    $"Texture {texture.Index} name \"{texture.Name}\" cannot be written to a .mdl name field "
                    + $"(Windows-1252 only, at most {TextureNameBytes - 1} bytes).");
            }

            int offset = layout.Index + texture.Index * TextureSize;

            // 先清零再写：旧名字更长时不会留下尾巴。
            bytes.AsSpan(offset + TextureNameOffset, TextureNameBytes).Clear();
            name.CopyTo(bytes.AsSpan(offset + TextureNameOffset));
            BinaryPrimitives.WriteInt32LittleEndian(
                bytes.AsSpan(offset + TextureFlagsOffset, sizeof(int)), (int)texture.Flags);
        }
    }

    /// <summary>读取纹理表位置并校验文件结构，确保补丁落在正确的地方。</summary>
    private static TextureLayout ReadLayout(byte[] bytes, string path)
    {
        var buffer = new MdlBuffer(bytes, path);

        string id = NameCodec.Decode(buffer.Slice(0, 4, "File ID"));
        if (!string.Equals(id, "IDST", StringComparison.Ordinal))
        {
            throw new MdlSaveException($"{Path.GetFileName(path)} is not an IDST model file (file ID \"{id}\").");
        }

        int version = buffer.ReadInt32(4, "Version");
        if (version != SupportedVersion)
        {
            throw new MdlSaveException(
                $"{Path.GetFileName(path)} has version {version}, only {SupportedVersion} can be saved (path {path}).");
        }

        int length = buffer.ReadInt32(72, "File length");
        if (length > bytes.Length)
        {
            throw new MdlSaveException(
                $"{Path.GetFileName(path)} is truncated: header declares {length} bytes, actual {bytes.Length}.");
        }

        int count = buffer.ReadInt32(TextureCountOffset, "Texture count");
        int index = buffer.ReadInt32(TextureTableOffset, "Texture table offset");

        if (count < 0)
        {
            throw new MdlSaveException($"{Path.GetFileName(path)} has negative texture count {count}.");
        }

        buffer.EnsureArray(index, count, TextureSize, "Texture table");
        return new TextureLayout(count, index);
    }

    /// <summary>先写同目录的临时文件再替换，避免写到一半留下损坏的模型。</summary>
    private static void WriteAtomic(string path, byte[] bytes)
    {
        string tempPath = path + ".saving";
        try
        {
            File.WriteAllBytes(tempPath, bytes);

            if (File.Exists(path))
            {
                // Replace 保留原文件的属性与 ACL，比直接覆盖稳。
                File.Replace(tempPath, path, destinationBackupFileName: null);
            }
            else
            {
                File.Move(tempPath, path);
            }
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch (IOException)
                {
                    // 临时文件删不掉不影响结果，下次保存会覆盖它。
                }
            }
        }
    }

    private readonly record struct TextureLayout(int Count, int Index);
}

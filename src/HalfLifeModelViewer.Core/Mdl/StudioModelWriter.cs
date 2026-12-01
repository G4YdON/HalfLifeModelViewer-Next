using System.Buffers.Binary;
using System.IO;

namespace HalfLifeModelViewer.Core.Mdl;

/// <summary>
/// 把文档里可编辑的字段写回 <c>.mdl</c>。做法是「就地补丁」：按原文件布局把固定长度的
/// 字段覆盖掉，其余字节原样保留——不重新序列化整个文件，因此不会丢未知数据、不会打乱偏移，
/// 也不需要处理序列组等外部文件。
/// 目前可编辑字段是纹理名称、纹理标志、序列事件（帧号、事件编号、选项）与碰撞盒的 Hitgroup。
/// 纹理在外部 <c>&lt;name&gt;T.mdl</c> 里时改的是那个文件；事件总在主文件里。
/// 事件数量没变时原地改写那 76 字节的表项；增删事件会改变表的大小，此时把该序列的事件表
/// 追加到文件末尾并更新序列头里的偏移与数量（旧表作废，不影响其它数据）。
/// </summary>
public static class StudioModelWriter
{
    /// <summary>只支持 IDST v10，与加载器一致。</summary>
    private const int SupportedVersion = 10;

    private const int FileLengthOffset = 72;

    private const int NumSequencesOffset = 164;
    private const int SequenceIndexOffset = 168;
    private const int SequenceSize = 176;
    private const int SequenceEventCountOffset = 48;
    private const int SequenceEventIndexOffset = 52;

    private const int HitboxCountOffset = 156;
    private const int HitboxIndexOffset = 160;
    private const int HitboxSize = 32;
    private const int HitboxGroupOffset = 4;

    private const int SequenceEventSize = 76;
    private const int EventOptionsOffset = 12;
    private const int EventOptionsBytes = 64;

    private const int TextureCountOffset = 180;
    private const int TextureTableOffset = 184;
    private const int TextureSize = 80;
    private const int TextureNameOffset = 0;
    private const int TextureNameBytes = 64;
    private const int TextureFlagsOffset = 64;

    /// <summary>
    /// 保存文档中可编辑的字段。返回实际写入的文件路径（主文件，或外部纹理文件）；
    /// 没有任何需要写入的内容时返回空列表。成功后清除文档的修改标记。
    /// </summary>
    public static IReadOnlyList<string> Save(StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        string mainPath = document.FilePath;
        byte[] mainBytes = File.ReadAllBytes(mainPath);
        TextureLayout layout = ReadLayout(mainBytes, mainPath);

        var written = new List<string>(2);
        bool mainDirty = false;

        // 先把所有补丁写在内存里（校验失败时一个文件都还没动），最后再落盘。
        string? externalPath = null;
        byte[]? externalBytes = null;

        if (document.Textures.Count > 0)
        {
            if (layout.Count > 0 && layout.Index == 0)
            {
                // 纹理表在主文件之外：改 <name>T.mdl，主文件不动。
                string fileName = ModelFiles.SidecarName(mainPath, "T");
                externalPath = ModelFiles.FindSibling(mainPath, fileName)
                    ?? throw new MdlSaveException(
                        $"Cannot save {Path.GetFileName(mainPath)}: external texture file {fileName} is missing.");

                externalBytes = File.ReadAllBytes(externalPath);
                PatchTextures(externalBytes, ReadLayout(externalBytes, externalPath), document, externalPath);
            }
            else
            {
                PatchTextures(mainBytes, layout, document, mainPath);
                mainDirty = true;
            }
        }

        if (PatchSequenceEvents(ref mainBytes, document, mainPath))
        {
            mainDirty = true;
        }

        if (PatchHitboxGroups(mainBytes, document, mainPath))
        {
            mainDirty = true;
        }

        if (externalPath is not null && externalBytes is not null)
        {
            WriteAtomic(externalPath, externalBytes);
            written.Add(externalPath);
        }

        if (mainDirty)
        {
            WriteAtomic(mainPath, mainBytes);
            written.Insert(0, mainPath);
        }

        document.MarkSaved();
        return written;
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

    /// <summary>
    /// 写回每条序列的事件表。数量与磁盘一致时原地改写（只在内容不同时动字节）；
    /// 数量不一致时把新表追加到文件末尾，再把序列头的事件偏移与数量指过去。
    /// 返回是否改动了文件；文件可能因此变长（<paramref name="bytes"/> 被替换）。
    /// </summary>
    private static bool PatchSequenceEvents(
        ref byte[] bytes,
        StudioModelDocument document,
        string path)
    {
        var buffer = new MdlBuffer(bytes, path);

        int numSequences = buffer.ReadInt32(NumSequencesOffset, "Sequence count");
        int sequenceIndex = buffer.ReadInt32(SequenceIndexOffset, "Sequence table offset");

        if (numSequences != document.Sequences.Count)
        {
            throw new MdlSaveException(
                $"Cannot save {Path.GetFileName(path)}: the file now contains {numSequences} sequences, "
                + $"but the loaded model has {document.Sequences.Count}. The file changed on disk; reopen it and edit again.");
        }

        buffer.EnsureArray(sequenceIndex, numSequences, SequenceSize, "Sequence table");

        // 第一遍只计算：把可编码的字节块准备好，才能保证失败时文件一个字节都没动。
        var inPlace = new List<(int Offset, byte[] Block)>();
        var appended = new List<(int SequenceOffset, int Count, byte[] Block)>();
        var cleared = new List<int>();

        for (int i = 0; i < numSequences; i++)
        {
            int offset = sequenceIndex + i * SequenceSize;
            int fileCount = buffer.ReadInt32(offset + SequenceEventCountOffset, "Sequence event count");
            int fileIndex = buffer.ReadInt32(offset + SequenceEventIndexOffset, "Sequence event offset");

            if (fileCount < 0 || fileIndex < 0)
            {
                throw new MdlSaveException(
                    $"{Path.GetFileName(path)} has an invalid event table for sequence {i}: "
                    + $"count {fileCount}, offset {fileIndex}.");
            }

            buffer.EnsureArray(fileIndex, fileCount, SequenceEventSize, $"Sequence {i} event table");

            StudioSequence sequence = document.Sequences[i];
            int count = sequence.Events.Count;

            if (count == 0)
            {
                // 事件全删掉了：只需要把数量改成 0，偏移留着无害。
                if (fileCount > 0)
                {
                    cleared.Add(offset);
                }

                continue;
            }

            byte[] block = EncodeEvents(sequence, i, path);

            if (fileCount == count)
            {
                inPlace.Add((fileIndex, block));
            }
            else
            {
                appended.Add((offset, count, block));
            }
        }

        // 两条序列共用同一张事件表时内容必须一致，否则改写其中一条会破坏另一条。
        foreach (IGrouping<int, (int Offset, byte[] Block)> group in inPlace.GroupBy(item => item.Offset))
        {
            byte[] first = group.First().Block;
            if (group.Any(item => !item.Block.SequenceEqual(first)))
            {
                throw new MdlSaveException(
                    $"{Path.GetFileName(path)} shares an event table between sequences and they no longer match; "
                    + "reopen the model and edit the events one sequence at a time.");
            }
        }

        bool changed = false;

        foreach ((int offset, byte[] block) in inPlace)
        {
            Span<byte> target = bytes.AsSpan(offset, block.Length);
            if (!target.SequenceEqual(block))
            {
                block.CopyTo(target);
                changed = true;
            }
        }

        foreach (int sequenceOffset in cleared)
        {
            BinaryPrimitives.WriteInt32LittleEndian(
                bytes.AsSpan(sequenceOffset + SequenceEventCountOffset, sizeof(int)), 0);
            changed = true;
        }

        if (appended.Count == 0)
        {
            return changed;
        }

        // 追加区从文件末尾对齐到 4 字节开始，不覆盖任何已有字节。
        int total = appended.Sum(item => item.Block.Length);
        long end = (long)Align4(bytes.Length) + total;

        if (end > int.MaxValue)
        {
            throw new MdlSaveException($"{Path.GetFileName(path)} would become too large to write.");
        }

        int appendOffset = Align4(bytes.Length);
        Array.Resize(ref bytes, (int)end);
        Array.Clear(bytes, appendOffset, (int)end - appendOffset);

        int cursor = appendOffset;
        foreach ((int sequenceOffset, int count, byte[] block) in appended)
        {
            block.CopyTo(bytes.AsSpan(cursor, block.Length));

            BinaryPrimitives.WriteInt32LittleEndian(
                bytes.AsSpan(sequenceOffset + SequenceEventCountOffset, sizeof(int)), count);
            BinaryPrimitives.WriteInt32LittleEndian(
                bytes.AsSpan(sequenceOffset + SequenceEventIndexOffset, sizeof(int)), cursor);

            cursor += block.Length;
        }

        // 文件头声明的长度要一起改，否则加载器会认为文件被截断。
        BinaryPrimitives.WriteInt32LittleEndian(
            bytes.AsSpan(FileLengthOffset, sizeof(int)), bytes.Length);
        document.Header.Length = bytes.Length;

        return true;
    }

    /// <summary>
    /// 把每个碰撞盒的 Hitgroup 就地写回碰撞盒表（表项 32 字节，Hitgroup 在 +4）。
    /// 只在值不同时改字节；数量与磁盘不一致说明文件被改过，拒绝保存。
    /// </summary>
    private static bool PatchHitboxGroups(byte[] bytes, StudioModelDocument document, string path)
    {
        var buffer = new MdlBuffer(bytes, path);

        int count = buffer.ReadInt32(HitboxCountOffset, "Hitbox count");
        int index = buffer.ReadInt32(HitboxIndexOffset, "Hitbox table offset");

        if (count != document.Hitboxes.Count)
        {
            throw new MdlSaveException(
                $"Cannot save {Path.GetFileName(path)}: the file now contains {count} hitboxes, "
                + $"but the loaded model has {document.Hitboxes.Count}. The file changed on disk; reopen it and edit again.");
        }

        buffer.EnsureArray(index, count, HitboxSize, "Hitbox table");

        bool changed = false;

        foreach (StudioHitbox hitbox in document.Hitboxes)
        {
            if ((uint)hitbox.Index >= (uint)count)
            {
                throw new MdlSaveException(
                    $"Hitbox index {hitbox.Index} is out of range 0–{count - 1} ({Path.GetFileName(path)}).");
            }

            int offset = index + hitbox.Index * HitboxSize + HitboxGroupOffset;
            if (buffer.ReadInt32(offset, "Hitbox group") != hitbox.Group)
            {
                BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset, sizeof(int)), hitbox.Group);
                changed = true;
            }
        }

        return changed;
    }

    /// <summary>把一条序列的事件列表编码成表：帧号、事件编号、类型、64 字节选项。</summary>
    private static byte[] EncodeEvents(StudioSequence sequence, int sequenceIndex, string path)
    {
        IReadOnlyList<StudioSequenceEvent> events = sequence.Events;
        if (events.Count == 0)
        {
            return Array.Empty<byte>();
        }

        var block = new byte[events.Count * SequenceEventSize];

        for (int i = 0; i < events.Count; i++)
        {
            StudioSequenceEvent item = events[i];
            int offset = i * SequenceEventSize;

            // 选项写不进去时整次保存都要失败，不能留下只改了一半的事件表。
            if (!NameCodec.TryEncode(item.Options, EventOptionsBytes - 1, out byte[] options))
            {
                throw new MdlSaveException(
                    $"Event {i} of sequence {sequenceIndex} has options \"{item.Options}\" that cannot be written "
                    + $"to a .mdl event field (Windows-1252 only, at most {EventOptionsBytes - 1} bytes) "
                    + $"({Path.GetFileName(path)}).");
            }

            BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(offset), item.Frame);
            BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(offset + 4), item.Event);
            BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(offset + 8), item.Type);

            // 整块是新数组，选项字段本身为零，因此天然以零结尾。
            options.CopyTo(block.AsSpan(offset + EventOptionsOffset));
        }

        return block;
    }

    private static int Align4(int value) => (value + 3) & ~3;

    /// <summary>读取文件结构并校验，确保补丁落在正确的地方。</summary>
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

        int length = buffer.ReadInt32(FileLengthOffset, "File length");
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

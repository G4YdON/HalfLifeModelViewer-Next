using System.Buffers.Binary;
using System.IO;
using System.Numerics;

namespace HalfLifeModelViewer.Core.Mdl;

/// <summary>
/// 把文档里可编辑的字段写回 <c>.mdl</c>。做法是「就地补丁」：按原文件布局把固定长度的
/// 字段覆盖掉，其余字节原样保留——不重新序列化整个文件，因此不会丢未知数据、不会打乱偏移，
/// 也不需要处理序列组等外部文件。
/// 目前可编辑字段是纹理名称、纹理标志、序列属性（名称、FPS、循环标志、Activity、ActivityWeight、
/// 线性移动、混合范围）、序列事件（帧号、事件编号、选项）、碰撞盒的 Hitgroup，
/// 骨骼控制器（Start/End/Rest/Index 以及与骨骼轴的连接），以及附件（名称、所挂骨骼、Origin）。
/// 纹理在外部 <c>&lt;name&gt;T.mdl</c> 里时改的是那个文件；事件总在主文件里。
/// 事件数量没变时原地改写那 76 字节的表项；增删事件会改变表的大小，此时把该序列的事件表
/// 追加到文件末尾并更新序列头里的偏移与数量（旧表作废，不影响其它数据）。
/// </summary>
public static class StudioModelWriter
{
    /// <summary>只支持 IDST v10，与加载器一致。</summary>
    private const int SupportedVersion = 10;

    private const int FileLengthOffset = 72;
    private const int EyePositionOffset = 76;
    private const int BoundingBoxMinOffset = 88;
    private const int BoundingBoxMaxOffset = 100;
    private const int ClippingBoxMinOffset = 112;
    private const int ClippingBoxMaxOffset = 124;
    private const int ModelFlagsOffset = 136;

    private const int NumSequencesOffset = 164;
    private const int SequenceIndexOffset = 168;
    private const int SequenceSize = 176;
    private const int SequenceLabelOffset = 0;
    private const int SequenceLabelBytes = 32;
    private const int SequenceFpsOffset = 32;
    private const int SequenceFlagsOffset = 36;
    private const int SequenceActivityOffset = 40;
    private const int SequenceActivityWeightOffset = 44;
    private const int SequenceEventCountOffset = 48;
    private const int SequenceEventIndexOffset = 52;
    private const int SequenceLinearMovementOffset = 76;
    private const int SequenceBoundsMinOffset = 96;
    private const int SequenceBoundsMaxOffset = 108;
    private const int SequenceBlendCountOffset = 120;
    private const int SequenceBlendTypeOffset = 128;
    private const int SequenceBlendStartOffset = 136;
    private const int SequenceBlendEndOffset = 144;

    private const int HitboxCountOffset = 156;
    private const int HitboxIndexOffset = 160;
    private const int HitboxSize = 32;
    private const int HitboxGroupOffset = 4;
    private const int HitboxMinOffset = 8;
    private const int HitboxMaxOffset = 20;

    private const int SequenceEventSize = 76;
    private const int EventOptionsOffset = 12;
    private const int EventOptionsBytes = 64;

    private const int BoneCountOffset = 140;
    private const int BoneTableOffset = 144;
    private const int BoneControllerCountOffset = 148;
    private const int BoneControllerTableOffset = 152;
    private const int BoneSize = 112;
    private const int BoneNameOffset = 0;
    private const int BoneNameBytes = 32;
    private const int BoneValueOffset = 64;
    private const int BoneScaleOffset = 88;
    private const int BoneControllerSize = 24;
    private const int BoneAxisControllerOffset = 40;

    private const int ControllerBoneOffset = 0;
    private const int ControllerTypeOffset = 4;
    private const int ControllerStartOffset = 8;
    private const int ControllerEndOffset = 12;
    private const int ControllerRestOffset = 16;
    private const int ControllerIndexOffset = 20;

    private const int TextureCountOffset = 180;
    private const int TextureTableOffset = 184;
    private const int TextureSize = 80;
    private const int TextureNameOffset = 0;
    private const int TextureNameBytes = 64;
    private const int TextureFlagsOffset = 64;
    private const int TextureWidthOffset = 68;
    private const int TextureHeightOffset = 72;
    private const int TextureDataOffset = 76;
    private const int TexturePaletteBytes = 768;

    private const int BodyPartCountOffset = 204;
    private const int BodyPartTableOffset = 208;
    private const int BodyPartSize = 76;
    // mstudiobodyparts_t：name[64]，nummodels 在 +64，base 在 +68，modelindex 在 +72。
    private const int BodyPartSubModelCountOffset = 64;
    private const int BodyPartSubModelIndexOffset = 72;
    private const int SubModelSize = 112;
    private const int SubModelVertexCountOffset = 80;
    private const int SubModelVertexOffset = 88;
    private const int MeshSize = 20;

    private const int AttachmentCountOffset = 212;
    private const int AttachmentTableOffset = 216;
    private const int AttachmentSize = 88;
    private const int AttachmentNameOffset = 0;
    private const int AttachmentNameBytes = 32;
    private const int AttachmentBoneOffset = 36;
    private const int AttachmentOriginOffset = 40;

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
            // 主文件没有纹理表（numtextures == 0，GoldSrc 的 <name>T.mdl 惯例）同样表示纹理在外部文件里。
            if (layout.Count == 0 || layout.Index == 0)
            {
                // 纹理表在主文件之外：改 <name>T.mdl，主文件不动。
                string fileName = ModelFiles.SidecarName(mainPath, "T");
                externalPath = ModelFiles.FindSibling(mainPath, fileName)
                    ?? throw new MdlSaveException(
                        $"Cannot save {Path.GetFileName(mainPath)}: external texture file {fileName} is missing.");

                externalBytes = File.ReadAllBytes(externalPath);
                PatchTextures(ref externalBytes, ReadLayout(externalBytes, externalPath), document, externalPath);
            }
            else
            {
                if (PatchTextures(ref mainBytes, layout, document, mainPath))
                {
                    mainDirty = true;
                }
            }
        }

        if (PatchModelHeader(mainBytes, document, mainPath))
        {
            mainDirty = true;
        }

        if (PatchMeshCommands(mainBytes, document, mainPath))
        {
            mainDirty = true;
        }

        if (PatchVertices(mainBytes, document, mainPath))
        {
            mainDirty = true;
        }

        if (PatchSequenceProperties(mainBytes, document, mainPath))
        {
            mainDirty = true;
        }

        if (PatchSequenceEvents(ref mainBytes, document, mainPath))
        {
            mainDirty = true;
        }

        if (PatchHitboxes(mainBytes, document, mainPath))
        {
            mainDirty = true;
        }

        if (PatchBones(mainBytes, document, mainPath))
        {
            mainDirty = true;
        }

        if (PatchBoneControllers(mainBytes, document, mainPath))
        {
            mainDirty = true;
        }

        if (PatchAttachments(mainBytes, document, mainPath))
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

    /// <summary>
    /// 把每张纹理写回：名称、标志、宽高、像素与调色板。尺寸不变的纹理原地覆盖数据；
    /// 尺寸变化的纹理把新像素与调色板追加到文件末尾，并更新表项里的宽高与数据偏移。
    /// 数量对不上说明磁盘上的文件已经被改过，拒绝保存。返回是否改动了文件。
    /// </summary>
    private static bool PatchTextures(
        ref byte[] bytes,
        TextureLayout layout,
        StudioModelDocument document,
        string path)
    {
        var buffer = new MdlBuffer(bytes, path);

        if (layout.Count != document.Textures.Count)
        {
            throw new MdlSaveException(
                $"Cannot save {Path.GetFileName(path)}: the file now contains {layout.Count} textures, "
                + $"but the loaded model has {document.Textures.Count}. The file changed on disk; reopen it and edit again.");
        }

        buffer.EnsureArray(layout.Index, layout.Count, TextureSize, "Texture table");

        // 先校验并编码全部纹理：失败时文件一个字节都还没动。
        var patches = new List<TexturePatch>(layout.Count);
        var appends = new List<(TexturePatch Patch, byte[] Block)>();
        long appendBytes = 0;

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

            if (texture.Width <= 0 || texture.Height <= 0)
            {
                throw new MdlSaveException(
                    $"Texture {texture.Index} has invalid size {texture.Width}×{texture.Height} ({Path.GetFileName(path)}).");
            }

            long pixelCount = (long)texture.Width * texture.Height;
            if (pixelCount > int.MaxValue)
            {
                throw new MdlSaveException(
                    $"Texture {texture.Index} is too large: {texture.Width}×{texture.Height} ({Path.GetFileName(path)}).");
            }

            if (texture.Pixels.Length < pixelCount)
            {
                throw new MdlSaveException(
                    $"Texture {texture.Index} has {texture.Pixels.Length} pixels, expected {pixelCount} ({Path.GetFileName(path)}).");
            }

            if (texture.Palette.Length < TexturePaletteBytes)
            {
                throw new MdlSaveException(
                    $"Texture {texture.Index} palette has {texture.Palette.Length} bytes, expected {TexturePaletteBytes} ({Path.GetFileName(path)}).");
            }

            int entryOffset = layout.Index + texture.Index * TextureSize;
            int fileWidth = buffer.ReadInt32(entryOffset + TextureWidthOffset, "Texture width");
            int fileHeight = buffer.ReadInt32(entryOffset + TextureHeightOffset, "Texture height");
            bool sizeChanged = fileWidth != texture.Width || fileHeight != texture.Height;

            var patch = new TexturePatch
            {
                Texture = texture,
                Name = name,
                EntryOffset = entryOffset,
                SizeChanged = sizeChanged,
                DataOffset = sizeChanged ? 0 : buffer.ReadInt32(entryOffset + TextureDataOffset, "Texture data offset"),
            };

            if (sizeChanged)
            {
                var block = new byte[pixelCount + TexturePaletteBytes];
                texture.Pixels.Span[..(int)pixelCount].CopyTo(block);
                texture.Palette.Span[..TexturePaletteBytes].CopyTo(block.AsSpan((int)pixelCount));
                appendBytes += block.Length;
                appends.Add((patch, block));
            }
            else
            {
                buffer.EnsureRange(patch.DataOffset, pixelCount + TexturePaletteBytes, $"Texture {texture.Index} data");
            }

            patches.Add(patch);
        }

        bool changed = false;

        foreach (TexturePatch patch in patches)
        {
            StudioTexture texture = patch.Texture;
            int offset = patch.EntryOffset;

            // 先清零再写：旧名字更长时不会留下尾巴。
            changed |= PatchName(buffer, bytes, offset + TextureNameOffset, TextureNameBytes, patch.Name, "Texture name");
            changed |= PatchInt32(
                buffer, bytes, offset + TextureFlagsOffset, (int)texture.Flags, "Texture flags");

            if (patch.SizeChanged)
            {
                continue;
            }

            string what = $"Texture {texture.Index}";
            int pixels = texture.Width * texture.Height;
            changed |= PatchBytes(
                buffer, bytes, patch.DataOffset, texture.Pixels.Span[..pixels], what + " pixels");
            changed |= PatchBytes(
                buffer, bytes, patch.DataOffset + pixels,
                texture.Palette.Span[..TexturePaletteBytes], what + " palette");
        }

        if (appends.Count == 0)
        {
            return changed;
        }

        long end = (((long)bytes.Length + 3) & ~3L) + appendBytes;
        if (end > int.MaxValue)
        {
            throw new MdlSaveException($"{Path.GetFileName(path)} would become too large to write.");
        }

        int appendOffset = Align4(bytes.Length);
        Array.Resize(ref bytes, (int)end);
        Array.Clear(bytes, appendOffset, (int)end - appendOffset);

        int cursor = appendOffset;
        foreach ((TexturePatch patch, byte[] block) in appends)
        {
            block.CopyTo(bytes.AsSpan(cursor, block.Length));

            int entryOffset = patch.EntryOffset;
            BinaryPrimitives.WriteInt32LittleEndian(
                bytes.AsSpan(entryOffset + TextureWidthOffset, sizeof(int)), patch.Texture.Width);
            BinaryPrimitives.WriteInt32LittleEndian(
                bytes.AsSpan(entryOffset + TextureHeightOffset, sizeof(int)), patch.Texture.Height);
            BinaryPrimitives.WriteInt32LittleEndian(
                bytes.AsSpan(entryOffset + TextureDataOffset, sizeof(int)), cursor);

            cursor += block.Length;
            changed = true;
        }

        // 文件头声明的长度要一起改，否则加载器会认为文件被截断。
        BinaryPrimitives.WriteInt32LittleEndian(
            bytes.AsSpan(FileLengthOffset, sizeof(int)), bytes.Length);

        if (string.Equals(path, document.FilePath, StringComparison.OrdinalIgnoreCase))
        {
            document.Header.Length = bytes.Length;
        }

        return true;
    }

    /// <summary>把视点、包围盒、裁剪盒与模型 flags 写回文件头；文件长度不变。</summary>
    private static bool PatchModelHeader(byte[] bytes, StudioModelDocument document, string path)
    {
        var buffer = new MdlBuffer(bytes, path);
        StudioHeader header = document.Header;

        bool changed = false;
        changed |= PatchVector(buffer, bytes, EyePositionOffset, header.EyePosition, "Eye position");
        changed |= PatchVector(buffer, bytes, BoundingBoxMinOffset, header.Min, "Bounding box min");
        changed |= PatchVector(buffer, bytes, BoundingBoxMaxOffset, header.Max, "Bounding box max");
        changed |= PatchVector(buffer, bytes, ClippingBoxMinOffset, header.ClipMin, "Clipping box min");
        changed |= PatchVector(buffer, bytes, ClippingBoxMaxOffset, header.ClipMax, "Clipping box max");
        changed |= PatchInt32(buffer, bytes, ModelFlagsOffset, (int)header.Flags, "Model flags");
        return changed;
    }

    private static bool PatchVector(MdlBuffer buffer, byte[] bytes, int offset, Vector3 value, string what)
    {
        bool changed = false;
        changed |= PatchSingle(buffer, bytes, offset, value.X, what);
        changed |= PatchSingle(buffer, bytes, offset + sizeof(float), value.Y, what);
        changed |= PatchSingle(buffer, bytes, offset + (2 * sizeof(float)), value.Z, what);
        return changed;
    }

    /// <summary>只在内容不同时覆盖一段字节，返回是否改动。</summary>
    private static bool PatchBytes(
        MdlBuffer buffer,
        byte[] bytes,
        int offset,
        ReadOnlySpan<byte> data,
        string what)
    {
        buffer.EnsureRange(offset, data.Length, what);

        if (bytes.AsSpan(offset, data.Length).SequenceEqual(data))
        {
            return false;
        }

        data.CopyTo(bytes.AsSpan(offset, data.Length));
        return true;
    }

    private sealed class TexturePatch
    {
        public required StudioTexture Texture { get; init; }

        public required byte[] Name { get; init; }

        public int EntryOffset { get; init; }

        public bool SizeChanged { get; init; }

        public int DataOffset { get; init; }
    }

    /// <summary>
    /// 把每个网格的三角形命令流写回。导入不同尺寸的纹理会按比例修改命令里的 S/T，
    /// 命令数量不变，因此逐个 short 原地覆盖即可；先校验磁盘上的流结构一致，避免写到错误位置。
    /// </summary>
    private static bool PatchMeshCommands(byte[] bytes, StudioModelDocument document, string path)
    {
        var buffer = new MdlBuffer(bytes, path);

        int partCount = buffer.ReadInt32(BodyPartCountOffset, "Body part count");
        int partTable = buffer.ReadInt32(BodyPartTableOffset, "Body part table offset");

        if (partCount != document.BodyParts.Count)
        {
            throw new MdlSaveException(
                $"Cannot save {Path.GetFileName(path)}: the file now contains {partCount} body parts, "
                + $"but the loaded model has {document.BodyParts.Count}. The file changed on disk; reopen it and edit again.");
        }

        buffer.EnsureArray(partTable, partCount, BodyPartSize, "Body part table");

        // 第一遍只校验：确认磁盘上的命令流与内存里的长度一致，失败时文件一个字节都没动。
        var targets = new List<(int Offset, StudioMesh Mesh)>();

        for (int part = 0; part < partCount; part++)
        {
            StudioBodyPart bodyPart = document.BodyParts[part];
            int partOffset = partTable + (part * BodyPartSize);
            int modelCount = buffer.ReadInt32(partOffset + BodyPartSubModelCountOffset, "Submodel count");
            int modelTable = buffer.ReadInt32(partOffset + BodyPartSubModelIndexOffset, "Submodel table offset");

            if (modelCount != bodyPart.SubModels.Count)
            {
                throw new MdlSaveException(
                    $"Cannot save {Path.GetFileName(path)}: body part {part} now contains {modelCount} submodels, "
                    + $"but the loaded model has {bodyPart.SubModels.Count}. The file changed on disk; reopen it and edit again.");
            }

            buffer.EnsureArray(modelTable, modelCount, SubModelSize, $"Body part {part} submodels");

            for (int model = 0; model < modelCount; model++)
            {
                StudioSubModel subModel = bodyPart.SubModels[model];
                int modelOffset = modelTable + (model * SubModelSize);
                int meshCount = buffer.ReadInt32(modelOffset + 72, "Mesh count");
                int meshTable = buffer.ReadInt32(modelOffset + 76, "Mesh table offset");

                if (meshCount != subModel.Meshes.Count)
                {
                    throw new MdlSaveException(
                        $"Cannot save {Path.GetFileName(path)}: submodel {subModel.Index} now contains {meshCount} meshes, "
                        + $"but the loaded model has {subModel.Meshes.Count}. The file changed on disk; reopen it and edit again.");
                }

                buffer.EnsureArray(meshTable, meshCount, MeshSize, $"Submodel {subModel.Index} meshes");

                for (int mesh = 0; mesh < meshCount; mesh++)
                {
                    StudioMesh value = subModel.Meshes[mesh];
                    int commandOffset = buffer.ReadInt32(meshTable + (mesh * MeshSize) + 4, "Triangle command offset");
                    string what = $"Submodel {subModel.Index} mesh {mesh} triangle commands";
                    int fileShorts = MeasureCommandStream(buffer, commandOffset, what);

                    if (fileShorts != value.TriangleCommands.Length)
                    {
                        throw new MdlSaveException(
                            $"Cannot save {Path.GetFileName(path)}: {what} has {fileShorts} values on disk, "
                            + $"but the loaded model has {value.TriangleCommands.Length}. The file changed on disk; reopen it and edit again.");
                    }

                    targets.Add((commandOffset, value));
                }
            }
        }

        bool changed = false;

        foreach ((int offset, StudioMesh mesh) in targets)
        {
            ReadOnlySpan<short> commands = mesh.TriangleCommands.Span;
            bool differs = false;

            for (int i = 0; i < commands.Length; i++)
            {
                if (buffer.ReadInt16(offset + (i * sizeof(short)), "Triangle command") != commands[i])
                {
                    differs = true;
                    break;
                }
            }

            if (!differs)
            {
                continue;
            }

            for (int i = 0; i < commands.Length; i++)
            {
                BinaryPrimitives.WriteInt16LittleEndian(
                    bytes.AsSpan(offset + (i * sizeof(short)), sizeof(short)), commands[i]);
            }

            changed = true;
        }

        return changed;
    }

    /// <summary>沿命令流统计 short 数量并校验结构；用于确认磁盘上的流与内存一致。</summary>
    private static int MeasureCommandStream(MdlBuffer buffer, int offset, string what)
    {
        int cursor = offset;
        int count = 0;

        while (true)
        {
            short command = buffer.ReadInt16(cursor, what);
            cursor += sizeof(short);
            count++;

            if (command == 0)
            {
                return count;
            }

            int corners = Math.Abs((int)command);
            if (corners < 3)
            {
                throw new MdlSaveException($"{what} has an invalid triangle count {command}.");
            }

            long block = (long)corners * 4 * sizeof(short);
            buffer.EnsureRange(cursor, block, what);
            cursor += (int)block;
            count += corners * 4;
        }
    }

    /// <summary>
    /// 把每条序列的属性就地写回序列表：名称、FPS、标志、Activity、ActivityWeight、线性移动与
    /// 两条混合轴（类型/起点/终点）。表项 176 字节，字段偏移与加载器一致；只改值不同的字节，
    /// 文件长度不变。混合轴按文件里的 <c>numblends</c> 决定写几条，不碰未使用的槽位。
    /// </summary>
    private static bool PatchSequenceProperties(byte[] bytes, StudioModelDocument document, string path)
    {
        var buffer = new MdlBuffer(bytes, path);

        int count = buffer.ReadInt32(NumSequencesOffset, "Sequence count");
        int table = buffer.ReadInt32(SequenceIndexOffset, "Sequence table offset");

        if (count != document.Sequences.Count)
        {
            throw new MdlSaveException(
                $"Cannot save {Path.GetFileName(path)}: the file now contains {count} sequences, "
                + $"but the loaded model has {document.Sequences.Count}. The file changed on disk; reopen it and edit again.");
        }

        buffer.EnsureArray(table, count, SequenceSize, "Sequence table");

        // 先把所有名称编码好：编码失败时文件一个字节都还没动。
        var names = new byte[count][];
        for (int i = 0; i < count; i++)
        {
            StudioSequence sequence = document.Sequences[i];

            if (!NameCodec.TryEncode(sequence.Name ?? string.Empty, SequenceLabelBytes - 1, out names[i]))
            {
                throw new MdlSaveException(
                    $"Sequence {i} name \"{sequence.Name}\" cannot be written to a .mdl name field "
                    + $"(Windows-1252 only, at most {SequenceLabelBytes - 1} bytes) ({Path.GetFileName(path)}).");
            }

            if (!float.IsFinite(sequence.Fps))
            {
                throw new MdlSaveException($"Sequence {i} has a non-finite frame rate ({Path.GetFileName(path)}).");
            }

            if (!IsFinite(sequence.LinearMovement)
                || !IsFinite(sequence.BoundsMin)
                || !IsFinite(sequence.BoundsMax))
            {
                throw new MdlSaveException($"Sequence {i} has non-finite movement or bounds ({Path.GetFileName(path)}).");
            }
        }

        bool changed = false;

        for (int i = 0; i < count; i++)
        {
            StudioSequence sequence = document.Sequences[i];
            int offset = table + i * SequenceSize;

            changed |= PatchName(
                buffer, bytes, offset + SequenceLabelOffset, SequenceLabelBytes, names[i], "Sequence name");
            changed |= PatchSingle(buffer, bytes, offset + SequenceFpsOffset, sequence.Fps, "Sequence FPS");
            changed |= PatchInt32(buffer, bytes, offset + SequenceFlagsOffset, (int)sequence.Flags, "Sequence flags");
            changed |= PatchInt32(buffer, bytes, offset + SequenceActivityOffset, sequence.Activity, "Sequence activity");
            changed |= PatchInt32(
                buffer, bytes, offset + SequenceActivityWeightOffset, sequence.ActivityWeight, "Sequence activity weight");
            changed |= PatchSingle(
                buffer, bytes, offset + SequenceLinearMovementOffset, sequence.LinearMovement.X, "Sequence linear movement");
            changed |= PatchSingle(
                buffer, bytes, offset + SequenceLinearMovementOffset + 4, sequence.LinearMovement.Y, "Sequence linear movement");
            changed |= PatchSingle(
                buffer, bytes, offset + SequenceLinearMovementOffset + 8, sequence.LinearMovement.Z, "Sequence linear movement");
            changed |= PatchVector(
                buffer, bytes, offset + SequenceBoundsMinOffset, sequence.BoundsMin, "Sequence bounding box min");
            changed |= PatchVector(
                buffer, bytes, offset + SequenceBoundsMaxOffset, sequence.BoundsMax, "Sequence bounding box max");

            int blendCount = Math.Clamp(buffer.ReadInt32(offset + SequenceBlendCountOffset, "Blend count"), 0, 2);
            for (int blend = 0; blend < blendCount; blend++)
            {
                StudioSequenceBlend value = sequence.Blends.ElementAtOrDefault(blend);

                if (!IsFinite(value.Start) || !IsFinite(value.End))
                {
                    throw new MdlSaveException(
                        $"Sequence {i} blend {blend} has a non-finite range ({Path.GetFileName(path)}).");
                }

                changed |= PatchInt32(
                    buffer, bytes, offset + SequenceBlendTypeOffset + blend * sizeof(int), value.Type, "Blend axis type");
                changed |= PatchSingle(
                    buffer, bytes, offset + SequenceBlendStartOffset + blend * sizeof(float), value.Start, "Blend start");
                changed |= PatchSingle(
                    buffer, bytes, offset + SequenceBlendEndOffset + blend * sizeof(float), value.End, "Blend end");
            }
        }

        return changed;
    }

    /// <summary>
    /// 把每条序列的事件表写回。数量与磁盘一致时原地改写（只在内容不同时动字节）；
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
    /// 把每个碰撞盒的 Hitgroup 与最小/最大就地写回碰撞盒表（表项 32 字节，Hitgroup 在 +4，
    /// Min 在 +8，Max 在 +20）。只在值不同时改字节；数量与磁盘不一致说明文件被改过，拒绝保存。
    /// </summary>
    private static bool PatchHitboxes(byte[] bytes, StudioModelDocument document, string path)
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

            int offset = index + hitbox.Index * HitboxSize;
            changed |= PatchInt32(
                buffer, bytes, offset + HitboxGroupOffset, hitbox.Group, "Hitbox group");
            changed |= PatchVector(
                buffer, bytes, offset + HitboxMinOffset, hitbox.Min, "Hitbox min");
            changed |= PatchVector(
                buffer, bytes, offset + HitboxMaxOffset, hitbox.Max, "Hitbox max");
        }

        return changed;
    }

    /// <summary>
    /// 把每个子模型的顶点坐标就地写回顶点表。整体缩放会直接修改这些坐标；法线方向在均匀缩放下
    /// 不变，因此不参与写入。数量与磁盘不一致说明文件被改过，拒绝保存。
    /// </summary>
    private static bool PatchVertices(byte[] bytes, StudioModelDocument document, string path)
    {
        var buffer = new MdlBuffer(bytes, path);

        int partCount = buffer.ReadInt32(BodyPartCountOffset, "Body part count");
        int partTable = buffer.ReadInt32(BodyPartTableOffset, "Body part table offset");

        if (partCount != document.BodyParts.Count)
        {
            throw new MdlSaveException(
                $"Cannot save {Path.GetFileName(path)}: the file now contains {partCount} body parts, "
                + $"but the loaded model has {document.BodyParts.Count}. The file changed on disk; reopen it and edit again.");
        }

        buffer.EnsureArray(partTable, partCount, BodyPartSize, "Body part table");

        bool changed = false;

        for (int part = 0; part < partCount; part++)
        {
            StudioBodyPart bodyPart = document.BodyParts[part];
            int partOffset = partTable + (part * BodyPartSize);
            int modelCount = buffer.ReadInt32(partOffset + BodyPartSubModelCountOffset, "Submodel count");
            int modelTable = buffer.ReadInt32(partOffset + BodyPartSubModelIndexOffset, "Submodel table offset");

            if (modelCount != bodyPart.SubModels.Count)
            {
                throw new MdlSaveException(
                    $"Cannot save {Path.GetFileName(path)}: body part {part} now contains {modelCount} submodels, "
                    + $"but the loaded model has {bodyPart.SubModels.Count}. The file changed on disk; reopen it and edit again.");
            }

            buffer.EnsureArray(modelTable, modelCount, SubModelSize, $"Body part {part} submodels");

            for (int model = 0; model < modelCount; model++)
            {
                StudioSubModel subModel = bodyPart.SubModels[model];
                int modelOffset = modelTable + (model * SubModelSize);
                int fileCount = buffer.ReadInt32(modelOffset + SubModelVertexCountOffset, "Vertex count");
                int vertexTable = buffer.ReadInt32(modelOffset + SubModelVertexOffset, "Vertex table offset");

                if (fileCount != subModel.Vertices.Count)
                {
                    throw new MdlSaveException(
                        $"Cannot save {Path.GetFileName(path)}: submodel {subModel.Index} now contains {fileCount} vertices, "
                        + $"but the loaded model has {subModel.Vertices.Count}. The file changed on disk; reopen it and edit again.");
                }

                if (fileCount == 0)
                {
                    continue;
                }

                buffer.EnsureRange(vertexTable, (long)fileCount * 12, "Vertex table");

                for (int vertex = 0; vertex < fileCount; vertex++)
                {
                    changed |= PatchVector(
                        buffer,
                        bytes,
                        vertexTable + (vertex * 12),
                        subModel.Vertices[vertex].Position,
                        "Vertex position");
                }
            }
        }

        return changed;
    }

    /// <summary>
    /// 把每根骨骼的名称、6 个静止值与 6 个缩放就地写回骨骼表（表项 112 字节）。
    /// 名称整段清零再写，避免旧名残留；只改内容不同的字节，文件长度不变。
    /// </summary>
    private static bool PatchBones(byte[] bytes, StudioModelDocument document, string path)
    {
        var buffer = new MdlBuffer(bytes, path);

        int count = buffer.ReadInt32(BoneCountOffset, "Bone count");
        int table = buffer.ReadInt32(BoneTableOffset, "Bone table offset");

        if (count != document.Bones.Count)
        {
            throw new MdlSaveException(
                $"Cannot save {Path.GetFileName(path)}: the file now contains {count} bones, "
                + $"but the loaded model has {document.Bones.Count}. The file changed on disk; reopen it and edit again.");
        }

        buffer.EnsureArray(table, count, BoneSize, "Bone table");

        // 先编码全部名称并校验数值：失败时文件一个字节都还没动。
        var names = new byte[count][];
        for (int i = 0; i < count; i++)
        {
            StudioBone bone = document.Bones[i];

            if (!NameCodec.TryEncode(bone.Name ?? string.Empty, BoneNameBytes - 1, out names[i]))
            {
                throw new MdlSaveException(
                    $"Bone {i} name \"{bone.Name}\" cannot be written to a .mdl name field "
                    + $"(Windows-1252 only, at most {BoneNameBytes - 1} bytes) ({Path.GetFileName(path)}).");
            }

            for (int axis = 0; axis < StudioBone.AxisCount; axis++)
            {
                if (!float.IsFinite(bone.Values[axis]) || !float.IsFinite(bone.Scales[axis]))
                {
                    throw new MdlSaveException(
                        $"Bone {i} axis {axis} has a non-finite value or scale ({Path.GetFileName(path)}).");
                }
            }
        }

        bool changed = false;

        for (int i = 0; i < count; i++)
        {
            StudioBone bone = document.Bones[i];
            int offset = table + (i * BoneSize);

            changed |= PatchName(
                buffer, bytes, offset + BoneNameOffset, BoneNameBytes, names[i], "Bone name");

            for (int axis = 0; axis < StudioBone.AxisCount; axis++)
            {
                changed |= PatchSingle(
                    buffer, bytes, offset + BoneValueOffset + (axis * sizeof(float)),
                    bone.Values[axis], "Bone value");
                changed |= PatchSingle(
                    buffer, bytes, offset + BoneScaleOffset + (axis * sizeof(float)),
                    bone.Scales[axis], "Bone scale");
            }
        }

        return changed;
    }

    /// <summary>
    /// 把骨骼控制器表（BoneIndex/Type/Start/End/Rest/Index）与每根骨骼 6 条轴上的控制器引用
    /// 就地写回。两处必须一起改：游戏与查看器都按骨骼轴引用决定控制器驱动哪根骨骼，
    /// 控制器表里的 BoneIndex/Type 则是同一条连接关系的另一份记录。
    /// </summary>
    private static bool PatchBoneControllers(byte[] bytes, StudioModelDocument document, string path)
    {
        var buffer = new MdlBuffer(bytes, path);

        int boneCount = buffer.ReadInt32(BoneCountOffset, "Bone count");
        int boneTable = buffer.ReadInt32(BoneTableOffset, "Bone table offset");
        int controllerCount = buffer.ReadInt32(BoneControllerCountOffset, "Bone controller count");
        int controllerTable = buffer.ReadInt32(BoneControllerTableOffset, "Bone controller table offset");

        if (boneCount != document.Bones.Count)
        {
            throw new MdlSaveException(
                $"Cannot save {Path.GetFileName(path)}: the file now contains {boneCount} bones, "
                + $"but the loaded model has {document.Bones.Count}. The file changed on disk; reopen it and edit again.");
        }

        if (controllerCount != document.BoneControllers.Count)
        {
            throw new MdlSaveException(
                $"Cannot save {Path.GetFileName(path)}: the file now contains {controllerCount} bone controllers, "
                + $"but the loaded model has {document.BoneControllers.Count}. The file changed on disk; reopen it and edit again.");
        }

        buffer.EnsureArray(boneTable, boneCount, BoneSize, "Bone table");
        buffer.EnsureArray(controllerTable, controllerCount, BoneControllerSize, "Bone controller table");

        var controllerIndices = new Dictionary<StudioBoneController, int>(controllerCount);
        for (int i = 0; i < document.BoneControllers.Count; i++)
        {
            controllerIndices[document.BoneControllers[i]] = i;
        }

        bool changed = false;

        for (int i = 0; i < controllerCount; i++)
        {
            StudioBoneController controller = document.BoneControllers[i];

            if (controller.BoneIndex < -1 || controller.BoneIndex >= boneCount)
            {
                throw new MdlSaveException(
                    $"Bone controller {i} references bone {controller.BoneIndex}, "
                    + $"but the model has {boneCount} bones ({Path.GetFileName(path)}).");
            }

            int offset = controllerTable + i * BoneControllerSize;
            changed |= PatchInt32(buffer, bytes, offset + ControllerBoneOffset, controller.BoneIndex, "Controller bone");
            changed |= PatchInt32(buffer, bytes, offset + ControllerTypeOffset, controller.Type, "Controller type");
            changed |= PatchSingle(buffer, bytes, offset + ControllerStartOffset, controller.Start, "Controller start");
            changed |= PatchSingle(buffer, bytes, offset + ControllerEndOffset, controller.End, "Controller end");
            changed |= PatchInt32(buffer, bytes, offset + ControllerRestOffset, controller.Rest, "Controller rest");
            changed |= PatchInt32(buffer, bytes, offset + ControllerIndexOffset, controller.UserIndex, "Controller index");
        }

        for (int bone = 0; bone < boneCount; bone++)
        {
            int boneOffset = boneTable + bone * BoneSize;

            for (int axis = 0; axis < StudioBone.AxisCount; axis++)
            {
                StudioBoneController? controller = document.Bones[bone].Controllers[axis];

                int value = -1;
                if (controller is not null && !controllerIndices.TryGetValue(controller, out value))
                {
                    value = -1;
                    throw new MdlSaveException(
                        $"Bone {bone} axis {axis} references a bone controller that is not in the controller table "
                        + $"({Path.GetFileName(path)}).");
                }

                changed |= PatchInt32(
                    buffer,
                    bytes,
                    boneOffset + BoneAxisControllerOffset + axis * sizeof(int),
                    value,
                    "Bone axis controller");
            }
        }

        return changed;
    }

    /// <summary>
    /// 把每个 Attachment 的名称、所挂骨骼与 Origin 写回附件表。Type 与三个 Vectors 由其它工具产生，
    /// 这里不参与编辑，原样保留。
    /// </summary>
    private static bool PatchAttachments(byte[] bytes, StudioModelDocument document, string path)
    {
        var buffer = new MdlBuffer(bytes, path);

        int count = buffer.ReadInt32(AttachmentCountOffset, "Attachment count");
        int table = buffer.ReadInt32(AttachmentTableOffset, "Attachment table offset");

        if (count != document.Attachments.Count)
        {
            throw new MdlSaveException(
                $"Cannot save {Path.GetFileName(path)}: the file now contains {count} attachments, "
                + $"but the loaded model has {document.Attachments.Count}. The file changed on disk; reopen it and edit again.");
        }

        buffer.EnsureArray(table, count, AttachmentSize, "Attachment table");

        bool changed = false;

        for (int i = 0; i < count; i++)
        {
            StudioAttachment attachment = document.Attachments[i];

            if (attachment.BoneIndex < 0 || attachment.BoneIndex >= document.Bones.Count)
            {
                throw new MdlSaveException(
                    $"Attachment {i} references bone {attachment.BoneIndex}, "
                    + $"but the model has {document.Bones.Count} bones ({Path.GetFileName(path)}).");
            }

            if (!NameCodec.TryEncode(attachment.Name ?? string.Empty, AttachmentNameBytes - 1, out byte[] name))
            {
                throw new MdlSaveException(
                    $"Attachment {i} name \"{attachment.Name}\" cannot be written to a .mdl name field "
                    + $"(Windows-1252 only, at most {AttachmentNameBytes - 1} bytes).");
            }

            int offset = table + i * AttachmentSize;

            changed |= PatchName(buffer, bytes, offset + AttachmentNameOffset, AttachmentNameBytes, name, "Attachment name");
            changed |= PatchInt32(buffer, bytes, offset + AttachmentBoneOffset, attachment.BoneIndex, "Attachment bone");
            changed |= PatchSingle(buffer, bytes, offset + AttachmentOriginOffset, attachment.Origin.X, "Attachment origin");
            changed |= PatchSingle(buffer, bytes, offset + AttachmentOriginOffset + 4, attachment.Origin.Y, "Attachment origin");
            changed |= PatchSingle(buffer, bytes, offset + AttachmentOriginOffset + 8, attachment.Origin.Z, "Attachment origin");
        }

        return changed;
    }

    /// <summary>按整段字节比较名称字段；内容不同时整段覆盖，旧名字更长也不会留下尾巴。</summary>
    private static bool PatchName(
        MdlBuffer buffer,
        byte[] bytes,
        int offset,
        int maxBytes,
        byte[] name,
        string what)
    {
        buffer.EnsureRange(offset, maxBytes, what);

        var wanted = new byte[maxBytes];
        name.CopyTo(wanted);

        if (bytes.AsSpan(offset, maxBytes).SequenceEqual(wanted))
        {
            return false;
        }

        wanted.CopyTo(bytes.AsSpan(offset, maxBytes));
        return true;
    }

    /// <summary>只在字节内容不同时写入 int，返回是否改动。</summary>
    private static bool PatchInt32(MdlBuffer buffer, byte[] bytes, int offset, int value, string what)
    {
        if (buffer.ReadInt32(offset, what) == value)
        {
            return false;
        }

        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset, sizeof(int)), value);
        return true;
    }

    /// <summary>按位比较 float，避免 NaN 或 +0/-0 造成无意义的改写。</summary>
    private static bool PatchSingle(MdlBuffer buffer, byte[] bytes, int offset, float value, string what)
    {
        int current = buffer.ReadInt32(offset, what);
        int wanted = BitConverter.SingleToInt32Bits(value);

        if (current == wanted)
        {
            return false;
        }

        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset, sizeof(int)), wanted);
        return true;
    }

    private static bool IsFinite(float value) => float.IsFinite(value);

    private static bool IsFinite(Vector3 value)
        => IsFinite(value.X) && IsFinite(value.Y) && IsFinite(value.Z);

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

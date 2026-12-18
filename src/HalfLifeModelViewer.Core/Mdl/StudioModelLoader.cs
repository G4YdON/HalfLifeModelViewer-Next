using System.Globalization;

namespace HalfLifeModelViewer.Core.Mdl;

/// <summary>读取 GoldSrc StudioModel（IDST v10）主文件及其同目录外部资源。</summary>
public static class StudioModelLoader
{
    public const int ExpectedVersion = 10;

    private const int HeaderSize = 244;
    private const int BoneSize = 112;
    private const int BoneControllerSize = 24;
    private const int HitboxSize = 32;
    private const int SequenceGroupSize = 104;
    private const int SequenceSize = 176;
    private const int SequenceEventSize = 76;
    private const int SequencePivotSize = 20;
    private const int AttachmentSize = 88;
    private const int BodyPartSize = 76;
    // mstudiobodyparts_t：name[64]，随后依次是 nummodels、base、modelindex。
    private const int BodyPartSubModelCountOffset = 64;
    private const int BodyPartBaseOffset = 68;
    private const int BodyPartSubModelIndexOffset = 72;
    private const int SubModelSize = 112;
    private const int MeshSize = 20;
    private const int TextureSize = 80;
    private const int PaletteSize = 768;
    private const int SequenceGroupHeaderSize = 76;
    private const int BoneAxisCount = 6;
    private const int TriangleVertexShorts = 4;

    private const int BoneNameBytes = 32;
    private const int ModelNameBytes = 64;
    private const int TextureNameBytes = 64;
    private const int SequenceLabelBytes = 32;
    private const int EventOptionsBytes = 64;
    private const int AttachmentNameBytes = 32;

    public static LoadResult Load(string path)
        => Load(path, allowSequenceGroupRedirect: true);

    private static LoadResult Load(string path, bool allowSequenceGroupRedirect)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("Model path is empty.", nameof(path));
        }

        string fullPath = Path.GetFullPath(path);
        byte[] mainBytes = File.ReadAllBytes(fullPath);

        // 序列组文件（barney01.mdl 等 IDSQ 文件）只保存动画表，不能单独渲染。
        // 直接打开时转到同目录的主模型，而不是把它当损坏的模型报错。
        if (allowSequenceGroupRedirect
            && mainBytes.Length >= 4
            && NameCodec.Decode(mainBytes.AsSpan(0, 4)) == "IDSQ")
        {
            string? mainPath = ModelFiles.FindSequenceGroupMain(fullPath);
            if (mainPath is not null)
            {
                return Load(mainPath, allowSequenceGroupRedirect: false);
            }
        }

        var mainBuffer = new MdlBuffer(mainBytes, fullPath);

        var diagnostics = new List<LoadDiagnostic>();
        StudioHeader header = ReadHeader(mainBuffer, requireName: true);

        if (header.Length < mainBytes.Length)
        {
            diagnostics.Add(new LoadDiagnostic(
                DiagnosticSeverity.Info,
                $"File is {mainBytes.Length - header.Length} bytes longer than declared in header, trailing data ignored.",
                fullPath));
        }

        IReadOnlyList<StudioBoneController> boneControllers = ReadBoneControllers(mainBuffer, header);
        IReadOnlyList<StudioBone> bones = ReadBones(mainBuffer, header, boneControllers);
        IReadOnlyList<StudioHitbox> hitboxes = ReadHitboxes(mainBuffer, header, bones);
        List<StudioSequenceGroup> sequenceGroups = ReadSequenceGroups(fullPath, mainBuffer, header, diagnostics);
        IReadOnlyList<StudioSequence> sequences = ReadSequences(
            mainBuffer, header, bones, sequenceGroups, diagnostics);
        (IReadOnlyList<StudioTexture> textures, IReadOnlyList<StudioSkinFamily> skinFamilies) =
            ReadTextures(fullPath, mainBuffer, header, diagnostics);
        IReadOnlyList<StudioBodyPart> bodyParts = ReadBodyParts(mainBuffer, header, bones);
        IReadOnlyList<StudioAttachment> attachments = ReadAttachments(mainBuffer, header, bones);
        IReadOnlyList<StudioTransition> transitions = ReadTransitions(mainBuffer, header);

        var document = new StudioModelDocument(
            header,
            bones,
            boneControllers,
            hitboxes,
            sequences,
            sequenceGroups,
            bodyParts,
            textures,
            skinFamilies,
            attachments,
            transitions,
            mainBytes,
            fullPath);

        return new LoadResult(document, diagnostics);
    }

    private static StudioHeader ReadHeader(MdlBuffer buffer, bool requireName)
    {
        if (buffer.Length < HeaderSize)
        {
            throw new MdlFormatException(
                $"File length {buffer.Length} is less than header length {HeaderSize} ({buffer.SourcePath}).");
        }

        string id = NameCodec.Decode(buffer.Slice(0, 4, "File ID"));
        if (!string.Equals(id, "IDST", StringComparison.Ordinal))
        {
            string hint = string.Equals(id, "IDSQ", StringComparison.Ordinal)
                ? "This is a sequence group file, please open the main file."
                : string.Empty;
            throw new MdlFormatException($"File ID is \"{id}\", not an IDST model file. {hint}");
        }

        int version = buffer.ReadInt32(4, "Version");
        if (version != ExpectedVersion)
        {
            throw new MdlFormatException($"Unsupported model version {version}, only {ExpectedVersion} is supported.");
        }

        var header = new StudioHeader
        {
            Id = buffer.ReadInt32(0, "File ID"),
            Version = version,
            Name = buffer.ReadName(8, ModelNameBytes, "Model name"),
            Length = buffer.ReadInt32(72, "File length"),
            EyePosition = buffer.ReadVector3(76, "Eye position"),
            Min = buffer.ReadVector3(88, "Motion bounding box min"),
            Max = buffer.ReadVector3(100, "Motion bounding box max"),
            ClipMin = buffer.ReadVector3(112, "Clipping box min"),
            ClipMax = buffer.ReadVector3(124, "Clipping box max"),
            Flags = (StudioModelFlags)buffer.ReadInt32(136, "Model flags"),
            NumBones = buffer.ReadInt32(140, "Bone count"),
            BoneIndex = buffer.ReadInt32(144, "Bone offset"),
            NumBoneControllers = buffer.ReadInt32(148, "Bone controller count"),
            BoneControllerIndex = buffer.ReadInt32(152, "Bone controller offset"),
            NumHitboxes = buffer.ReadInt32(156, "Hitbox count"),
            HitboxIndex = buffer.ReadInt32(160, "Hitbox offset"),
            NumSequences = buffer.ReadInt32(164, "Sequence count"),
            SequenceIndex = buffer.ReadInt32(168, "Sequence offset"),
            NumSequenceGroups = buffer.ReadInt32(172, "Sequence group count"),
            SequenceGroupIndex = buffer.ReadInt32(176, "Sequence group offset"),
            NumTextures = buffer.ReadInt32(180, "Texture count"),
            TextureIndex = buffer.ReadInt32(184, "Texture table offset"),
            TextureDataIndex = buffer.ReadInt32(188, "Texture data offset"),
            NumSkinRefs = buffer.ReadInt32(192, "Skin reference count"),
            NumSkinFamilies = buffer.ReadInt32(196, "Skin family count"),
            SkinIndex = buffer.ReadInt32(200, "Skin table offset"),
            NumBodyParts = buffer.ReadInt32(204, "Body part count"),
            BodyPartIndex = buffer.ReadInt32(208, "Body part offset"),
            NumAttachments = buffer.ReadInt32(212, "Attachment count"),
            AttachmentIndex = buffer.ReadInt32(216, "Attachment offset"),
            SoundTable = buffer.ReadInt32(220, "Sound table"),
            SoundIndex = buffer.ReadInt32(224, "Sound data offset"),
            SoundGroups = buffer.ReadInt32(228, "Sound group count"),
            SoundGroupIndex = buffer.ReadInt32(232, "Sound group offset"),
            NumTransitions = buffer.ReadInt32(236, "Transition count"),
            TransitionIndex = buffer.ReadInt32(240, "Transition offset"),
        };

        if (header.Length < HeaderSize)
        {
            throw new MdlFormatException($"Declared file length in header is {header.Length}, less than header size {HeaderSize}.");
        }

        if (header.Length > buffer.Length)
        {
            throw new MdlFormatException(
                $"File truncated: header declares {header.Length} bytes, actual {buffer.Length} bytes ({buffer.SourcePath}).");
        }

        if (requireName && header.Name.Length == 0)
        {
            throw new MdlFormatException("File lacks main model name, may be an external texture file.");
        }

        return header;
    }

    private static IReadOnlyList<StudioBoneController> ReadBoneControllers(MdlBuffer buffer, StudioHeader header)
    {
        buffer.EnsureArray(header.BoneControllerIndex, header.NumBoneControllers, BoneControllerSize, "Bone controller");

        var controllers = new StudioBoneController[header.NumBoneControllers];

        for (int i = 0; i < controllers.Length; i++)
        {
            int offset = header.BoneControllerIndex + i * BoneControllerSize;

            var controller = new StudioBoneController
            {
                Index = i,
                BoneIndex = buffer.ReadInt32(offset, "Controller bone"),
                Type = buffer.ReadInt32(offset + 4, "Controller type"),
                Start = buffer.ReadSingle(offset + 8, "Controller start"),
                End = buffer.ReadSingle(offset + 12, "Controller end"),
                Rest = buffer.ReadInt32(offset + 16, "Controller rest"),
                UserIndex = buffer.ReadInt32(offset + 20, "Controller index"),
            };

            if (controller.BoneIndex < -1 || controller.BoneIndex >= header.NumBones)
            {
                throw new MdlFormatException(
                    $"Bone controller {i} bone index {controller.BoneIndex} out of range 0–{header.NumBones - 1}.");
            }

            controllers[i] = controller;
        }

        return controllers;
    }

    private static IReadOnlyList<StudioBone> ReadBones(
        MdlBuffer buffer,
        StudioHeader header,
        IReadOnlyList<StudioBoneController> controllers)
    {
        buffer.EnsureArray(header.BoneIndex, header.NumBones, BoneSize, "Bone");

        var bones = new StudioBone[header.NumBones];

        for (int i = 0; i < bones.Length; i++)
        {
            int offset = header.BoneIndex + i * BoneSize;

            var bone = new StudioBone
            {
                Index = i,
                Name = buffer.ReadName(offset, BoneNameBytes, "Bone name"),
                ParentIndex = buffer.ReadInt32(offset + 32, "Parent bone"),
                Flags = buffer.ReadInt32(offset + 36, "Bone flags"),
            };

            for (int axis = 0; axis < BoneAxisCount; axis++)
            {
                int controllerIndex = buffer.ReadInt32(offset + 40 + axis * 4, "Bone controller reference");

                if (controllerIndex < -1 || controllerIndex >= controllers.Count)
                {
                    throw new MdlFormatException(
                        $"Bone {i} axis {axis} controller index {controllerIndex} out of range.");
                }

                bone.Controllers[axis] = controllerIndex >= 0 ? controllers[controllerIndex] : null;
                bone.Values[axis] = buffer.ReadSingle(offset + 64 + axis * 4, "Bone rest");
                bone.Scales[axis] = buffer.ReadSingle(offset + 88 + axis * 4, "Bone scale");
            }

            bones[i] = bone;
        }

        foreach (StudioBone bone in bones)
        {
            if (bone.ParentIndex == -1)
            {
                continue;
            }

            if (bone.ParentIndex < 0 || bone.ParentIndex >= bones.Length)
            {
                throw new MdlFormatException(
                    $"Bone {bone.Index} parent bone index {bone.ParentIndex} out of range.");
            }

            bone.Parent = bones[bone.ParentIndex];
        }

        return bones;
    }

    private static IReadOnlyList<StudioHitbox> ReadHitboxes(
        MdlBuffer buffer,
        StudioHeader header,
        IReadOnlyList<StudioBone> bones)
    {
        buffer.EnsureArray(header.HitboxIndex, header.NumHitboxes, HitboxSize, "Hitbox");

        var hitboxes = new StudioHitbox[header.NumHitboxes];

        for (int i = 0; i < hitboxes.Length; i++)
        {
            int offset = header.HitboxIndex + i * HitboxSize;

            var hitbox = new StudioHitbox
            {
                Index = i,
                BoneIndex = buffer.ReadInt32(offset, "Hitbox bone"),
                Group = buffer.ReadInt32(offset + 4, "Hitbox group"),
                Min = buffer.ReadVector3(offset + 8, "Hitbox min"),
                Max = buffer.ReadVector3(offset + 20, "Hitbox max"),
            };

            if (hitbox.BoneIndex < 0 || hitbox.BoneIndex >= bones.Count)
            {
                throw new MdlFormatException(
                    $"Hitbox {i} bone index {hitbox.BoneIndex} out of range.");
            }

            hitbox.Bone = bones[hitbox.BoneIndex];
            hitboxes[i] = hitbox;
        }

        return hitboxes;
    }

    private static List<StudioSequenceGroup> ReadSequenceGroups(
        string fullPath,
        MdlBuffer mainBuffer,
        StudioHeader header,
        List<LoadDiagnostic> diagnostics)
    {
        var groups = new List<StudioSequenceGroup>(Math.Max(header.NumSequenceGroups, 0));

        if (header.NumSequenceGroups <= 0)
        {
            return groups;
        }

        mainBuffer.EnsureArray(header.SequenceGroupIndex, header.NumSequenceGroups, SequenceGroupSize, "Sequence group");

        for (int i = 0; i < header.NumSequenceGroups; i++)
        {
            int offset = header.SequenceGroupIndex + i * SequenceGroupSize;

            var group = new StudioSequenceGroup
            {
                Index = i,
                Label = mainBuffer.ReadName(offset, 32, "Sequence group name"),
            };

            if (i == 0)
            {
                group.FilePath = fullPath;
                group.Data = mainBuffer.Bytes;
                group.AnimationBaseOffset = mainBuffer.ReadInt32(offset + 100, "Sequence group animation base");
                groups.Add(group);
                continue;
            }

            string fileName = ModelFiles.SidecarName(fullPath, i.ToString("D2", CultureInfo.InvariantCulture));
            string? groupPath = ModelFiles.FindSibling(fullPath, fileName);

            if (groupPath is null)
            {
                diagnostics.Add(new LoadDiagnostic(
                    DiagnosticSeverity.Warning,
                    $"Sequence group file {fileName} does not exist, animation for this group unavailable.",
                    fullPath));
                groups.Add(group);
                continue;
            }

            if (!TryLoadSequenceGroup(groupPath, out byte[]? bytes, out string? error))
            {
                diagnostics.Add(new LoadDiagnostic(
                    DiagnosticSeverity.Warning,
                    $"Cannot use sequence group file {fileName}: {error}",
                    groupPath));
                groups.Add(group);
                continue;
            }

            group.FilePath = groupPath;
            group.Data = bytes!;
            groups.Add(group);
        }

        return groups;
    }

    private static bool TryLoadSequenceGroup(string path, out byte[]? bytes, out string? error)
    {
        bytes = null;
        error = null;

        try
        {
            byte[] data = File.ReadAllBytes(path);

            if (data.Length < SequenceGroupHeaderSize)
            {
                error = $"File length {data.Length} is less than sequence group header length {SequenceGroupHeaderSize}.";
                return false;
            }

            var buffer = new MdlBuffer(data, path);
            string id = NameCodec.Decode(buffer.Slice(0, 4, "Sequence group ID"));

            if (!string.Equals(id, "IDSQ", StringComparison.Ordinal)
                && !string.Equals(id, "IDST", StringComparison.Ordinal))
            {
                error = $"File ID is \"{id}\", not a sequence group file.";
                return false;
            }

            int version = buffer.ReadInt32(4, "Sequence group version");
            if (version != ExpectedVersion)
            {
                error = $"Sequence group version is {version}, only {ExpectedVersion} is supported.";
                return false;
            }

            int declaredLength = buffer.ReadInt32(72, "Sequence group length");
            if (declaredLength > data.Length)
            {
                error = $"Sequence group truncated: declared {declaredLength} bytes, actual {data.Length} bytes.";
                return false;
            }

            bytes = data;
            return true;
        }
        catch (MdlFormatException ex)
        {
            error = ex.Message;
            return false;
        }
        catch (IOException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static IReadOnlyList<StudioSequence> ReadSequences(
        MdlBuffer buffer,
        StudioHeader header,
        IReadOnlyList<StudioBone> bones,
        IReadOnlyList<StudioSequenceGroup> groups,
        List<LoadDiagnostic> diagnostics)
    {
        buffer.EnsureArray(header.SequenceIndex, header.NumSequences, SequenceSize, "Sequence");

        var sequences = new StudioSequence[header.NumSequences];
        bool warnedMissingGroups = false;

        for (int i = 0; i < sequences.Length; i++)
        {
            int offset = header.SequenceIndex + i * SequenceSize;

            var sequence = new StudioSequence
            {
                Index = i,
                Name = buffer.ReadName(offset, SequenceLabelBytes, "Sequence name"),
                Fps = buffer.ReadSingle(offset + 32, "Sequence frame rate"),
                Flags = (StudioSequenceFlags)buffer.ReadInt32(offset + 36, "Sequence flags"),
                Activity = buffer.ReadInt32(offset + 40, "Sequence activity"),
                ActivityWeight = buffer.ReadInt32(offset + 44, "Sequence activity weight"),
                FrameCount = buffer.ReadInt32(offset + 56, "Sequence frame count"),
                MotionType = buffer.ReadInt32(offset + 68, "Motion type"),
                MotionBone = buffer.ReadInt32(offset + 72, "Motion bone"),
                LinearMovement = buffer.ReadVector3(offset + 76, "Linear movement"),
                BoundsMin = buffer.ReadVector3(offset + 96, "Sequence bounding box min"),
                BoundsMax = buffer.ReadVector3(offset + 108, "Sequence bounding box max"),
                BlendCount = buffer.ReadInt32(offset + 120, "Blend count"),
                AnimationIndex = buffer.ReadInt32(offset + 124, "Animation offset"),
                BlendParent = buffer.ReadInt32(offset + 152, "Blend parent"),
                SequenceGroup = buffer.ReadInt32(offset + 156, "Sequence group"),
                EntryNode = buffer.ReadInt32(offset + 160, "Entry node"),
                ExitNode = buffer.ReadInt32(offset + 164, "Exit node"),
                NodeFlags = buffer.ReadInt32(offset + 168, "Node flags"),
                NextSequence = buffer.ReadInt32(offset + 172, "Next sequence"),
            };

            sequence.Events = ReadSequenceEvents(
                buffer,
                buffer.ReadInt32(offset + 48, "Event count"),
                buffer.ReadInt32(offset + 52, "Event offset"),
                i);

            sequence.Pivots = ReadSequencePivots(
                buffer,
                buffer.ReadInt32(offset + 60, "Pivot count"),
                buffer.ReadInt32(offset + 64, "Pivot offset"),
                i);

            sequence.Blends = new[]
            {
                new StudioSequenceBlend(
                    buffer.ReadInt32(offset + 128, "Blend axis type"),
                    buffer.ReadSingle(offset + 136, "Blend start"),
                    buffer.ReadSingle(offset + 144, "Blend end")),
                new StudioSequenceBlend(
                    buffer.ReadInt32(offset + 132, "Blend axis type"),
                    buffer.ReadSingle(offset + 140, "Blend start"),
                    buffer.ReadSingle(offset + 148, "Blend end")),
            };

            if (sequence.FrameCount < 0 || sequence.BlendCount < 0)
            {
                throw new MdlFormatException(
                    $"Sequence {i} frame count or blend count is negative: {sequence.FrameCount} / {sequence.BlendCount}.");
            }

            ValidateSequenceAnimation(buffer, sequence, bones.Count, groups, i, diagnostics, ref warnedMissingGroups);
            sequences[i] = sequence;
        }

        return sequences;
    }

    private static IReadOnlyList<StudioSequenceEvent> ReadSequenceEvents(
        MdlBuffer buffer,
        int count,
        int offset,
        int sequenceIndex)
    {
        buffer.EnsureArray(offset, count, SequenceEventSize, $"Sequence {sequenceIndex} event");

        var events = new StudioSequenceEvent[count];

        for (int i = 0; i < events.Length; i++)
        {
            int eventOffset = offset + i * SequenceEventSize;

            events[i] = new StudioSequenceEvent
            {
                Frame = buffer.ReadInt32(eventOffset, "Event frame"),
                Event = buffer.ReadInt32(eventOffset + 4, "Event ID"),
                Type = buffer.ReadInt32(eventOffset + 8, "Event type"),
                Options = buffer.ReadName(eventOffset + 12, EventOptionsBytes, "Event options"),
            };
        }

        return events;
    }

    private static IReadOnlyList<StudioSequencePivot> ReadSequencePivots(
        MdlBuffer buffer,
        int count,
        int offset,
        int sequenceIndex)
    {
        buffer.EnsureArray(offset, count, SequencePivotSize, $"Sequence {sequenceIndex} pivot");

        var pivots = new StudioSequencePivot[count];

        for (int i = 0; i < pivots.Length; i++)
        {
            int pivotOffset = offset + i * SequencePivotSize;

            pivots[i] = new StudioSequencePivot
            {
                Origin = buffer.ReadVector3(pivotOffset, "Pivot position"),
                Start = buffer.ReadInt32(pivotOffset + 12, "Pivot start frame"),
                End = buffer.ReadInt32(pivotOffset + 16, "Pivot end frame"),
            };
        }

        return pivots;
    }

    private static void ValidateSequenceAnimation(
        MdlBuffer buffer,
        StudioSequence sequence,
        int boneCount,
        IReadOnlyList<StudioSequenceGroup> groups,
        int sequenceIndex,
        List<LoadDiagnostic> diagnostics,
        ref bool warnedMissingGroups)
    {
        if (groups.Count == 0)
        {
            if (!warnedMissingGroups)
            {
                diagnostics.Add(new LoadDiagnostic(
                    DiagnosticSeverity.Warning,
                    "Model has no sequence groups, animation unavailable.",
                    buffer.SourcePath));
                warnedMissingGroups = true;
            }

            return;
        }

        if (sequence.SequenceGroup < 0 || sequence.SequenceGroup >= groups.Count)
        {
            throw new MdlFormatException(
                $"Sequence {sequenceIndex} sequence group index {sequence.SequenceGroup} out of range 0–{groups.Count - 1}.");
        }

        StudioSequenceGroup group = groups[sequence.SequenceGroup];
        if (!group.IsLoaded || sequence.BlendCount <= 0 || boneCount == 0)
        {
            return;
        }

        long tableOffset = (long)group.AnimationBaseOffset + sequence.AnimationIndex;
        long tableSize = (long)sequence.BlendCount * boneCount * BoneAxisCount * sizeof(short);

        if (sequence.AnimationIndex < 0 || tableOffset + tableSize > group.Data.Length)
        {
            throw new MdlFormatException(
                $"Sequence {sequenceIndex} animation table out of range: offset {tableOffset}, length {tableSize}, "
                + $"Group data {group.Data.Length} bytes ({group.FilePath}).");
        }
    }

    private static (IReadOnlyList<StudioTexture> Textures, IReadOnlyList<StudioSkinFamily> SkinFamilies)
        ReadTextures(
            string fullPath,
            MdlBuffer mainBuffer,
            StudioHeader header,
            List<LoadDiagnostic> diagnostics)
    {
        MdlBuffer textureBuffer = mainBuffer;
        StudioHeader textureHeader = header;
        bool isExternal = false;

        // GoldSrc 的惯例：纹理表可以整体放在同目录的 <name>T.mdl 里。这类模型的主文件把
        // 纹理数量与纹理表偏移都写成 0（studiomdl 早期输出的一种形态），贴图与皮肤表都在
        // T 文件里。因此「没有纹理」（numtextures <= 0）和「纹理表偏移为 0」（指向外部文件）
        // 两种迹象都当作「贴图在 T 文件里」。
        if (header.NumTextures <= 0 || header.TextureIndex == 0)
        {
            string fileName = ModelFiles.SidecarName(fullPath, "T");
            string? texturePath = ModelFiles.FindSibling(fullPath, fileName);

            if (texturePath is null)
            {
                diagnostics.Add(new LoadDiagnostic(
                    DiagnosticSeverity.Warning,
                    $"External texture file {fileName} does not exist, the model is shown as a white model.",
                    fullPath));
                return (Array.Empty<StudioTexture>(), Array.Empty<StudioSkinFamily>());
            }

            try
            {
                byte[] bytes = File.ReadAllBytes(texturePath);
                var buffer = new MdlBuffer(bytes, texturePath);
                StudioHeader externalHeader = ReadHeader(buffer, requireName: false);

                if (externalHeader.NumTextures <= 0 || externalHeader.TextureIndex == 0)
                {
                    throw new MdlFormatException("Texture file contains no texture table.");
                }

                textureBuffer = buffer;
                textureHeader = externalHeader;
                isExternal = true;
            }
            catch (MdlFormatException ex)
            {
                diagnostics.Add(new LoadDiagnostic(
                    DiagnosticSeverity.Warning,
                    $"Cannot use external texture file: {ex.Message}",
                    texturePath));
                return (Array.Empty<StudioTexture>(), Array.Empty<StudioSkinFamily>());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                diagnostics.Add(new LoadDiagnostic(
                    DiagnosticSeverity.Warning,
                    $"Cannot read external texture file: {ex.Message}",
                    texturePath));
                return (Array.Empty<StudioTexture>(), Array.Empty<StudioSkinFamily>());
            }
        }

        var textures = new List<StudioTexture>(Math.Max(textureHeader.NumTextures, 0));

        if (textureHeader.NumTextures > 0 && textureHeader.TextureIndex != 0)
        {
            textureBuffer.EnsureArray(textureHeader.TextureIndex, textureHeader.NumTextures, TextureSize, "Texture table");

            for (int i = 0; i < textureHeader.NumTextures; i++)
            {
                int offset = textureHeader.TextureIndex + i * TextureSize;

                var texture = new StudioTexture
                {
                    Index = i,
                    Name = textureBuffer.ReadName(offset, TextureNameBytes, "Texture name"),
                    Flags = (StudioTextureFlags)textureBuffer.ReadInt32(offset + 64, "Texture flags"),
                    Width = textureBuffer.ReadInt32(offset + 68, "Texture width"),
                    Height = textureBuffer.ReadInt32(offset + 72, "Texture height"),
                    IsExternal = isExternal,
                };

                if (texture.Width <= 0 || texture.Height <= 0)
                {
                    diagnostics.Add(new LoadDiagnostic(
                        DiagnosticSeverity.Warning,
                        $"Texture {i} ({texture.Name}) has invalid size: {texture.Width}x{texture.Height}.",
                        textureBuffer.SourcePath));
                    texture.Palette = new byte[PaletteSize];
                    textures.Add(texture);
                    continue;
                }

                long pixelCount = (long)texture.Width * texture.Height;
                if (pixelCount > int.MaxValue)
                {
                    throw new MdlFormatException($"Texture {i} size too large: {texture.Width}x{texture.Height}.");
                }

                int dataOffset = textureBuffer.ReadInt32(offset + 76, "Texture data offset");
                textureBuffer.EnsureRange(dataOffset, pixelCount + PaletteSize, $"Texture {i} data");

                texture.Pixels = textureBuffer.Memory(dataOffset, (int)pixelCount, $"Texture {i} pixels");
                texture.Palette = textureBuffer.Memory(
                    dataOffset + (int)pixelCount, PaletteSize, $"Texture {i} palette");
                textures.Add(texture);
            }
        }

        return (textures, ReadSkinFamilies(textureBuffer, textureHeader));
    }

    private static IReadOnlyList<StudioSkinFamily> ReadSkinFamilies(MdlBuffer buffer, StudioHeader header)
    {
        if (header.NumSkinFamilies <= 0 || header.NumSkinRefs <= 0)
        {
            return Array.Empty<StudioSkinFamily>();
        }

        long totalRefs = (long)header.NumSkinFamilies * header.NumSkinRefs;
        if (totalRefs > int.MaxValue)
        {
            throw new MdlFormatException($"Skin family data too large: {header.NumSkinFamilies} x {header.NumSkinRefs}.");
        }

        buffer.EnsureRange(header.SkinIndex, totalRefs * sizeof(short), "Skin table");

        var families = new StudioSkinFamily[header.NumSkinFamilies];

        for (int i = 0; i < families.Length; i++)
        {
            var indices = new int[header.NumSkinRefs];

            for (int r = 0; r < indices.Length; r++)
            {
                int offset = header.SkinIndex + (i * header.NumSkinRefs + r) * sizeof(short);
                indices[r] = buffer.ReadInt16(offset, "Skin reference");
            }

            families[i] = new StudioSkinFamily { Index = i, TextureIndices = indices };
        }

        return families;
    }

    private static IReadOnlyList<StudioBodyPart> ReadBodyParts(
        MdlBuffer buffer,
        StudioHeader header,
        IReadOnlyList<StudioBone> bones)
    {
        buffer.EnsureArray(header.BodyPartIndex, header.NumBodyParts, BodyPartSize, "Body part");

        var bodyParts = new StudioBodyPart[header.NumBodyParts];
        int subModelIndex = 0;

        for (int i = 0; i < bodyParts.Length; i++)
        {
            int offset = header.BodyPartIndex + i * BodyPartSize;

            var bodyPart = new StudioBodyPart
            {
                Index = i,
                Name = buffer.ReadName(offset, ModelNameBytes, "Body part name"),
                Base = buffer.ReadInt32(offset + BodyPartBaseOffset, "Body part base"),
            };

            // GoldSrc 的结构顺序是 nummodels 在 base 之前；读反会让多子模型的部件
            // （例如 barney 的 gun、hgrunt 的 heads/weapons）只加载第一个子模型。
            int modelCount = buffer.ReadInt32(offset + BodyPartSubModelCountOffset, "Submodel count");
            int modelIndex = buffer.ReadInt32(offset + BodyPartSubModelIndexOffset, "Submodel offset");

            buffer.EnsureArray(modelIndex, modelCount, SubModelSize, $"Body part {i} submodel");

            var subModels = new StudioSubModel[modelCount];

            for (int m = 0; m < subModels.Length; m++)
            {
                subModels[m] = ReadSubModel(buffer, modelIndex + m * SubModelSize, bones, subModelIndex++);
            }

            bodyPart.SubModels = subModels;
            bodyParts[i] = bodyPart;
        }

        return bodyParts;
    }

    private static StudioSubModel ReadSubModel(
        MdlBuffer buffer,
        int offset,
        IReadOnlyList<StudioBone> bones,
        int index)
    {
        int type = buffer.ReadInt32(offset + 64, "Submodel type");
        float boundingRadius = buffer.ReadSingle(offset + 68, "Submodel bounding radius");
        int meshCount = buffer.ReadInt32(offset + 72, "Mesh count");
        int meshIndex = buffer.ReadInt32(offset + 76, "Mesh offset");
        int vertexCount = buffer.ReadInt32(offset + 80, "Vertex count");
        int vertexInfoIndex = buffer.ReadInt32(offset + 84, "Vertex bone info offset");
        int vertexIndex = buffer.ReadInt32(offset + 88, "Vertex offset");
        int normalCount = buffer.ReadInt32(offset + 92, "Normal count");
        int normalInfoIndex = buffer.ReadInt32(offset + 96, "Normal bone info offset");
        int normalIndex = buffer.ReadInt32(offset + 100, "Normal offset");

        return new StudioSubModel
        {
            Index = index,
            Name = buffer.ReadName(offset, ModelNameBytes, "Submodel name"),
            Type = type,
            BoundingRadius = boundingRadius,
            Meshes = ReadMeshes(buffer, meshIndex, meshCount, vertexCount, normalCount, index),
            Vertices = ReadVertices(buffer, vertexIndex, vertexInfoIndex, vertexCount, bones, index, "Vertex"),
            Normals = ReadVertices(buffer, normalIndex, normalInfoIndex, normalCount, bones, index, "Normal"),
        };
    }

    private static IReadOnlyList<StudioMesh> ReadMeshes(
        MdlBuffer buffer,
        int meshIndex,
        int meshCount,
        int vertexCount,
        int normalCount,
        int subModelIndex)
    {
        buffer.EnsureArray(meshIndex, meshCount, MeshSize, $"Submodel {subModelIndex} mesh");

        var meshes = new StudioMesh[meshCount];

        for (int i = 0; i < meshes.Length; i++)
        {
            int offset = meshIndex + i * MeshSize;

            meshes[i] = new StudioMesh
            {
                Index = i,
                TriangleCount = buffer.ReadInt32(offset, "Triangle count"),
                NormalCount = buffer.ReadInt32(offset + 12, "Mesh normal count"),
                SkinRef = buffer.ReadInt32(offset + 8, "Skin reference"),
                TriangleCommands = ReadTriangleCommands(
                    buffer,
                    buffer.ReadInt32(offset + 4, "Triangle command offset"),
                    vertexCount,
                    normalCount,
                    subModelIndex,
                    i),
            };
        }

        return meshes;
    }

    private static ReadOnlyMemory<short> ReadTriangleCommands(
        MdlBuffer buffer,
        int offset,
        int vertexCount,
        int normalCount,
        int subModelIndex,
        int meshIndex)
    {
        string what = $"Submodel {subModelIndex} mesh {meshIndex} triangle commands";
        var values = new List<short>();
        int cursor = offset;

        while (true)
        {
            short count = buffer.ReadInt16(cursor, what);
            cursor += sizeof(short);
            values.Add(count);

            if (count == 0)
            {
                break;
            }

            int vertices = Math.Abs((int)count);
            buffer.EnsureRange(cursor, (long)vertices * TriangleVertexShorts * sizeof(short), what);

            for (int v = 0; v < vertices; v++)
            {
                int vertexOffset = cursor + v * TriangleVertexShorts * sizeof(short);

                short vertexIndex = buffer.ReadInt16(vertexOffset, what);
                short normalIndex = buffer.ReadInt16(vertexOffset + 2, what);
                short s = buffer.ReadInt16(vertexOffset + 4, what);
                short t = buffer.ReadInt16(vertexOffset + 6, what);

                if ((uint)(ushort)vertexIndex >= (uint)vertexCount)
                {
                    throw new MdlFormatException(
                        $"{what} vertex index {vertexIndex} out of range 0–{vertexCount - 1}.");
                }

                if ((uint)(ushort)normalIndex >= (uint)normalCount)
                {
                    throw new MdlFormatException(
                        $"{what} normal index {normalIndex} out of range 0–{normalCount - 1}.");
                }

                values.Add(vertexIndex);
                values.Add(normalIndex);
                values.Add(s);
                values.Add(t);
            }

            cursor += vertices * TriangleVertexShorts * sizeof(short);
        }

        return values.ToArray();
    }

    private static IReadOnlyList<StudioVertex> ReadVertices(
        MdlBuffer buffer,
        int positionIndex,
        int boneInfoIndex,
        int count,
        IReadOnlyList<StudioBone> bones,
        int subModelIndex,
        string what)
    {
        if (count < 0)
        {
            throw new MdlFormatException($"Submodel {subModelIndex} {what} count is negative: {count}.");
        }

        if (count == 0)
        {
            return Array.Empty<StudioVertex>();
        }

        string label = $"Submodel {subModelIndex} {what}";
        buffer.EnsureRange(positionIndex, (long)count * 12, label);
        buffer.EnsureRange(boneInfoIndex, count, label);

        var vertices = new StudioVertex[count];

        for (int i = 0; i < vertices.Length; i++)
        {
            int boneIndex = buffer.ReadByte(boneInfoIndex + i, label);

            if (boneIndex >= bones.Count)
            {
                throw new MdlFormatException(
                    $"{label} {i} bone index {boneIndex} out of range 0–{bones.Count - 1}.");
            }

            vertices[i] = new StudioVertex(
                buffer.ReadVector3(positionIndex + i * 12, label),
                bones[boneIndex]);
        }

        return vertices;
    }

    private static IReadOnlyList<StudioAttachment> ReadAttachments(
        MdlBuffer buffer,
        StudioHeader header,
        IReadOnlyList<StudioBone> bones)
    {
        buffer.EnsureArray(header.AttachmentIndex, header.NumAttachments, AttachmentSize, "Attachment");

        var attachments = new StudioAttachment[header.NumAttachments];

        for (int i = 0; i < attachments.Length; i++)
        {
            int offset = header.AttachmentIndex + i * AttachmentSize;

            var attachment = new StudioAttachment
            {
                Index = i,
                Name = buffer.ReadName(offset, AttachmentNameBytes, "Attachment name"),
                Type = buffer.ReadInt32(offset + 32, "Attachment type"),
                BoneIndex = buffer.ReadInt32(offset + 36, "Attachment bone"),
                Origin = buffer.ReadVector3(offset + 40, "Attachment origin"),
                Vectors = new[]
                {
                    buffer.ReadVector3(offset + 52, "Attachment vectors"),
                    buffer.ReadVector3(offset + 64, "Attachment vectors"),
                    buffer.ReadVector3(offset + 76, "Attachment vectors"),
                },
            };

            if (attachment.BoneIndex < 0 || attachment.BoneIndex >= bones.Count)
            {
                throw new MdlFormatException(
                    $"Attachment {i} bone index {attachment.BoneIndex} out of range.");
            }

            attachment.Bone = bones[attachment.BoneIndex];
            attachments[i] = attachment;
        }

        return attachments;
    }

    private static IReadOnlyList<StudioTransition> ReadTransitions(MdlBuffer buffer, StudioHeader header)
    {
        if (header.NumTransitions <= 0)
        {
            return Array.Empty<StudioTransition>();
        }

        int count = header.NumTransitions;
        buffer.EnsureRange(header.TransitionIndex, (long)count * count, "Transition");

        var transitions = new StudioTransition[count];

        for (int i = 0; i < transitions.Length; i++)
        {
            transitions[i] = new StudioTransition
            {
                Index = i,
                RawData = buffer.Memory(header.TransitionIndex + i * count, count, "Transition row"),
            };
        }

        return transitions;
    }
}

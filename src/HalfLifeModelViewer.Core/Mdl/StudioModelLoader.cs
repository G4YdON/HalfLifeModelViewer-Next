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
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("模型路径为空。", nameof(path));
        }

        string fullPath = Path.GetFullPath(path);
        byte[] mainBytes = File.ReadAllBytes(fullPath);
        var mainBuffer = new MdlBuffer(mainBytes, fullPath);

        var diagnostics = new List<LoadDiagnostic>();
        StudioHeader header = ReadHeader(mainBuffer, requireName: true);

        if (header.Length < mainBytes.Length)
        {
            diagnostics.Add(new LoadDiagnostic(
                DiagnosticSeverity.Info,
                $"文件比头部声明长 {mainBytes.Length - header.Length} 字节，尾部数据已忽略。",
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
                $"文件长度 {buffer.Length} 小于头部长度 {HeaderSize}（{buffer.SourcePath}）。");
        }

        string id = NameDecoder.Decode(buffer.Slice(0, 4, "文件标识"));
        if (!string.Equals(id, "IDST", StringComparison.Ordinal))
        {
            string hint = string.Equals(id, "IDSQ", StringComparison.Ordinal)
                ? "这是序列组文件，请打开主文件。"
                : string.Empty;
            throw new MdlFormatException($"文件标识为 \"{id}\"，不是 IDST 模型文件。{hint}");
        }

        int version = buffer.ReadInt32(4, "版本");
        if (version != ExpectedVersion)
        {
            throw new MdlFormatException($"不支持的模型版本 {version}，仅支持 {ExpectedVersion}。");
        }

        var header = new StudioHeader
        {
            Id = buffer.ReadInt32(0, "文件标识"),
            Version = version,
            Name = buffer.ReadName(8, ModelNameBytes, "模型名称"),
            Length = buffer.ReadInt32(72, "文件长度"),
            EyePosition = buffer.ReadVector3(76, "视点"),
            Min = buffer.ReadVector3(88, "运动包围盒最小点"),
            Max = buffer.ReadVector3(100, "运动包围盒最大点"),
            ClipMin = buffer.ReadVector3(112, "裁剪盒最小点"),
            ClipMax = buffer.ReadVector3(124, "裁剪盒最大点"),
            Flags = (StudioModelFlags)buffer.ReadInt32(136, "模型标志"),
            NumBones = buffer.ReadInt32(140, "骨骼数量"),
            BoneIndex = buffer.ReadInt32(144, "骨骼偏移"),
            NumBoneControllers = buffer.ReadInt32(148, "骨骼控制器数量"),
            BoneControllerIndex = buffer.ReadInt32(152, "骨骼控制器偏移"),
            NumHitboxes = buffer.ReadInt32(156, "碰撞盒数量"),
            HitboxIndex = buffer.ReadInt32(160, "碰撞盒偏移"),
            NumSequences = buffer.ReadInt32(164, "序列数量"),
            SequenceIndex = buffer.ReadInt32(168, "序列偏移"),
            NumSequenceGroups = buffer.ReadInt32(172, "序列组数量"),
            SequenceGroupIndex = buffer.ReadInt32(176, "序列组偏移"),
            NumTextures = buffer.ReadInt32(180, "纹理数量"),
            TextureIndex = buffer.ReadInt32(184, "纹理表偏移"),
            TextureDataIndex = buffer.ReadInt32(188, "纹理数据偏移"),
            NumSkinRefs = buffer.ReadInt32(192, "皮肤引用数量"),
            NumSkinFamilies = buffer.ReadInt32(196, "皮肤族数量"),
            SkinIndex = buffer.ReadInt32(200, "皮肤表偏移"),
            NumBodyParts = buffer.ReadInt32(204, "身体部件数量"),
            BodyPartIndex = buffer.ReadInt32(208, "身体部件偏移"),
            NumAttachments = buffer.ReadInt32(212, "附件数量"),
            AttachmentIndex = buffer.ReadInt32(216, "附件偏移"),
            SoundTable = buffer.ReadInt32(220, "声音表"),
            SoundIndex = buffer.ReadInt32(224, "声音数据偏移"),
            SoundGroups = buffer.ReadInt32(228, "声音组数量"),
            SoundGroupIndex = buffer.ReadInt32(232, "声音组偏移"),
            NumTransitions = buffer.ReadInt32(236, "过渡数量"),
            TransitionIndex = buffer.ReadInt32(240, "过渡偏移"),
        };

        if (header.Length < HeaderSize)
        {
            throw new MdlFormatException($"头部声明文件长度为 {header.Length}，小于头部大小 {HeaderSize}。");
        }

        if (header.Length > buffer.Length)
        {
            throw new MdlFormatException(
                $"文件被截断：头部声明 {header.Length} 字节，实际 {buffer.Length} 字节（{buffer.SourcePath}）。");
        }

        if (requireName && header.Name.Length == 0)
        {
            throw new MdlFormatException("文件缺少主模型名称，可能是外部纹理文件。");
        }

        return header;
    }

    private static IReadOnlyList<StudioBoneController> ReadBoneControllers(MdlBuffer buffer, StudioHeader header)
    {
        buffer.EnsureArray(header.BoneControllerIndex, header.NumBoneControllers, BoneControllerSize, "骨骼控制器");

        var controllers = new StudioBoneController[header.NumBoneControllers];

        for (int i = 0; i < controllers.Length; i++)
        {
            int offset = header.BoneControllerIndex + i * BoneControllerSize;

            var controller = new StudioBoneController
            {
                Index = i,
                BoneIndex = buffer.ReadInt32(offset, "控制器骨骼"),
                Type = buffer.ReadInt32(offset + 4, "控制器类型"),
                Start = buffer.ReadSingle(offset + 8, "控制器起点"),
                End = buffer.ReadSingle(offset + 12, "控制器终点"),
                Rest = buffer.ReadInt32(offset + 16, "控制器静止值"),
                UserIndex = buffer.ReadInt32(offset + 20, "控制器序号"),
            };

            if (controller.BoneIndex < -1 || controller.BoneIndex >= header.NumBones)
            {
                throw new MdlFormatException(
                    $"骨骼控制器 {i} 的骨骼序号 {controller.BoneIndex} 超出范围 0–{header.NumBones - 1}。");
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
        buffer.EnsureArray(header.BoneIndex, header.NumBones, BoneSize, "骨骼");

        var bones = new StudioBone[header.NumBones];

        for (int i = 0; i < bones.Length; i++)
        {
            int offset = header.BoneIndex + i * BoneSize;

            var bone = new StudioBone
            {
                Index = i,
                Name = buffer.ReadName(offset, BoneNameBytes, "骨骼名称"),
                ParentIndex = buffer.ReadInt32(offset + 32, "父骨骼"),
                Flags = buffer.ReadInt32(offset + 36, "骨骼标志"),
            };

            for (int axis = 0; axis < BoneAxisCount; axis++)
            {
                int controllerIndex = buffer.ReadInt32(offset + 40 + axis * 4, "骨骼控制器引用");

                if (controllerIndex < -1 || controllerIndex >= controllers.Count)
                {
                    throw new MdlFormatException(
                        $"骨骼 {i} 第 {axis} 轴的控制器序号 {controllerIndex} 超出范围。");
                }

                bone.Controllers[axis] = controllerIndex >= 0 ? controllers[controllerIndex] : null;
                bone.Values[axis] = buffer.ReadSingle(offset + 64 + axis * 4, "骨骼静止值");
                bone.Scales[axis] = buffer.ReadSingle(offset + 88 + axis * 4, "骨骼缩放");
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
                    $"骨骼 {bone.Index} 的父骨骼序号 {bone.ParentIndex} 超出范围。");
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
        buffer.EnsureArray(header.HitboxIndex, header.NumHitboxes, HitboxSize, "碰撞盒");

        var hitboxes = new StudioHitbox[header.NumHitboxes];

        for (int i = 0; i < hitboxes.Length; i++)
        {
            int offset = header.HitboxIndex + i * HitboxSize;

            var hitbox = new StudioHitbox
            {
                Index = i,
                BoneIndex = buffer.ReadInt32(offset, "碰撞盒骨骼"),
                Group = buffer.ReadInt32(offset + 4, "碰撞盒组"),
                Min = buffer.ReadVector3(offset + 8, "碰撞盒最小点"),
                Max = buffer.ReadVector3(offset + 20, "碰撞盒最大点"),
            };

            if (hitbox.BoneIndex < 0 || hitbox.BoneIndex >= bones.Count)
            {
                throw new MdlFormatException(
                    $"碰撞盒 {i} 的骨骼序号 {hitbox.BoneIndex} 超出范围。");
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

        mainBuffer.EnsureArray(header.SequenceGroupIndex, header.NumSequenceGroups, SequenceGroupSize, "序列组");

        string directory = Path.GetDirectoryName(fullPath) ?? ".";
        string stem = Path.GetFileNameWithoutExtension(fullPath);
        string extension = Path.GetExtension(fullPath);

        for (int i = 0; i < header.NumSequenceGroups; i++)
        {
            int offset = header.SequenceGroupIndex + i * SequenceGroupSize;

            var group = new StudioSequenceGroup
            {
                Index = i,
                Label = mainBuffer.ReadName(offset, 32, "序列组名称"),
            };

            if (i == 0)
            {
                group.FilePath = fullPath;
                group.Data = mainBuffer.Bytes;
                group.AnimationBaseOffset = mainBuffer.ReadInt32(offset + 100, "序列组动画基址");
                groups.Add(group);
                continue;
            }

            string fileName = stem + i.ToString("D2", CultureInfo.InvariantCulture) + extension;
            string? groupPath = FindResource(directory, fileName);

            if (groupPath is null)
            {
                diagnostics.Add(new LoadDiagnostic(
                    DiagnosticSeverity.Warning,
                    $"序列组文件 {fileName} 不存在，该组动画不可用。",
                    fullPath));
                groups.Add(group);
                continue;
            }

            if (!TryLoadSequenceGroup(groupPath, out byte[]? bytes, out string? error))
            {
                diagnostics.Add(new LoadDiagnostic(
                    DiagnosticSeverity.Warning,
                    $"序列组文件 {fileName} 无法使用：{error}",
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
                error = $"文件长度 {data.Length} 小于序列组头部长度 {SequenceGroupHeaderSize}。";
                return false;
            }

            var buffer = new MdlBuffer(data, path);
            string id = NameDecoder.Decode(buffer.Slice(0, 4, "序列组标识"));

            if (!string.Equals(id, "IDSQ", StringComparison.Ordinal)
                && !string.Equals(id, "IDST", StringComparison.Ordinal))
            {
                error = $"文件标识为 \"{id}\"，不是序列组文件。";
                return false;
            }

            int version = buffer.ReadInt32(4, "序列组版本");
            if (version != ExpectedVersion)
            {
                error = $"序列组版本为 {version}，仅支持 {ExpectedVersion}。";
                return false;
            }

            int declaredLength = buffer.ReadInt32(72, "序列组长度");
            if (declaredLength > data.Length)
            {
                error = $"序列组被截断：声明 {declaredLength} 字节，实际 {data.Length} 字节。";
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
        buffer.EnsureArray(header.SequenceIndex, header.NumSequences, SequenceSize, "序列");

        var sequences = new StudioSequence[header.NumSequences];
        bool warnedMissingGroups = false;

        for (int i = 0; i < sequences.Length; i++)
        {
            int offset = header.SequenceIndex + i * SequenceSize;

            var sequence = new StudioSequence
            {
                Index = i,
                Name = buffer.ReadName(offset, SequenceLabelBytes, "序列名称"),
                Fps = buffer.ReadSingle(offset + 32, "序列帧率"),
                Flags = (StudioSequenceFlags)buffer.ReadInt32(offset + 36, "序列标志"),
                Activity = buffer.ReadInt32(offset + 40, "序列活动"),
                ActivityWeight = buffer.ReadInt32(offset + 44, "序列活动权重"),
                FrameCount = buffer.ReadInt32(offset + 56, "序列帧数"),
                MotionType = buffer.ReadInt32(offset + 68, "移动类型"),
                MotionBone = buffer.ReadInt32(offset + 72, "移动骨骼"),
                LinearMovement = buffer.ReadVector3(offset + 76, "线性移动"),
                BoundsMin = buffer.ReadVector3(offset + 96, "序列包围盒最小点"),
                BoundsMax = buffer.ReadVector3(offset + 108, "序列包围盒最大点"),
                BlendCount = buffer.ReadInt32(offset + 120, "混合数量"),
                AnimationIndex = buffer.ReadInt32(offset + 124, "动画偏移"),
                BlendParent = buffer.ReadInt32(offset + 152, "混合父节点"),
                SequenceGroup = buffer.ReadInt32(offset + 156, "序列组"),
                EntryNode = buffer.ReadInt32(offset + 160, "入口节点"),
                ExitNode = buffer.ReadInt32(offset + 164, "出口节点"),
                NodeFlags = buffer.ReadInt32(offset + 168, "节点标志"),
                NextSequence = buffer.ReadInt32(offset + 172, "下一序列"),
            };

            sequence.Events = ReadSequenceEvents(
                buffer,
                buffer.ReadInt32(offset + 48, "事件数量"),
                buffer.ReadInt32(offset + 52, "事件偏移"),
                i);

            sequence.Pivots = ReadSequencePivots(
                buffer,
                buffer.ReadInt32(offset + 60, "轴心数量"),
                buffer.ReadInt32(offset + 64, "轴心偏移"),
                i);

            sequence.Blends = new[]
            {
                new StudioSequenceBlend(
                    buffer.ReadInt32(offset + 128, "混合轴类型"),
                    buffer.ReadSingle(offset + 136, "混合起点"),
                    buffer.ReadSingle(offset + 144, "混合终点")),
                new StudioSequenceBlend(
                    buffer.ReadInt32(offset + 132, "混合轴类型"),
                    buffer.ReadSingle(offset + 140, "混合起点"),
                    buffer.ReadSingle(offset + 148, "混合终点")),
            };

            if (sequence.FrameCount < 0 || sequence.BlendCount < 0)
            {
                throw new MdlFormatException(
                    $"序列 {i} 的帧数或混合数量为负：{sequence.FrameCount} / {sequence.BlendCount}。");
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
        buffer.EnsureArray(offset, count, SequenceEventSize, $"序列 {sequenceIndex} 事件");

        var events = new StudioSequenceEvent[count];

        for (int i = 0; i < events.Length; i++)
        {
            int eventOffset = offset + i * SequenceEventSize;

            events[i] = new StudioSequenceEvent
            {
                Frame = buffer.ReadInt32(eventOffset, "事件帧"),
                Event = buffer.ReadInt32(eventOffset + 4, "事件编号"),
                Type = buffer.ReadInt32(eventOffset + 8, "事件类型"),
                Options = buffer.ReadName(eventOffset + 12, EventOptionsBytes, "事件参数"),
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
        buffer.EnsureArray(offset, count, SequencePivotSize, $"序列 {sequenceIndex} 轴心");

        var pivots = new StudioSequencePivot[count];

        for (int i = 0; i < pivots.Length; i++)
        {
            int pivotOffset = offset + i * SequencePivotSize;

            pivots[i] = new StudioSequencePivot
            {
                Origin = buffer.ReadVector3(pivotOffset, "轴心位置"),
                Start = buffer.ReadInt32(pivotOffset + 12, "轴心起始帧"),
                End = buffer.ReadInt32(pivotOffset + 16, "轴心结束帧"),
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
                    "模型没有序列组，动画不可用。",
                    buffer.SourcePath));
                warnedMissingGroups = true;
            }

            return;
        }

        if (sequence.SequenceGroup < 0 || sequence.SequenceGroup >= groups.Count)
        {
            throw new MdlFormatException(
                $"序列 {sequenceIndex} 的序列组序号 {sequence.SequenceGroup} 超出范围 0–{groups.Count - 1}。");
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
                $"序列 {sequenceIndex} 的动画表越界：偏移 {tableOffset}，长度 {tableSize}，"
                + $"组数据 {group.Data.Length} 字节（{group.FilePath}）。");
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

        if (header.NumTextures > 0 && header.TextureIndex == 0)
        {
            string directory = Path.GetDirectoryName(fullPath) ?? ".";
            string fileName = Path.GetFileNameWithoutExtension(fullPath) + "T" + Path.GetExtension(fullPath);
            string? texturePath = FindResource(directory, fileName);

            if (texturePath is null)
            {
                diagnostics.Add(new LoadDiagnostic(
                    DiagnosticSeverity.Warning,
                    $"外部纹理文件 {fileName} 不存在，纹理不可用。",
                    fullPath));
                return (Array.Empty<StudioTexture>(), Array.Empty<StudioSkinFamily>());
            }

            try
            {
                byte[] bytes = File.ReadAllBytes(texturePath);
                var buffer = new MdlBuffer(bytes, texturePath);
                StudioHeader externalHeader = ReadHeader(buffer, requireName: false);

                if (externalHeader.NumTextures == 0)
                {
                    throw new MdlFormatException("纹理文件不包含纹理。");
                }

                textureBuffer = buffer;
                textureHeader = externalHeader;
                isExternal = true;
            }
            catch (MdlFormatException ex)
            {
                diagnostics.Add(new LoadDiagnostic(
                    DiagnosticSeverity.Warning,
                    $"外部纹理文件无法使用：{ex.Message}",
                    texturePath));
                return (Array.Empty<StudioTexture>(), Array.Empty<StudioSkinFamily>());
            }
            catch (IOException ex)
            {
                diagnostics.Add(new LoadDiagnostic(
                    DiagnosticSeverity.Warning,
                    $"外部纹理文件无法读取：{ex.Message}",
                    texturePath));
                return (Array.Empty<StudioTexture>(), Array.Empty<StudioSkinFamily>());
            }
        }

        var textures = new List<StudioTexture>(Math.Max(textureHeader.NumTextures, 0));

        if (textureHeader.NumTextures > 0 && textureHeader.TextureIndex != 0)
        {
            textureBuffer.EnsureArray(textureHeader.TextureIndex, textureHeader.NumTextures, TextureSize, "纹理表");

            for (int i = 0; i < textureHeader.NumTextures; i++)
            {
                int offset = textureHeader.TextureIndex + i * TextureSize;

                var texture = new StudioTexture
                {
                    Index = i,
                    Name = textureBuffer.ReadName(offset, TextureNameBytes, "纹理名称"),
                    Flags = (StudioTextureFlags)textureBuffer.ReadInt32(offset + 64, "纹理标志"),
                    Width = textureBuffer.ReadInt32(offset + 68, "纹理宽度"),
                    Height = textureBuffer.ReadInt32(offset + 72, "纹理高度"),
                    IsExternal = isExternal,
                };

                if (texture.Width <= 0 || texture.Height <= 0)
                {
                    diagnostics.Add(new LoadDiagnostic(
                        DiagnosticSeverity.Warning,
                        $"纹理 {i}（{texture.Name}）尺寸无效：{texture.Width}x{texture.Height}。",
                        textureBuffer.SourcePath));
                    texture.Palette = new byte[PaletteSize];
                    textures.Add(texture);
                    continue;
                }

                long pixelCount = (long)texture.Width * texture.Height;
                if (pixelCount > int.MaxValue)
                {
                    throw new MdlFormatException($"纹理 {i} 尺寸过大：{texture.Width}x{texture.Height}。");
                }

                int dataOffset = textureBuffer.ReadInt32(offset + 76, "纹理数据偏移");
                textureBuffer.EnsureRange(dataOffset, pixelCount + PaletteSize, $"纹理 {i} 数据");

                texture.Pixels = textureBuffer.Memory(dataOffset, (int)pixelCount, $"纹理 {i} 像素");
                texture.Palette = textureBuffer.Memory(
                    dataOffset + (int)pixelCount, PaletteSize, $"纹理 {i} 调色板");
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
            throw new MdlFormatException($"皮肤族数据过大：{header.NumSkinFamilies} x {header.NumSkinRefs}。");
        }

        buffer.EnsureRange(header.SkinIndex, totalRefs * sizeof(short), "皮肤表");

        var families = new StudioSkinFamily[header.NumSkinFamilies];

        for (int i = 0; i < families.Length; i++)
        {
            var indices = new int[header.NumSkinRefs];

            for (int r = 0; r < indices.Length; r++)
            {
                int offset = header.SkinIndex + (i * header.NumSkinRefs + r) * sizeof(short);
                indices[r] = buffer.ReadInt16(offset, "皮肤引用");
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
        buffer.EnsureArray(header.BodyPartIndex, header.NumBodyParts, BodyPartSize, "身体部件");

        var bodyParts = new StudioBodyPart[header.NumBodyParts];
        int subModelIndex = 0;

        for (int i = 0; i < bodyParts.Length; i++)
        {
            int offset = header.BodyPartIndex + i * BodyPartSize;

            var bodyPart = new StudioBodyPart
            {
                Index = i,
                Name = buffer.ReadName(offset, ModelNameBytes, "身体部件名称"),
                Base = buffer.ReadInt32(offset + 64, "身体部件基址"),
            };

            int modelCount = buffer.ReadInt32(offset + 68, "子模型数量");
            int modelIndex = buffer.ReadInt32(offset + 72, "子模型偏移");

            buffer.EnsureArray(modelIndex, modelCount, SubModelSize, $"身体部件 {i} 子模型");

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
        int type = buffer.ReadInt32(offset + 64, "子模型类型");
        float boundingRadius = buffer.ReadSingle(offset + 68, "子模型包围半径");
        int meshCount = buffer.ReadInt32(offset + 72, "网格数量");
        int meshIndex = buffer.ReadInt32(offset + 76, "网格偏移");
        int vertexCount = buffer.ReadInt32(offset + 80, "顶点数量");
        int vertexInfoIndex = buffer.ReadInt32(offset + 84, "顶点骨骼信息偏移");
        int vertexIndex = buffer.ReadInt32(offset + 88, "顶点偏移");
        int normalCount = buffer.ReadInt32(offset + 92, "法线数量");
        int normalInfoIndex = buffer.ReadInt32(offset + 96, "法线骨骼信息偏移");
        int normalIndex = buffer.ReadInt32(offset + 100, "法线偏移");

        return new StudioSubModel
        {
            Index = index,
            Name = buffer.ReadName(offset, ModelNameBytes, "子模型名称"),
            Type = type,
            BoundingRadius = boundingRadius,
            Meshes = ReadMeshes(buffer, meshIndex, meshCount, vertexCount, normalCount, index),
            Vertices = ReadVertices(buffer, vertexIndex, vertexInfoIndex, vertexCount, bones, index, "顶点"),
            Normals = ReadVertices(buffer, normalIndex, normalInfoIndex, normalCount, bones, index, "法线"),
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
        buffer.EnsureArray(meshIndex, meshCount, MeshSize, $"子模型 {subModelIndex} 网格");

        var meshes = new StudioMesh[meshCount];

        for (int i = 0; i < meshes.Length; i++)
        {
            int offset = meshIndex + i * MeshSize;

            meshes[i] = new StudioMesh
            {
                Index = i,
                TriangleCount = buffer.ReadInt32(offset, "三角形数量"),
                NormalCount = buffer.ReadInt32(offset + 12, "网格法线数量"),
                SkinRef = buffer.ReadInt32(offset + 8, "皮肤引用"),
                TriangleCommands = ReadTriangleCommands(
                    buffer,
                    buffer.ReadInt32(offset + 4, "三角形命令偏移"),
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
        string what = $"子模型 {subModelIndex} 网格 {meshIndex} 三角形命令";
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
                        $"{what} 的顶点索引 {vertexIndex} 超出范围 0–{vertexCount - 1}。");
                }

                if ((uint)(ushort)normalIndex >= (uint)normalCount)
                {
                    throw new MdlFormatException(
                        $"{what} 的法线索引 {normalIndex} 超出范围 0–{normalCount - 1}。");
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
            throw new MdlFormatException($"子模型 {subModelIndex} 的{what}数量为负：{count}。");
        }

        if (count == 0)
        {
            return Array.Empty<StudioVertex>();
        }

        string label = $"子模型 {subModelIndex} {what}";
        buffer.EnsureRange(positionIndex, (long)count * 12, label);
        buffer.EnsureRange(boneInfoIndex, count, label);

        var vertices = new StudioVertex[count];

        for (int i = 0; i < vertices.Length; i++)
        {
            int boneIndex = buffer.ReadByte(boneInfoIndex + i, label);

            if (boneIndex >= bones.Count)
            {
                throw new MdlFormatException(
                    $"{label} {i} 的骨骼序号 {boneIndex} 超出范围 0–{bones.Count - 1}。");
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
        buffer.EnsureArray(header.AttachmentIndex, header.NumAttachments, AttachmentSize, "附件");

        var attachments = new StudioAttachment[header.NumAttachments];

        for (int i = 0; i < attachments.Length; i++)
        {
            int offset = header.AttachmentIndex + i * AttachmentSize;

            var attachment = new StudioAttachment
            {
                Index = i,
                Name = buffer.ReadName(offset, AttachmentNameBytes, "附件名称"),
                Type = buffer.ReadInt32(offset + 32, "附件类型"),
                BoneIndex = buffer.ReadInt32(offset + 36, "附件骨骼"),
                Origin = buffer.ReadVector3(offset + 40, "附件原点"),
                Vectors = new[]
                {
                    buffer.ReadVector3(offset + 52, "附件方向"),
                    buffer.ReadVector3(offset + 64, "附件方向"),
                    buffer.ReadVector3(offset + 76, "附件方向"),
                },
            };

            if (attachment.BoneIndex < 0 || attachment.BoneIndex >= bones.Count)
            {
                throw new MdlFormatException(
                    $"附件 {i} 的骨骼序号 {attachment.BoneIndex} 超出范围。");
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
        buffer.EnsureRange(header.TransitionIndex, (long)count * count, "过渡");

        var transitions = new StudioTransition[count];

        for (int i = 0; i < transitions.Length; i++)
        {
            transitions[i] = new StudioTransition
            {
                Index = i,
                RawData = buffer.Memory(header.TransitionIndex + i * count, count, "过渡行"),
            };
        }

        return transitions;
    }

    /// <summary>在模型所在目录按文件名查找，大小写不敏感，不递归子目录。</summary>
    private static string? FindResource(string directory, string fileName)
    {
        string directPath = Path.Combine(directory, fileName);
        if (File.Exists(directPath))
        {
            return directPath;
        }

        if (!Directory.Exists(directory))
        {
            return null;
        }

        try
        {
            foreach (string candidate in Directory.EnumerateFiles(directory))
            {
                if (string.Equals(Path.GetFileName(candidate), fileName, StringComparison.OrdinalIgnoreCase))
                {
                    return candidate;
                }
            }
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        return null;
    }
}

namespace HalfLifeModelViewer.Core.Mdl;

/// <summary>已加载的模型文档。集合只读，元素属性可修改，供编辑命令使用。</summary>
public sealed class StudioModelDocument
{
    internal StudioModelDocument(
        StudioHeader header,
        IReadOnlyList<StudioBone> bones,
        IReadOnlyList<StudioBoneController> boneControllers,
        IReadOnlyList<StudioHitbox> hitboxes,
        IReadOnlyList<StudioSequence> sequences,
        IReadOnlyList<StudioSequenceGroup> sequenceGroups,
        IReadOnlyList<StudioBodyPart> bodyParts,
        IReadOnlyList<StudioTexture> textures,
        IReadOnlyList<StudioSkinFamily> skinFamilies,
        IReadOnlyList<StudioAttachment> attachments,
        IReadOnlyList<StudioTransition> transitions,
        ReadOnlyMemory<byte> rawData,
        string filePath)
    {
        Header = header;
        Bones = bones;
        BoneControllers = boneControllers;
        Hitboxes = hitboxes;
        Sequences = sequences;
        SequenceGroups = sequenceGroups;
        BodyParts = bodyParts;
        Textures = textures;
        SkinFamilies = skinFamilies;
        Attachments = attachments;
        Transitions = transitions;
        RawData = rawData;
        FilePath = filePath;
    }

    public StudioHeader Header { get; }

    public IReadOnlyList<StudioBone> Bones { get; }

    public IReadOnlyList<StudioBoneController> BoneControllers { get; }

    public IReadOnlyList<StudioHitbox> Hitboxes { get; }

    public IReadOnlyList<StudioSequence> Sequences { get; }

    public IReadOnlyList<StudioSequenceGroup> SequenceGroups { get; }

    public IReadOnlyList<StudioBodyPart> BodyParts { get; }

    public IReadOnlyList<StudioTexture> Textures { get; }

    public IReadOnlyList<StudioSkinFamily> SkinFamilies { get; }

    public IReadOnlyList<StudioAttachment> Attachments { get; }

    public IReadOnlyList<StudioTransition> Transitions { get; }

    /// <summary>主文件原始字节，供原始信息面板使用。</summary>
    public ReadOnlyMemory<byte> RawData { get; }

    public string FilePath { get; }

    public bool IsModified { get; internal set; }

    /// <summary>保存成功后清除修改标记；撤销栈不变，之后的编辑会再次置位。</summary>
    internal void MarkSaved() => IsModified = false;

    public event EventHandler<ModelChangedEventArgs>? Changed;

    internal void RaiseChanged(ModelChangeKind kind)
    {
        IsModified = true;
        Changed?.Invoke(this, new ModelChangedEventArgs(kind));
    }
}

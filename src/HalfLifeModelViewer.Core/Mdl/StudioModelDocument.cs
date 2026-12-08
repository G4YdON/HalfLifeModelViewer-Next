using HalfLifeModelViewer.Core.Editing;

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

        // 整体变换是绝对的：所有结果都从这份加载时的数据重新计算。
        TransformBaseline = ModelGeometrySnapshot.Capture(this);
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

    /// <summary>加载时的可变换数据，供绝对变换反复重算；文档存活期间不变。</summary>
    public ModelGeometrySnapshot TransformBaseline { get; }

    /// <summary>
    /// 当前已应用的绝对变换。由 <see cref="TransformModelCommand"/> 在撤销/重做时同步更新；
    /// 未做过整体变换时为 <see cref="ModelTransform.Identity"/>。
    /// </summary>
    public ModelTransform Transform { get; internal set; } = ModelTransform.Identity;

    public bool IsModified { get; internal set; }

    /// <summary>保存成功后清除修改标记；撤销栈不变，之后的编辑会再次置位。</summary>
    internal void MarkSaved() => IsModified = false;

    public event EventHandler<ModelChangedEventArgs>? Changed;

    internal void RaiseChanged(ModelChangeKind kind, IReadOnlyCollection<int>? affectedTextures = null)
    {
        IsModified = true;
        Changed?.Invoke(this, new ModelChangedEventArgs(kind, affectedTextures));
    }
}

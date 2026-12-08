namespace HalfLifeModelViewer.Core.Mdl;

/// <summary>文档变更分类，用于通知渲染层刷新范围。</summary>
[Flags]
public enum ModelChangeKind
{
    None = 0,
    Geometry = 1,
    Textures = 2,
    Sequences = 4,
    Metadata = 8,

    /// <summary>骨骼控制器的数值或与骨骼轴的连接发生变化，需要重新计算姿态。</summary>
    BoneControllers = 16,

    /// <summary>骨骼名称、静止值或缩放发生变化，需要重新计算姿态。</summary>
    Bones = 32,
}

public sealed class ModelChangedEventArgs : EventArgs
{
    public ModelChangedEventArgs(
        ModelChangeKind kind,
        IReadOnlyCollection<int>? affectedTextures = null)
    {
        Kind = kind;
        AffectedTextures = affectedTextures;
    }

    public ModelChangeKind Kind { get; }

    /// <summary>
    /// 本次变更精确涉及的纹理索引；<see langword="null"/> 表示未指明，
    /// 需要按全部纹理处理（撤销/重做之外的调色板级变化、旧调用方）。
    /// </summary>
    public IReadOnlyCollection<int>? AffectedTextures { get; }

    /// <summary>未指明具体索引时，是否应当重传全部纹理。</summary>
    public bool AffectsAllTextures => AffectedTextures is null;
}

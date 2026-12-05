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
    public ModelChangedEventArgs(ModelChangeKind kind)
    {
        Kind = kind;
    }

    public ModelChangeKind Kind { get; }
}

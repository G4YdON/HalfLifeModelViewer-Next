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
}

public sealed class ModelChangedEventArgs : EventArgs
{
    public ModelChangedEventArgs(ModelChangeKind kind)
    {
        Kind = kind;
    }

    public ModelChangeKind Kind { get; }
}

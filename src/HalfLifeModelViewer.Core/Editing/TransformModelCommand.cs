using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer.Core.Editing;

/// <summary>
/// 把模型设置成一个绝对变换：旋转、缩放与位移都从加载时的基线重新计算，
/// 重复执行同一个目标不会累积。撤销恢复执行前的数据与变换状态。
/// </summary>
public sealed class TransformModelCommand : IModelCommand
{
    private readonly ModelTransform _from;
    private readonly ModelTransform _to;
    private readonly TransformScaleFlags _flags;
    private readonly ModelGeometrySnapshot _before;
    private ModelGeometrySnapshot? _after;

    public TransformModelCommand(
        StudioModelDocument document,
        ModelTransform target,
        TransformScaleFlags flags)
    {
        ArgumentNullException.ThrowIfNull(document);

        _from = document.Transform;
        _to = target;
        _flags = flags;
        _before = ModelGeometrySnapshot.Capture(document);
    }

    public string Title => "Transform Model";

    /// <summary>顶点、骨骼与包围盒都可能变化；渲染层据此重建几何并重算姿态。</summary>
    public ModelChangeKind ChangeKind => ModelChangeKind.Geometry | ModelChangeKind.Bones;

    public void Execute(StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (_after is null)
        {
            ModelTransformer.Apply(document, document.TransformBaseline, _to, _flags);
            _after = ModelGeometrySnapshot.Capture(document);
        }
        else
        {
            _after.Restore(document);
        }

        document.Transform = _to;
    }

    public void Undo(StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        _before.Restore(document);
        document.Transform = _from;
    }
}

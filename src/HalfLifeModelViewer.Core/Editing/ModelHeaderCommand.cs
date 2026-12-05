using System.Numerics;
using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer.Core.Editing;

/// <summary>
/// 模型文件头里可编辑的字段快照：视点、运动包围盒、裁剪盒与模型 flags。
/// 名称、ID/版本、长度与各类结构计数不在此列，保持只读。
/// </summary>
public readonly record struct ModelHeaderState(
    Vector3 EyePosition,
    Vector3 Min,
    Vector3 Max,
    Vector3 ClipMin,
    Vector3 ClipMax,
    StudioModelFlags Flags)
{
    public static ModelHeaderState From(StudioHeader header)
    {
        ArgumentNullException.ThrowIfNull(header);

        return new ModelHeaderState(
            header.EyePosition,
            header.Min,
            header.Max,
            header.ClipMin,
            header.ClipMax,
            header.Flags);
    }
}

/// <summary>
/// 修改模型文件头里的视点、包围盒、裁剪盒与 flags。未知的 flags 位不会被清掉；
/// 保存时由 <see cref="StudioModelWriter"/> 就地改写文件头，不改变文件长度。
/// </summary>
public sealed class SetModelHeaderCommand(ModelHeaderState state) : IModelCommand
{
    private readonly ModelHeaderState _state = state;
    private ModelHeaderState _oldState;

    public string Title => "Change Model Header";

    public ModelChangeKind ChangeKind => ModelChangeKind.Metadata;

    public void Execute(StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        Validate();

        StudioHeader header = document.Header;
        _oldState = ModelHeaderState.From(header);
        Apply(header, _state);
    }

    public void Undo(StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        Apply(document.Header, _oldState);
    }

    private void Validate()
    {
        if (!IsFinite(_state.EyePosition)
            || !IsFinite(_state.Min) || !IsFinite(_state.Max)
            || !IsFinite(_state.ClipMin) || !IsFinite(_state.ClipMax))
        {
            throw new ArgumentOutOfRangeException(nameof(_state), "Header bounds must be finite.");
        }
    }

    private static void Apply(StudioHeader header, ModelHeaderState state)
    {
        header.EyePosition = state.EyePosition;
        header.Min = state.Min;
        header.Max = state.Max;
        header.ClipMin = state.ClipMin;
        header.ClipMax = state.ClipMax;
        header.Flags = state.Flags;
    }

    private static bool IsFinite(Vector3 value)
        => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}

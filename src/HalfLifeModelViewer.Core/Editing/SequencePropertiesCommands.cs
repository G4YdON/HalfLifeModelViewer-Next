using System.Numerics;
using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer.Core.Editing;

/// <summary>
/// 一条序列可编辑属性的快照：名称、帧率、循环标志、Activity、ActivityWeight、线性移动与两条混合轴。
/// 参考项目 Sequences 页可改的字段就是这些（混合范围由 Blend X / Blend Y 滑条对应）。
/// </summary>
public readonly record struct SequenceState(
    string Name,
    float Fps,
    bool IsLooping,
    int Activity,
    int ActivityWeight,
    Vector3 LinearMovement,
    StudioSequenceBlend Blend0,
    StudioSequenceBlend Blend1)
{
    public static SequenceState From(StudioSequence sequence)
    {
        ArgumentNullException.ThrowIfNull(sequence);

        return new SequenceState(
            sequence.Name,
            sequence.Fps,
            (sequence.Flags & StudioSequenceFlags.Looping) != 0,
            sequence.Activity,
            sequence.ActivityWeight,
            sequence.LinearMovement,
            sequence.Blends.ElementAtOrDefault(0),
            sequence.Blends.ElementAtOrDefault(1));
    }
}

/// <summary>
/// 修改一条序列的可编辑属性。执行前把旧值存进命令，撤销时整体恢复；
/// 保存时由 <see cref="StudioModelWriter"/> 就地改写序列表项，不改变文件长度。
/// </summary>
public sealed class SetSequencePropertiesCommand(int sequenceIndex, SequenceState state) : IModelCommand
{
    /// <summary>名称字段 32 字节，留一个结尾零。</summary>
    public const int MaxNameBytes = 31;

    /// <summary>FPS 为零会让时长与播放异常，但旧模型可能本来就有 0，保存时保持原样。</summary>
    public static bool IsValidFps(float fps) => float.IsFinite(fps) && fps >= 0f;

    private readonly int _sequenceIndex = sequenceIndex;
    private readonly SequenceState _state = state;
    private SequenceState _oldState;

    public string Title => "Change Sequence";

    public ModelChangeKind ChangeKind => ModelChangeKind.Sequences;

    public void Execute(StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        Validate(document);

        StudioSequence sequence = Get(document);
        _oldState = SequenceState.From(sequence);
        Apply(sequence, _state);
    }

    public void Undo(StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        Apply(Get(document), _oldState);
    }

    /// <summary>
    /// 名称能否写进 <c>label[32]</c>：Windows-1252 可编码、不超过 31 字节、非空，
    /// 且（改名的前提下）不与其它序列重名。未改名的值直接视为合法，避免旧模型里的
    /// 空名或重名导致其它属性无法保存。
    /// </summary>
    public static bool IsValidName(StudioModelDocument document, int sequenceIndex, string name)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(name);

        if (name.Length > MaxNameBytes || !NameCodec.TryEncode(name, MaxNameBytes, out _))
        {
            return false;
        }

        var sequences = document.Sequences;
        if ((uint)sequenceIndex >= (uint)sequences.Count)
        {
            return false;
        }

        if (string.Equals(name, sequences[sequenceIndex].Name, StringComparison.Ordinal))
        {
            return true;
        }

        if (name.Length == 0)
        {
            return false;
        }

        for (int i = 0; i < sequences.Count; i++)
        {
            if (i != sequenceIndex && string.Equals(sequences[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private void Validate(StudioModelDocument document)
    {
        if ((uint)_sequenceIndex >= (uint)document.Sequences.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(_sequenceIndex));
        }

        if (!IsValidName(document, _sequenceIndex, _state.Name ?? string.Empty))
        {
            throw new ArgumentOutOfRangeException(nameof(_state), _state.Name, "Sequence name is not valid.");
        }

        if (!IsValidFps(_state.Fps))
        {
            throw new ArgumentOutOfRangeException(nameof(_state), _state.Fps, "Sequence FPS must be finite and non-negative.");
        }

        if (!IsFinite(_state.LinearMovement))
        {
            throw new ArgumentOutOfRangeException(nameof(_state), "Sequence linear movement must be finite.");
        }

        if (!IsFinite(_state.Blend0.Start) || !IsFinite(_state.Blend0.End)
            || !IsFinite(_state.Blend1.Start) || !IsFinite(_state.Blend1.End))
        {
            throw new ArgumentOutOfRangeException(nameof(_state), "Sequence blend range must be finite.");
        }
    }

    private static void Apply(StudioSequence sequence, SequenceState state)
    {
        sequence.Name = state.Name ?? string.Empty;
        sequence.Fps = state.Fps;
        sequence.Flags = state.IsLooping
            ? sequence.Flags | StudioSequenceFlags.Looping
            : sequence.Flags & ~StudioSequenceFlags.Looping;
        sequence.Activity = state.Activity;
        sequence.ActivityWeight = state.ActivityWeight;
        sequence.LinearMovement = state.LinearMovement;
        sequence.Blends = [state.Blend0, state.Blend1];
    }

    private static bool IsFinite(float value) => float.IsFinite(value);

    private static bool IsFinite(Vector3 value)
        => IsFinite(value.X) && IsFinite(value.Y) && IsFinite(value.Z);

    private StudioSequence Get(StudioModelDocument document)
    {
        var sequences = document.Sequences;
        return (uint)_sequenceIndex < (uint)sequences.Count
            ? sequences[_sequenceIndex]
            : throw new ArgumentOutOfRangeException(nameof(_sequenceIndex));
    }
}

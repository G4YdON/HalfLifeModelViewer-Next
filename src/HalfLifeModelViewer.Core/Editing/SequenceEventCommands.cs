using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer.Core.Editing;

/// <summary>
/// 序列事件的约束与校验。选项字段是 64 字节、以零结尾的 Windows-1252 字符串，
/// 因此最多 63 个字符（单字节编码，字符数等于字节数）。帧号限定在序列的帧范围内。
/// </summary>
public static class SequenceEventEdit
{
    /// <summary>选项字段 64 字节，留一个结尾零。</summary>
    public const int MaxOptionsBytes = 63;

    /// <summary>选项能否写进事件字段：不含零字符、能用 Windows-1252 表示、不超过 63 字节。</summary>
    public static bool IsValidOptions(string options)
        => options is not null && NameCodec.TryEncode(options, MaxOptionsBytes, out _);

    /// <summary>帧号是否落在序列的 0–FrameCount-1 内；帧数为 0 的序列只允许 0。</summary>
    public static bool IsValidFrame(StudioSequence sequence, int frame)
    {
        ArgumentNullException.ThrowIfNull(sequence);
        return sequence.FrameCount > 0
            ? frame >= 0 && frame < sequence.FrameCount
            : frame == 0;
    }
}

/// <summary>修改一条序列事件的帧号、事件编号与选项；事件类型保持不变。</summary>
public sealed class ChangeSequenceEventCommand(
    int sequenceIndex,
    int eventIndex,
    int frame,
    int eventId,
    string options) : IModelCommand
{
    private int _oldFrame;
    private int _oldEventId;
    private string _oldOptions = string.Empty;

    public string Title => "Change Sequence Event";

    public ModelChangeKind ChangeKind => ModelChangeKind.Sequences;

    public void Execute(StudioModelDocument document)
    {
        StudioSequenceEvent item = Get(document);
        _oldFrame = item.Frame;
        _oldEventId = item.Event;
        _oldOptions = item.Options;

        item.Frame = frame;
        item.Event = eventId;
        item.Options = options;
    }

    public void Undo(StudioModelDocument document)
    {
        StudioSequenceEvent item = Get(document);
        item.Frame = _oldFrame;
        item.Event = _oldEventId;
        item.Options = _oldOptions;
    }

    private StudioSequenceEvent Get(StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        IReadOnlyList<StudioSequenceEvent> events = SequenceCommands.GetSequence(document, sequenceIndex).Events;
        return (uint)eventIndex < (uint)events.Count
            ? events[eventIndex]
            : throw new ArgumentOutOfRangeException(nameof(eventIndex));
    }
}

/// <summary>在序列的事件列表里插入一条事件；新事件按 <paramref name="value"/> 的副本写入。</summary>
public sealed class AddSequenceEventCommand(int sequenceIndex, int eventIndex, StudioSequenceEvent value) : IModelCommand
{
    private readonly StudioSequenceEvent _value = SequenceCommands.Clone(value);
    private IReadOnlyList<StudioSequenceEvent>? _previous;

    public string Title => "Add Sequence Event";

    public ModelChangeKind ChangeKind => ModelChangeKind.Sequences;

    public void Execute(StudioModelDocument document)
    {
        StudioSequence sequence = SequenceCommands.GetSequence(document, sequenceIndex);
        var events = new List<StudioSequenceEvent>(sequence.Events);

        if ((uint)eventIndex > (uint)events.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(eventIndex));
        }

        _previous = sequence.Events;
        events.Insert(eventIndex, SequenceCommands.Clone(_value));
        sequence.Events = events;
    }

    public void Undo(StudioModelDocument document)
    {
        StudioSequence sequence = SequenceCommands.GetSequence(document, sequenceIndex);
        sequence.Events = _previous
            ?? throw new InvalidOperationException("The command has not been executed yet.");
    }
}

/// <summary>删除序列事件列表里的一条事件；撤销时把原列表整体放回。</summary>
public sealed class RemoveSequenceEventCommand(int sequenceIndex, int eventIndex) : IModelCommand
{
    private IReadOnlyList<StudioSequenceEvent>? _previous;

    public string Title => "Remove Sequence Event";

    public ModelChangeKind ChangeKind => ModelChangeKind.Sequences;

    public void Execute(StudioModelDocument document)
    {
        StudioSequence sequence = SequenceCommands.GetSequence(document, sequenceIndex);
        var events = new List<StudioSequenceEvent>(sequence.Events);

        if ((uint)eventIndex >= (uint)events.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(eventIndex));
        }

        _previous = sequence.Events;
        events.RemoveAt(eventIndex);
        sequence.Events = events;
    }

    public void Undo(StudioModelDocument document)
    {
        StudioSequence sequence = SequenceCommands.GetSequence(document, sequenceIndex);
        sequence.Events = _previous
            ?? throw new InvalidOperationException("The command has not been executed yet.");
    }
}

/// <summary>事件命令共用的小工具。</summary>
internal static class SequenceCommands
{
    public static StudioSequence GetSequence(StudioModelDocument document, int sequenceIndex)
    {
        var sequences = document.Sequences;
        return (uint)sequenceIndex < (uint)sequences.Count
            ? sequences[sequenceIndex]
            : throw new ArgumentOutOfRangeException(nameof(sequenceIndex));
    }

    public static StudioSequenceEvent Clone(StudioSequenceEvent value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new StudioSequenceEvent
        {
            Frame = value.Frame,
            Event = value.Event,
            Type = value.Type,
            Options = value.Options,
        };
    }
}

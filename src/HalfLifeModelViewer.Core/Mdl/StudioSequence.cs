using System.Numerics;

namespace HalfLifeModelViewer.Core.Mdl;

public sealed class StudioSequence
{
    public int Index { get; set; }

    public string Name { get; set; } = string.Empty;

    public float Fps { get; set; }

    public StudioSequenceFlags Flags { get; set; }

    public int Activity { get; set; }

    public int ActivityWeight { get; set; }

    /// <summary>序列帧数；有效帧号为 0 到 FrameCount-1。</summary>
    public int FrameCount { get; set; }

    public IReadOnlyList<StudioSequenceEvent> Events { get; set; } = Array.Empty<StudioSequenceEvent>();

    public IReadOnlyList<StudioSequencePivot> Pivots { get; set; } = Array.Empty<StudioSequencePivot>();

    public int MotionType { get; set; }

    public int MotionBone { get; set; }

    public Vector3 LinearMovement { get; set; }

    public Vector3 BoundsMin { get; set; }

    public Vector3 BoundsMax { get; set; }

    public int BlendCount { get; set; }

    /// <summary>相对序列组数据起点的动画表偏移。</summary>
    public int AnimationIndex { get; set; }

    public IReadOnlyList<StudioSequenceBlend> Blends { get; set; } = Array.Empty<StudioSequenceBlend>();

    public int BlendParent { get; set; }

    /// <summary>动画数据所在的序列组；0 表示主文件。</summary>
    public int SequenceGroup { get; set; }

    public int EntryNode { get; set; }

    public int ExitNode { get; set; }

    public int NodeFlags { get; set; }

    public int NextSequence { get; set; }
}

[Flags]
public enum StudioSequenceFlags
{
    None = 0,
    Looping = 0x0001,
}

public sealed class StudioSequenceEvent
{
    public int Frame { get; set; }

    public int Event { get; set; }

    public int Type { get; set; }

    public string Options { get; set; } = string.Empty;
}

public sealed class StudioSequencePivot
{
    public Vector3 Origin { get; set; }

    public int Start { get; set; }

    public int End { get; set; }
}

/// <summary>序列的一条混合轴：控制器的轴类型、起始值与结束值。</summary>
public readonly record struct StudioSequenceBlend(int Type, float Start, float End);

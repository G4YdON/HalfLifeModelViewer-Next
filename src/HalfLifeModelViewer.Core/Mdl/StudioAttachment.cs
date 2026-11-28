using System.Numerics;

namespace HalfLifeModelViewer.Core.Mdl;

public sealed class StudioAttachment
{
    public const int VectorCount = 3;

    public int Index { get; set; }

    public string Name { get; set; } = string.Empty;

    public int Type { get; set; }

    public int BoneIndex { get; set; }

    public StudioBone? Bone { get; set; }

    /// <summary>相对骨骼原点的偏移。</summary>
    public Vector3 Origin { get; set; }

    /// <summary>GoldSrc 未使用，保留原始数据。</summary>
    public IReadOnlyList<Vector3> Vectors { get; set; } = Array.Empty<Vector3>();
}

/// <summary>
/// 动画节点之间的过渡数据。GoldSrc 未定义可用的解释方式，保留原始字节。
/// </summary>
public sealed class StudioTransition
{
    public int Index { get; set; }

    public ReadOnlyMemory<byte> RawData { get; set; }
}

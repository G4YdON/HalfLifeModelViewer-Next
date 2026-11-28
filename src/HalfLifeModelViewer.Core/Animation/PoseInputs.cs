using System.Numerics;

namespace HalfLifeModelViewer.Core.Animation;

/// <summary>一帧骨骼姿态的输入。</summary>
public readonly record struct PoseInputs
{
    /// <summary>序列序号；小于 0 表示骨骼姿态，不应用动画数据。</summary>
    public int SequenceIndex { get; init; }

    /// <summary>序列帧号；整数部分取帧，小数部分用于插值。</summary>
    public float Frame { get; init; }

    /// <summary>第一混合轴，0–255。</summary>
    public byte BlendX { get; init; }

    /// <summary>第二混合轴，0–255。</summary>
    public byte BlendY { get; init; }

    public byte Controller0 { get; init; }

    public byte Controller1 { get; init; }

    public byte Controller2 { get; init; }

    public byte Controller3 { get; init; }

    /// <summary>嘴部控制器，0–64 映射到开合范围。</summary>
    public byte Mouth { get; init; }

    /// <summary>模型空间缩放。为零向量时按 1 处理，避免未设置缩放导致模型塌缩。</summary>
    public Vector3 Scale { get; init; }
}

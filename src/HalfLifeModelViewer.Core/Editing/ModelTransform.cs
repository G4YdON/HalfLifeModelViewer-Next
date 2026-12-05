using System.Numerics;

namespace HalfLifeModelViewer.Core.Editing;

/// <summary>
/// 缩放要作用的模型数据。与参考项目的 ScaleFlags 一一对应；
/// 未勾选的部分保持加载时的值。
/// </summary>
[Flags]
public enum TransformScaleFlags
{
    None = 0,

    Meshes = 1 << 0,

    Hitboxes = 1 << 1,

    SequenceBounds = 1 << 2,

    Bones = 1 << 3,

    EyePosition = 1 << 4,

    Attachments = 1 << 5,

    All = Meshes | Hitboxes | SequenceBounds | Bones | EyePosition | Attachments,
}

/// <summary>
/// 模型当前的绝对变换：相对加载时的模型数据，而不是在上一次结果上继续累加。
/// 旋转角度用度表示，绕所有根骨骼的平均中心；<see cref="Scale"/> 为 1 表示原始大小；
/// <see cref="Offset"/> 为模型空间位移。
/// </summary>
public readonly record struct ModelTransform
{
    public ModelTransform(Vector3 rotationDegrees, float scale, Vector3 offset)
    {
        RotationDegrees = rotationDegrees;
        Scale = scale;
        Offset = offset;
    }

    public Vector3 RotationDegrees { get; init; }

    public float Scale { get; init; }

    public Vector3 Offset { get; init; }

    public static ModelTransform Identity => new(Vector3.Zero, 1f, Vector3.Zero);

    public bool IsIdentity
        => RotationDegrees == Vector3.Zero
            && Scale == 1f
            && Offset == Vector3.Zero;

    public bool HasRotation => RotationDegrees != Vector3.Zero;

    public bool HasScale => Scale != 1f;

    public bool HasOffset => Offset != Vector3.Zero;
}

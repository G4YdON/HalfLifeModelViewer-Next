using System.Numerics;

namespace HalfLifeModelViewer.Core.Mdl;
/// <summary>骨骼。6 条轴依次为 X、Y、Z、XR、YR、ZR。</summary>
public sealed class StudioBone
{
    public const int AxisCount = 6;

    public int Index { get; set; }

    public string Name { get; set; } = string.Empty;

    public int ParentIndex { get; set; } = -1;

    public StudioBone? Parent { get; set; }

    public int Flags { get; set; }

    /// <summary>每条轴对应的骨骼控制器；<see langword="null"/> 表示该轴无控制器。</summary>
    public StudioBoneController?[] Controllers { get; } = new StudioBoneController?[AxisCount];

    /// <summary>静止姿态下的轴值：位移为模型单位，旋转为角度。</summary>
    public float[] Values { get; } = new float[AxisCount];

    /// <summary>动画轴的缩放系数。</summary>
    public float[] Scales { get; } = new float[AxisCount];
}

public sealed class StudioBoneController
{
    public int Index { get; set; }

    /// <summary>控制器驱动的骨骼序号。</summary>
    public int BoneIndex { get; set; } = -1;

    /// <summary>轴类型，取位标志 <see cref="StudioMotionFlags"/> 中的 X、Y、Z、XR、YR、ZR。</summary>
    public int Type { get; set; }

    public float Start { get; set; }

    public float End { get; set; }

    public int Rest { get; set; }

    /// <summary>用户控制器序号 0–3；4 表示嘴部。</summary>
    public int UserIndex { get; set; }
}

/// <summary>动画与控制器的轴位标志。</summary>
[Flags]
public enum StudioMotionFlags
{
    None = 0,
    X = 0x0001,
    Y = 0x0002,
    Z = 0x0004,
    XRotation = 0x0008,
    YRotation = 0x0010,
    ZRotation = 0x0020,
    LX = 0x0040,
    LY = 0x0080,
    LZ = 0x0100,
    AX = 0x0200,
    AY = 0x0400,
    AZ = 0x0800,
    AXRotation = 0x1000,
    AYRotation = 0x2000,
    AZRotation = 0x4000,
    Types = 0x7FFF,
    Loop = 0x8000,
}

public sealed class StudioHitbox
{
    public int Index { get; set; }

    public int BoneIndex { get; set; }

    public StudioBone? Bone { get; set; }

    public int Group { get; set; }

    public Vector3 Min { get; set; }

    public Vector3 Max { get; set; }
}

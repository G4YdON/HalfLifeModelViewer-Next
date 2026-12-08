using System.Numerics;

namespace HalfLifeModelViewer.Core.Mdl;

/// <summary>
/// 播放序列时模型整体应施加的平移。
/// GoldSrc 把动画原点放在身体中心，渲染时需要按序列包围盒把脚底抬回 <c>Z=0</c>。
/// </summary>
public static class GroundOffset
{
    /// <summary>
    /// 序列动画的离地偏移：<c>(0, 0, -BoundsMin.Z)</c>。
    /// 对 Y 轴与 X 轴不做修正——GoldSrc 的“地面”就是 Z=0 平面。
    /// </summary>
    public static Vector3 ForSequence(StudioSequence? sequence)
        => sequence is null
            ? Vector3.Zero
            : new Vector3(0f, 0f, -sequence.BoundsMin.Z);
}

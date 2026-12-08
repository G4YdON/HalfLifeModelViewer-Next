using System.Globalization;
using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer.Core.Presentation;

/// <summary>
/// GoldSrc QC 文本与轴名格式化。输出必须是文化无关的定点数（小数点永远是 <c>.</c>），
/// 这样用户把面板里的串直接粘进 <c>.qc</c> 就能编译。
/// </summary>
public static class ModelQcFormat
{
    /// <summary>GoldSrc 索引式写法：<c>$attachment 索引 "骨骼名" x y z</c>。</summary>
    public static string Attachment(StudioAttachment attachment)
    {
        ArgumentNullException.ThrowIfNull(attachment);

        string bone = attachment.Bone?.Name
            ?? attachment.BoneIndex.ToString(CultureInfo.InvariantCulture);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"$attachment {attachment.Index} \"{bone}\""
                + $" {attachment.Origin.X:0.000000} {attachment.Origin.Y:0.000000} {attachment.Origin.Z:0.000000}");
    }

    /// <summary>GoldSrc 写法：<c>$hitbox 组号 "骨骼名" 最小点 最大点</c>。</summary>
    public static string Hitbox(StudioHitbox hitbox)
    {
        ArgumentNullException.ThrowIfNull(hitbox);

        string bone = hitbox.Bone?.Name
            ?? hitbox.BoneIndex.ToString(CultureInfo.InvariantCulture);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"$hitbox {hitbox.Group} \"{bone}\""
                + $" {hitbox.Min.X:0.000000} {hitbox.Min.Y:0.000000} {hitbox.Min.Z:0.000000}"
                + $" {hitbox.Max.X:0.000000} {hitbox.Max.Y:0.000000} {hitbox.Max.Z:0.000000}");
    }

    /// <summary>
    /// GoldSrc 写法：<c>$controller 序号 "骨骼名" 轴 起点 终点</c>。
    /// 序号 4 及以上写作 <c>mouth</c>；没有连接骨骼时只写 <c>$controller 序号</c>。
    /// </summary>
    public static string BoneController(StudioBoneController controller, StudioBone? bone)
    {
        ArgumentNullException.ThrowIfNull(controller);

        string id = controller.UserIndex >= 4
            ? "mouth"
            : controller.UserIndex.ToString(CultureInfo.InvariantCulture);

        string command = $"$controller {id}";
        if (bone is null)
        {
            return command;
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{command} \"{bone.Name}\" {AxisCode(controller.Type)}"
                + $" {controller.Start:0.######} {controller.End:0.######}");
    }

    /// <summary>控制器的单轴标志转成 QC 轴名；多轴组合等异常值原样输出数字。</summary>
    public static string AxisCode(int type) => type switch
    {
        (int)StudioMotionFlags.X => "X",
        (int)StudioMotionFlags.Y => "Y",
        (int)StudioMotionFlags.Z => "Z",
        (int)StudioMotionFlags.XRotation => "XR",
        (int)StudioMotionFlags.YRotation => "YR",
        (int)StudioMotionFlags.ZRotation => "ZR",
        _ => type.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>把 <see cref="StudioMotionFlags"/> 的轴位展开为 X / Y / Z / XR / YR / ZR。</summary>
    public static string MotionAxes(int type)
    {
        var flags = (StudioMotionFlags)type;
        var axes = new List<string>(6);
        if (flags.HasFlag(StudioMotionFlags.X)) axes.Add("X");
        if (flags.HasFlag(StudioMotionFlags.Y)) axes.Add("Y");
        if (flags.HasFlag(StudioMotionFlags.Z)) axes.Add("Z");
        if (flags.HasFlag(StudioMotionFlags.XRotation)) axes.Add("XR");
        if (flags.HasFlag(StudioMotionFlags.YRotation)) axes.Add("YR");
        if (flags.HasFlag(StudioMotionFlags.ZRotation)) axes.Add("ZR");
        return axes.Count == 0
            ? type.ToString(CultureInfo.InvariantCulture)
            : string.Join(" / ", axes);
    }
}

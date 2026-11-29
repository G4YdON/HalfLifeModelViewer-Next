using System.Globalization;
using System.IO;
using System.Numerics;
using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>信息面板的纯格式化函数，便于单独测试。</summary>
internal static class InspectorFormat
{
    public static string Vector(Vector3 v) => string.Create(
        CultureInfo.InvariantCulture, $"{v.X:0.###}, {v.Y:0.###}, {v.Z:0.###}");

    public static string Vector4(Vector4 v) => string.Create(
        CultureInfo.InvariantCulture, $"{v.X:0.###}, {v.Y:0.###}, {v.Z:0.###}, {v.W:0.###}");

    public static string Color(Vector4 v) => string.Create(
        CultureInfo.InvariantCulture, $"#{ToByte(v.X):X2}{ToByte(v.Y):X2}{ToByte(v.Z):X2}");

    public static string Color(Vector3 v) => string.Create(
        CultureInfo.InvariantCulture, $"#{ToByte(v.X):X2}{ToByte(v.Y):X2}{ToByte(v.Z):X2}");

    public static string Duration(int frameCount, float fps) =>
        fps > 0f ? $"{frameCount / fps:0.###} 秒" : "—";

    public static string AttachmentQc(StudioAttachment a)
    {
        string bone = a.Bone?.Name ?? a.BoneIndex.ToString(CultureInfo.InvariantCulture);
        return $"attachment {a.Name} {bone} {Vector(a.Origin)}";
    }

    public static string HitboxQc(StudioHitbox h)
    {
        string bone = h.Bone?.Name ?? h.BoneIndex.ToString(CultureInfo.InvariantCulture);
        return $"hitbox {bone} {h.Group} {Vector(h.Min)} {Vector(h.Max)}";
    }

    /// <summary>把 StudioMotionFlags 的轴位展开为 X / Y / Z / XR / YR / ZR。</summary>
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
        return axes.Count == 0 ? type.ToString(CultureInfo.InvariantCulture) : string.Join(" / ", axes);
    }

    public static string ModelFlags(StudioModelFlags flags)
    {
        var names = new List<string>();
        if (flags.HasFlag(StudioModelFlags.Rocket)) names.Add("火箭尾迹");
        if (flags.HasFlag(StudioModelFlags.Grenade)) names.Add("手雷烟雾");
        if (flags.HasFlag(StudioModelFlags.Gib)) names.Add("碎尸血液");
        if (flags.HasFlag(StudioModelFlags.Rotate)) names.Add("旋转模型");
        if (flags.HasFlag(StudioModelFlags.Tracer)) names.Add("绿色尾迹");
        if (flags.HasFlag(StudioModelFlags.ZombieGib)) names.Add("僵尸血液");
        if (flags.HasFlag(StudioModelFlags.Tracer2)) names.Add("橙色尾迹");
        if (flags.HasFlag(StudioModelFlags.Tracer3)) names.Add("紫色尾迹");
        if (flags.HasFlag(StudioModelFlags.NoShadeLight)) names.Add("无光照着色");
        if (flags.HasFlag(StudioModelFlags.HitboxCollisions)) names.Add("碰撞盒碰撞");
        if (flags.HasFlag(StudioModelFlags.ForceSkyLight)) names.Add("强制天光");
        return names.Count == 0 ? "无" : string.Join("、", names);
    }

    public static string TextureFlags(StudioTextureFlags flags)
    {
        var names = new List<string>();
        if (flags.HasFlag(StudioTextureFlags.FlatShade)) names.Add("平面着色");
        if (flags.HasFlag(StudioTextureFlags.Chrome)) names.Add("铬金属");
        if (flags.HasFlag(StudioTextureFlags.FullBright)) names.Add("全亮");
        if (flags.HasFlag(StudioTextureFlags.Mipmaps)) names.Add("Mipmap");
        if (flags.HasFlag(StudioTextureFlags.Alpha)) names.Add("透明");
        if (flags.HasFlag(StudioTextureFlags.Additive)) names.Add("叠加");
        if (flags.HasFlag(StudioTextureFlags.Masked)) names.Add("遮罩");
        return names.Count == 0 ? "无" : string.Join("、", names);
    }

    public static string FileSize(string path)
    {
        try
        {
            long bytes = new FileInfo(path).Length;
            return bytes < 1024
                ? $"{bytes} B"
                : bytes < 1024 * 1024
                    ? $"{bytes / 1024.0:0.#} KB"
                    : $"{bytes / (1024.0 * 1024.0):0.##} MB";
        }
        catch (Exception)
        {
            return "—";
        }
    }

    private static int ToByte(float component) =>
        (int)Math.Round(Math.Clamp(component, 0f, 1f) * 255f);
}

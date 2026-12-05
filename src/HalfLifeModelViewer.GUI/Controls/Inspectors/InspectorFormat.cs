using HalfLifeModelViewer.GUI.Services;
using System.Globalization;
using System.IO;
using System.Numerics;
using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer.GUI.Controls.Inspectors;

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
        fps > 0f
            ? Strings.Format("Inspector_DurationSeconds", (frameCount / fps).ToString("0.###", CultureInfo.InvariantCulture))
            : "—";

    /// <summary>GoldSrc 索引式写法：$attachment 索引 "骨骼名" x y z。</summary>
    public static string AttachmentQc(StudioAttachment a)
    {
        string bone = a.Bone?.Name ?? a.BoneIndex.ToString(CultureInfo.InvariantCulture);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"$attachment {a.Index} \"{bone}\" {a.Origin.X:0.000000} {a.Origin.Y:0.000000} {a.Origin.Z:0.000000}");
    }

    /// <summary>
    /// GoldSrc 写法：<c>$controller 序号 "骨骼名" 轴 起点 终点</c>。序号 4 及以上写作 <c>mouth</c>；
    /// 控制器没有连接到骨骼时只写 <c>$controller 序号</c>，与参考项目的 QC 数据页一致。
    /// </summary>
    public static string BoneControllerQc(StudioBoneController controller, StudioBone? bone)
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
            $"{command} \"{bone.Name}\" {AxisCode(controller.Type)} {controller.Start:0.######} {controller.End:0.######}");
    }

    /// <summary>控制器的单轴标志转成 QC 轴名；多轴组合等异常值原样输出数字。</summary>
    private static string AxisCode(int type) => type switch
    {
        (int)StudioMotionFlags.X => "X",
        (int)StudioMotionFlags.Y => "Y",
        (int)StudioMotionFlags.Z => "Z",
        (int)StudioMotionFlags.XRotation => "XR",
        (int)StudioMotionFlags.YRotation => "YR",
        (int)StudioMotionFlags.ZRotation => "ZR",
        _ => type.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>GoldSrc 写法：$hitbox 组号 "骨骼名" 最小点 最大点。</summary>
    public static string HitboxQc(StudioHitbox h)
    {
        string bone = h.Bone?.Name ?? h.BoneIndex.ToString(CultureInfo.InvariantCulture);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"$hitbox {h.Group} \"{bone}\" {h.Min.X:0.000000} {h.Min.Y:0.000000} {h.Min.Z:0.000000}"
                + $" {h.Max.X:0.000000} {h.Max.Y:0.000000} {h.Max.Z:0.000000}");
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
        if (flags.HasFlag(StudioModelFlags.Rocket)) names.Add(Strings.Get("Flag_Rocket"));
        if (flags.HasFlag(StudioModelFlags.Grenade)) names.Add(Strings.Get("Flag_Grenade"));
        if (flags.HasFlag(StudioModelFlags.Gib)) names.Add(Strings.Get("Flag_Gib"));
        if (flags.HasFlag(StudioModelFlags.Rotate)) names.Add(Strings.Get("Flag_Rotate"));
        if (flags.HasFlag(StudioModelFlags.Tracer)) names.Add(Strings.Get("Flag_Tracer"));
        if (flags.HasFlag(StudioModelFlags.ZombieGib)) names.Add(Strings.Get("Flag_ZombieGib"));
        if (flags.HasFlag(StudioModelFlags.Tracer2)) names.Add(Strings.Get("Flag_Tracer2"));
        if (flags.HasFlag(StudioModelFlags.Tracer3)) names.Add(Strings.Get("Flag_Tracer3"));
        if (flags.HasFlag(StudioModelFlags.NoShadeLight)) names.Add(Strings.Get("Flag_NoShadeLight"));
        if (flags.HasFlag(StudioModelFlags.HitboxCollisions)) names.Add(Strings.Get("Flag_HitboxCollisions"));
        if (flags.HasFlag(StudioModelFlags.ForceSkyLight)) names.Add(Strings.Get("Flag_ForceSkylight"));
        return names.Count == 0 ? Strings.Get("Common_None") : string.Join(Strings.Get("Common_ListSeparator"), names);
    }

    public static string TextureFlags(StudioTextureFlags flags)
    {
        // 名称与 Textures 页的复选框一致。
        var names = new List<string>();
        if (flags.HasFlag(StudioTextureFlags.FlatShade)) names.Add(Strings.Get("TextureFlag_FlatShade"));
        if (flags.HasFlag(StudioTextureFlags.Chrome)) names.Add(Strings.Get("TextureFlag_Chrome"));
        if (flags.HasFlag(StudioTextureFlags.FullBright)) names.Add(Strings.Get("TextureFlag_Fullbright"));
        if (flags.HasFlag(StudioTextureFlags.Mipmaps)) names.Add(Strings.Get("TextureFlag_Mipmaps"));
        if (flags.HasFlag(StudioTextureFlags.Alpha)) names.Add(Strings.Get("TextureFlag_Alpha"));
        if (flags.HasFlag(StudioTextureFlags.Additive)) names.Add(Strings.Get("TextureFlag_Additive"));
        if (flags.HasFlag(StudioTextureFlags.Masked)) names.Add(Strings.Get("TextureFlag_Transparent"));
        return names.Count == 0 ? Strings.Get("Common_None") : string.Join(Strings.Get("Common_ListSeparator"), names);
    }

    /// <summary>GoldSrc 的 Hitgroup 约定；0–7 有固定含义，其它值视为自定义分组。</summary>
    public static string HitgroupName(int group) => group switch
    {
        0 => Strings.Get("Hitgroup_Generic"),
        1 => Strings.Get("Hitgroup_Head"),
        2 => Strings.Get("Hitgroup_Chest"),
        3 => Strings.Get("Hitgroup_Stomach"),
        4 => Strings.Get("Hitgroup_LeftArm"),
        5 => Strings.Get("Hitgroup_RightArm"),
        6 => Strings.Get("Hitgroup_LeftLeg"),
        7 => Strings.Get("Hitgroup_RightLeg"),
        _ => Strings.Get("Hitgroup_Custom"),
    };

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

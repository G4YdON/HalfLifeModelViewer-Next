using System.Globalization;

namespace HalfLifeModelViewer.Core.Mdl;

/// <summary>
/// GoldSrc 活动类型（Activity）的内置名称表。数值与 <c>mstudio.h</c> 的 <c>ACT_</c> 枚举一致：
/// 0 表示 None，之后按声明顺序从 1 开始。用于 Activity 下拉框显示常用名称；
/// 表外的值按 <c>ACT_数字</c> 读写，与参考项目一致。
/// </summary>
public static class ActivityCatalog
{
    private static readonly string[] Names =
    [
        "ACT_IDLE",
        "ACT_GUARD",
        "ACT_WALK",
        "ACT_RUN",
        "ACT_FLY",
        "ACT_SWIM",
        "ACT_HOP",
        "ACT_LEAP",
        "ACT_FALL",
        "ACT_LAND",
        "ACT_STRAFE_LEFT",
        "ACT_STRAFE_RIGHT",
        "ACT_ROLL_LEFT",
        "ACT_ROLL_RIGHT",
        "ACT_TURN_LEFT",
        "ACT_TURN_RIGHT",
        "ACT_CROUCH",
        "ACT_CROUCHIDLE",
        "ACT_STAND",
        "ACT_USE",
        "ACT_SIGNAL1",
        "ACT_SIGNAL2",
        "ACT_SIGNAL3",
        "ACT_TWITCH",
        "ACT_COWER",
        "ACT_SMALL_FLINCH",
        "ACT_BIG_FLINCH",
        "ACT_RANGE_ATTACK1",
        "ACT_RANGE_ATTACK2",
        "ACT_MELEE_ATTACK1",
        "ACT_MELEE_ATTACK2",
        "ACT_RELOAD",
        "ACT_ARM",
        "ACT_DISARM",
        "ACT_EAT",
        "ACT_DIESIMPLE",
        "ACT_DIEBACKWARD",
        "ACT_DIEFORWARD",
        "ACT_DIEVIOLENT",
        "ACT_BARNACLE_HIT",
        "ACT_BARNACLE_PULL",
        "ACT_BARNACLE_CHOMP",
        "ACT_BARNACLE_CHEW",
        "ACT_SLEEP",
        "ACT_INSPECT_FLOOR",
        "ACT_INSPECT_WALL",
        "ACT_IDLE_ANGRY",
        "ACT_WALK_HURT",
        "ACT_RUN_HURT",
        "ACT_HOVER",
        "ACT_GLIDE",
        "ACT_FLY_LEFT",
        "ACT_FLY_RIGHT",
        "ACT_DETECT_SCENT",
        "ACT_SNIFF",
        "ACT_BITE",
        "ACT_THREAT_DISPLAY",
        "ACT_FEAR_DISPLAY",
        "ACT_EXCITED",
        "ACT_SPECIAL_ATTACK1",
        "ACT_SPECIAL_ATTACK2",
        "ACT_COMBAT_IDLE",
        "ACT_WALK_SCARED",
        "ACT_RUN_SCARED",
        "ACT_VICTORY_DANCE",
        "ACT_DIE_HEADSHOT",
        "ACT_DIE_CHESTSHOT",
        "ACT_DIE_GUTSHOT",
        "ACT_DIE_BACKSHOT",
        "ACT_FLINCH_HEAD",
        "ACT_FLINCH_CHEST",
        "ACT_FLINCH_STOMACH",
        "ACT_FLINCH_LEFTARM",
        "ACT_FLINCH_RIGHTARM",
        "ACT_FLINCH_LEFTLEG",
        "ACT_FLINCH_RIGHTLEG",
    ];

    /// <summary>内置活动数（不含 0 号 None）；有效内置值范围是 0 到 <see cref="Count"/>。</summary>
    public static int Count => Names.Length;

    /// <summary>取内置活动的枚举名；值不在表内时返回 false。</summary>
    public static bool TryGetName(int activity, out string name)
    {
        if (activity >= 1 && activity <= Names.Length)
        {
            name = Names[activity - 1];
            return true;
        }

        name = string.Empty;
        return false;
    }

    /// <summary>下拉框显示文本：内置值写成 <c>ACT_NAME (数字)</c>，其余写成 <c>ACT_数字</c>。</summary>
    public static string Format(int activity)
        => activity == 0
            ? "None (0)"
            : TryGetName(activity, out string name)
                ? $"{name} ({activity.ToString(CultureInfo.InvariantCulture)})"
                : $"ACT_{activity.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>
    /// 解析下拉框文本：接受 <c>None (0)</c>、<c>ACT_NAME (数字)</c> 与自定义的 <c>ACT_数字</c>。
    /// </summary>
    public static bool TryParse(string? text, out int activity)
    {
        activity = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        text = text.Trim();

        int open = text.LastIndexOf('(');
        if (open > 0 && text.EndsWith(')')
            && int.TryParse(
                text.AsSpan(open + 1, text.Length - open - 2),
                NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,
                out activity))
        {
            return true;
        }

        return text.StartsWith("ACT_", StringComparison.Ordinal)
            && int.TryParse(
                text.AsSpan(4),
                NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,
                out activity);
    }
}

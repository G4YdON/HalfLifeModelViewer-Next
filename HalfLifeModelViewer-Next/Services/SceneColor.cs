using System.Globalization;
using System.Numerics;

namespace HalfLifeModelViewer_Next.Services;

/// <summary>
/// 背景颜色在“配置里的 #RRGGBB 文本”“渲染层的 0–1 向量”“调色器的 Color”之间转换。
/// 配置文本无效时回退到默认背景色，避免非法值进入渲染层。
/// </summary>
internal static class SceneColor
{
    /// <summary>默认背景色，与 <c>RenderSettings.CreateDefault</c> 的背景一致。</summary>
    public const string DefaultBackgroundHex = "#1C212B";

    /// <summary>把配置里的颜色文本规范化；无效时返回默认值。</summary>
    public static string Normalize(string? hex)
        => TryParse(hex, out int red, out int green, out int blue)
            ? ToHex(red, green, blue)
            : DefaultBackgroundHex;

    /// <summary>配置文本 → 渲染层颜色向量；无效时返回默认背景色。</summary>
    public static Vector4 FromHex(string? hex)
    {
        if (!TryParse(hex, out int red, out int green, out int blue))
        {
            TryParse(DefaultBackgroundHex, out red, out green, out blue);
        }

        return new Vector4(red / 255f, green / 255f, blue / 255f, 1f);
    }

    /// <summary>把 "#RRGGBB" / "RRGGBB" 解析成 0–1 的 RGB；无效时返回 <see langword="false"/>。</summary>
    public static bool TryParseRgb(string? hex, out Vector3 rgb)
    {
        if (!TryParse(hex, out int red, out int green, out int blue))
        {
            rgb = default;
            return false;
        }

        rgb = new Vector3(red / 255f, green / 255f, blue / 255f);
        return true;
    }

    /// <summary>渲染层颜色向量 → 配置文本。</summary>
    public static string ToHex(Vector4 value) => ToHex(ToByte(value.X), ToByte(value.Y), ToByte(value.Z));

    /// <summary>渲染层颜色向量 → 调色器颜色（不透明）。</summary>
    public static Windows.UI.Color ToColor(Vector4 value)
        => Windows.UI.Color.FromArgb(0xFF, ToByte(value.X), ToByte(value.Y), ToByte(value.Z));

    /// <summary>渲染层的 RGB 颜色（如光照颜色）→ 调色器颜色。</summary>
    public static Windows.UI.Color ToColor(Vector3 value) => ToColor(new Vector4(value, 1f));

    /// <summary>调色器颜色 → 渲染层颜色向量（alpha 固定为 1，背景不透明）。</summary>
    public static Vector4 FromColor(Windows.UI.Color color)
        => new(color.R / 255f, color.G / 255f, color.B / 255f, 1f);

    /// <summary>调色器颜色 → 渲染层的 RGB 颜色（如光照颜色）。</summary>
    public static Vector3 FromColorRgb(Windows.UI.Color color)
        => new(color.R / 255f, color.G / 255f, color.B / 255f);

    private static string ToHex(int red, int green, int blue)
        => string.Create(CultureInfo.InvariantCulture, $"#{red:X2}{green:X2}{blue:X2}");

    private static byte ToByte(float component)
        => (byte)Math.Clamp((int)MathF.Round(component * 255f), 0, 255);

    /// <summary>接受 "#RRGGBB" 或 "RRGGBB"，大小写不敏感。</summary>
    private static bool TryParse(string? hex, out int red, out int green, out int blue)
    {
        red = green = blue = 0;
        if (string.IsNullOrWhiteSpace(hex))
        {
            return false;
        }

        string text = hex.Trim();
        if (text.Length == 7 && text[0] == '#')
        {
            text = text[1..];
        }
        else if (text.Length != 6)
        {
            return false;
        }

        return int.TryParse(text[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out red)
            && int.TryParse(text[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out green)
            && int.TryParse(text[4..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out blue);
    }
}

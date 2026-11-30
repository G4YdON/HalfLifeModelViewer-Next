using System.Text;

namespace HalfLifeModelViewer.Core.Mdl;

/// <summary>
/// 定长名称字段的编解码。按 Windows-1252 映射；解码遇到首个零字节停止，
/// 编码拒绝无法用单字节表示的字符，保存时不会写出损坏的名称。
/// </summary>
internal static class NameCodec
{
    public static string Decode(ReadOnlySpan<byte> bytes)
    {
        int length = bytes.IndexOf((byte)0);
        if (length < 0)
        {
            length = bytes.Length;
        }

        var builder = new StringBuilder(length);
        foreach (byte value in bytes[..length])
        {
            builder.Append(Map(value));
        }

        return builder.ToString();
    }

    /// <summary>
    /// 把名称编码成字段字节。含无法表示字符、含零字节或超过 <paramref name="maxBytes"/> 时返回 false。
    /// </summary>
    public static bool TryEncode(string text, int maxBytes, out byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(text);
        bytes = Array.Empty<byte>();

        if (text.Length > maxBytes)
        {
            return false;
        }

        var encoded = new byte[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            if (!TryMap(text[i], out encoded[i]))
            {
                return false;
            }
        }

        bytes = encoded;
        return true;
    }

    private static char Map(byte value)
    {
        if (value < 0x80 || value >= 0xA0)
        {
            return (char)value;
        }

        return value switch
        {
            0x80 => '\u20AC',
            0x82 => '\u201A',
            0x83 => '\u0192',
            0x84 => '\u201E',
            0x85 => '\u2026',
            0x86 => '\u2020',
            0x87 => '\u2021',
            0x88 => '\u02C6',
            0x89 => '\u2030',
            0x8A => '\u0160',
            0x8B => '\u2039',
            0x8C => '\u0152',
            0x8E => '\u017D',
            0x91 => '\u2018',
            0x92 => '\u2019',
            0x93 => '\u201C',
            0x94 => '\u201D',
            0x95 => '\u2022',
            0x96 => '\u2013',
            0x97 => '\u2014',
            0x98 => '\u02DC',
            0x99 => '\u2122',
            0x9A => '\u0161',
            0x9B => '\u203A',
            0x9C => '\u0153',
            0x9E => '\u017E',
            0x9F => '\u0178',
            _ => '\uFFFD',
        };
    }

    private static bool TryMap(char value, out byte encoded)
    {
        // 零字节会提前结束名称字段，不能写入。
        if (value == '\0')
        {
            encoded = 0;
            return false;
        }

        if (value < 0x80 || value is >= '\u00A0' and <= '\u00FF')
        {
            encoded = (byte)value;
            return true;
        }

        switch (value)
        {
            case '\u20AC': encoded = 0x80; return true;
            case '\u201A': encoded = 0x82; return true;
            case '\u0192': encoded = 0x83; return true;
            case '\u201E': encoded = 0x84; return true;
            case '\u2026': encoded = 0x85; return true;
            case '\u2020': encoded = 0x86; return true;
            case '\u2021': encoded = 0x87; return true;
            case '\u02C6': encoded = 0x88; return true;
            case '\u2030': encoded = 0x89; return true;
            case '\u0160': encoded = 0x8A; return true;
            case '\u2039': encoded = 0x8B; return true;
            case '\u0152': encoded = 0x8C; return true;
            case '\u017D': encoded = 0x8E; return true;
            case '\u2018': encoded = 0x91; return true;
            case '\u2019': encoded = 0x92; return true;
            case '\u201C': encoded = 0x93; return true;
            case '\u201D': encoded = 0x94; return true;
            case '\u2022': encoded = 0x95; return true;
            case '\u2013': encoded = 0x96; return true;
            case '\u2014': encoded = 0x97; return true;
            case '\u02DC': encoded = 0x98; return true;
            case '\u2122': encoded = 0x99; return true;
            case '\u0161': encoded = 0x9A; return true;
            case '\u203A': encoded = 0x9B; return true;
            case '\u0153': encoded = 0x9C; return true;
            case '\u017E': encoded = 0x9E; return true;
            case '\u0178': encoded = 0x9F; return true;
            default:
                encoded = 0;
                return false;
        }
    }
}

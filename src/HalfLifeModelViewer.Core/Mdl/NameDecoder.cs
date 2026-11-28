using System.Text;

namespace HalfLifeModelViewer.Core.Mdl;

/// <summary>按 Windows-1252 解码定长名称字段，遇到首个零字节停止。</summary>
internal static class NameDecoder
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
}

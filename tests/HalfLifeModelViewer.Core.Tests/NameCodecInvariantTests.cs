using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

/// <summary>
/// Windows-1252 名称编解码的往返不变量。
/// 这是一条可以**穷举证明**的性质：字节域只有 256 个值，逐个断言即可覆盖全部输入，
/// 例外集合也被显式列出（Windows-1252 里 5 个未定义码位 + 名称终止符 0x00）。
/// </summary>
public sealed class NameCodecInvariantTests
{
    /// <summary>Windows-1252 中未定义、解码为替换字符的码位。</summary>
    private static readonly HashSet<byte> UndefinedBytes = [0x81, 0x8D, 0x8F, 0x90, 0x9D];

    [Fact]
    public void EveryDefinedByte_RoundTripsThroughDecodeThenEncode()
    {
        for (int value = 0; value <= 0xFF; value++)
        {
            byte b = (byte)value;

            // 0x00 是名称字段的终止符；未定义码位解码为 U+FFFD，按设计不可逆。
            if (b == 0x00 || UndefinedBytes.Contains(b))
            {
                continue;
            }

            string decoded = NameCodec.Decode([b]);

            Assert.True(
                NameCodec.TryEncode(decoded, 64, out byte[] encoded),
                $"字节 0x{b:X2} 解码为 U+{(int)decoded[0]:X4} 后无法重新编码");
            Assert.Equal(b, encoded[0]);
        }
    }

    [Fact]
    public void UndefinedBytes_DecodeToReplacementCharacter_AndAreRejectedOnEncode()
    {
        foreach (byte b in UndefinedBytes)
        {
            string decoded = NameCodec.Decode([b]);

            Assert.Equal('\uFFFD', decoded[0]);
            Assert.False(NameCodec.TryEncode(decoded, 64, out _));
        }
    }

    [Fact]
    public void ZeroByte_TerminatesTheNameField()
    {
        Assert.Equal("abc", NameCodec.Decode([(byte)'a', (byte)'b', (byte)'c', 0, (byte)'z']));
        Assert.False(NameCodec.TryEncode("a\0b", 64, out _));
    }

    [Fact]
    public void EncodingRejectsNamesLongerThanTheField()
    {
        Assert.True(NameCodec.TryEncode(new string('a', 63), 63, out _));
        Assert.False(NameCodec.TryEncode(new string('a', 64), 63, out _));
    }

    [Fact]
    public void ArbitraryAsciiStrings_RoundTrip()
    {
        var random = new Random(20261208);
        for (int i = 0; i < 500; i++)
        {
            int length = random.Next(1, 40);
            var chars = new char[length];
            for (int c = 0; c < length; c++)
            {
                chars[c] = (char)random.Next(0x20, 0x7F);
            }

            string text = new(chars);
            Assert.True(NameCodec.TryEncode(text, 63, out byte[] bytes));
            Assert.Equal(text, NameCodec.Decode(bytes));

            // 补齐到定长字段后，仍应在首个零字节处解码回原串。
            var field = new byte[63];
            bytes.CopyTo(field, 0);
            Assert.Equal(text, NameCodec.Decode(field));
        }
    }
}

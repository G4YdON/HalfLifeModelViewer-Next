using System.Buffers.Binary;
using System.Numerics;

namespace HalfLifeModelViewer.Core.Mdl;

/// <summary>带边界检查的文件字节视图。所有读取越界时抛出 <see cref="MdlFormatException"/>。</summary>
internal readonly struct MdlBuffer
{
    private readonly byte[] _data;

    public MdlBuffer(byte[] data, string sourcePath)
    {
        _data = data;
        SourcePath = sourcePath;
    }

    public int Length => _data.Length;

    public byte[] Bytes => _data;

    public string SourcePath { get; }

    public void EnsureRange(int offset, long length, string what)
    {
        if (offset < 0 || length < 0 || (long)offset + length > _data.Length)
        {
            throw new MdlFormatException(
                $"{what} out of range: offset {offset}, length {length}, file has {_data.Length} bytes ({SourcePath}).");
        }
    }

    /// <summary>按数组布局校验：偏移加数量乘元素大小不得超出文件。</summary>
    public void EnsureArray(int offset, int count, int itemSize, string what)
    {
        if (count < 0)
        {
            throw new MdlFormatException($"{what} count is negative: {count} ({SourcePath}).");
        }

        if (count == 0)
        {
            return;
        }

        EnsureRange(offset, (long)count * itemSize, what);
    }

    public ReadOnlySpan<byte> Slice(int offset, int length, string what)
    {
        EnsureRange(offset, length, what);
        return _data.AsSpan(offset, length);
    }

    public ReadOnlyMemory<byte> Memory(int offset, int length, string what)
    {
        EnsureRange(offset, length, what);
        return _data.AsMemory(offset, length);
    }

    public int ReadInt32(int offset, string what)
    {
        EnsureRange(offset, sizeof(int), what);
        return BinaryPrimitives.ReadInt32LittleEndian(_data.AsSpan(offset));
    }

    public short ReadInt16(int offset, string what)
    {
        EnsureRange(offset, sizeof(short), what);
        return BinaryPrimitives.ReadInt16LittleEndian(_data.AsSpan(offset));
    }

    public byte ReadByte(int offset, string what)
    {
        EnsureRange(offset, 1, what);
        return _data[offset];
    }

    public float ReadSingle(int offset, string what)
    {
        return BitConverter.Int32BitsToSingle(ReadInt32(offset, what));
    }

    public Vector3 ReadVector3(int offset, string what)
    {
        return new Vector3(
            ReadSingle(offset, what),
            ReadSingle(offset + 4, what),
            ReadSingle(offset + 8, what));
    }

    public string ReadName(int offset, int maxBytes, string what)
    {
        return NameDecoder.Decode(Slice(offset, maxBytes, what));
    }
}

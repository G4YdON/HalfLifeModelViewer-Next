using System.Buffers.Binary;

namespace HalfLifeModelViewer.Core.Textures;

/// <summary>
/// 读写 8 位索引色 BMP（BI_RGB，256 色调色板）。与 GoldSrc 纹理的存储形式一一对应：
/// 调色板按 BGR0 存放、像素行按 4 字节对齐、默认自下而上。
/// </summary>
public static class BmpFile
{
    private const int FileHeaderSize = 14;
    private const int InfoHeaderSize = 40;
    private const int PaletteBytes = 256 * 4;
    private const int BitsPerPixel = 8;
    private const ushort Signature = 0x4D42; // "BM"

    /// <summary>读取 8 位索引色 BMP。文件不存在、格式不符或数据被截断时抛出异常。</summary>
    public static IndexedBitmap Load(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return Load(File.ReadAllBytes(path));
    }

    /// <summary>从字节读取 8 位索引色 BMP。</summary>
    public static IndexedBitmap Load(ReadOnlySpan<byte> data)
    {
        if (data.Length < FileHeaderSize + InfoHeaderSize)
        {
            throw new InvalidDataException("File is too small to be a BMP image.");
        }

        if (BinaryPrimitives.ReadUInt16LittleEndian(data) != Signature)
        {
            throw new InvalidDataException("File is not a BMP image (missing BM signature).");
        }

        int dataOffset = BinaryPrimitives.ReadInt32LittleEndian(data[10..]);
        int infoHeaderSize = BinaryPrimitives.ReadInt32LittleEndian(data[14..]);

        if (infoHeaderSize < InfoHeaderSize || data.Length < FileHeaderSize + infoHeaderSize)
        {
            throw new InvalidDataException($"Unsupported BMP information header size {infoHeaderSize}.");
        }

        int width = BinaryPrimitives.ReadInt32LittleEndian(data[18..]);
        int rawHeight = BinaryPrimitives.ReadInt32LittleEndian(data[22..]);
        int planes = BinaryPrimitives.ReadUInt16LittleEndian(data[26..]);
        int bitsPerPixel = BinaryPrimitives.ReadUInt16LittleEndian(data[28..]);
        int compression = BinaryPrimitives.ReadInt32LittleEndian(data[30..]);
        int colorsUsed = BinaryPrimitives.ReadInt32LittleEndian(data[46..]);

        if (width <= 0 || rawHeight == 0)
        {
            throw new InvalidDataException($"BMP has invalid dimensions {width}×{rawHeight}.");
        }

        if (planes != 1 || bitsPerPixel != BitsPerPixel)
        {
            throw new InvalidDataException(
                $"Only 8-bit indexed BMP images are supported (planes {planes}, bits per pixel {bitsPerPixel}).");
        }

        if (compression != 0)
        {
            throw new InvalidDataException($"Compressed BMP images are not supported (compression {compression}).");
        }

        int entryCount = colorsUsed == 0 ? 256 : colorsUsed;
        if (entryCount is < 1 or > 256)
        {
            throw new InvalidDataException($"BMP palette entry count {entryCount} is invalid.");
        }

        long height = Math.Abs((long)rawHeight);
        if (height > int.MaxValue)
        {
            throw new InvalidDataException($"BMP height {rawHeight} is too large.");
        }

        long stride = (width + 3L) / 4L * 4L;
        long paletteStart = FileHeaderSize + infoHeaderSize;

        if (paletteStart + (entryCount * 4L) > data.Length)
        {
            throw new InvalidDataException("BMP palette is truncated.");
        }

        if (dataOffset < paletteStart + (entryCount * 4L) || dataOffset > data.Length
            || dataOffset + (stride * height) > data.Length)
        {
            throw new InvalidDataException("BMP pixel data is truncated or does not fit the declared size.");
        }

        var palette = new byte[IndexedBitmap.PaletteSize];
        for (int i = 0; i < entryCount; i++)
        {
            int source = (int)paletteStart + (i * 4);
            palette[i * 3] = data[source + 2];
            palette[i * 3 + 1] = data[source + 1];
            palette[i * 3 + 2] = data[source];
        }

        var pixels = new byte[width * height];
        bool topDown = rawHeight < 0;
        int height32 = (int)height;

        for (int y = 0; y < height32; y++)
        {
            int sourceRow = topDown ? y : height32 - 1 - y;
            int source = dataOffset + (int)(sourceRow * stride);
            data.Slice(source, width).CopyTo(pixels.AsSpan(y * width, width));
        }

        return new IndexedBitmap(width, height32, pixels, palette);
    }

    /// <summary>编码为 8 位索引色 BMP（自下而上，256 项调色板）。</summary>
    public static byte[] Save(IndexedBitmap image)
    {
        ArgumentNullException.ThrowIfNull(image);

        long stride = (image.Width + 3L) / 4L * 4L;
        long pixelBytes = stride * image.Height;
        long total = FileHeaderSize + InfoHeaderSize + PaletteBytes + pixelBytes;

        if (total > int.MaxValue)
        {
            throw new InvalidOperationException($"Image {image.Width}×{image.Height} is too large to write as BMP.");
        }

        var data = new byte[(int)total];

        BinaryPrimitives.WriteUInt16LittleEndian(data, Signature);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(2), data.Length);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(10), FileHeaderSize + InfoHeaderSize + PaletteBytes);

        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(14), InfoHeaderSize);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(18), image.Width);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(22), image.Height);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(26), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(28), BitsPerPixel);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(30), 0);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(34), (int)pixelBytes);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(38), 0);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(42), 0);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(46), 256);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(50), 0);

        int paletteOffset = FileHeaderSize + InfoHeaderSize;
        for (int i = 0; i < IndexedBitmap.PaletteEntryCount; i++)
        {
            int offset = paletteOffset + (i * 4);
            data[offset] = image.Palette[i * 3 + 2];
            data[offset + 1] = image.Palette[i * 3 + 1];
            data[offset + 2] = image.Palette[i * 3];
            data[offset + 3] = 0;
        }

        int dataStart = paletteOffset + PaletteBytes;
        for (int y = 0; y < image.Height; y++)
        {
            int target = dataStart + (int)((image.Height - 1 - y) * stride);
            image.Pixels.AsSpan(y * image.Width, image.Width).CopyTo(data.AsSpan(target, image.Width));
        }

        return data;
    }

    /// <summary>把图像写成 8 位索引色 BMP 文件。</summary>
    public static void Save(string path, IndexedBitmap image)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        File.WriteAllBytes(path, Save(image));
    }
}

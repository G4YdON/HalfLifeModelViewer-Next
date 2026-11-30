using System.Runtime.InteropServices;

namespace HalfLifeModelViewer_Next.Services;

/// <summary>
/// 抓取窗口客户区画面，供主题切换的圆形扩散动画当"旧主题层"使用。
/// 用 <c>PrintWindow</c> 的 <c>PW_RENDERFULLCONTENT</c> 取合成后的内容，能包含 Mica 背景与
/// SwapChainPanel；必须在后台线程调用：<c>PrintWindow</c> 会等窗口处理绘制消息，
/// 在 UI 线程上调用会卡住自己。
/// </summary>
internal static class WindowCapture
{
    private const uint PwClientOnly = 0x1;
    private const uint PwRenderFullContent = 0x2;
    private const uint DibRgbColors = 0;
    private const int BitmapInfoHeaderSize = 40;
    private const int FileHeaderSize = 14;

    /// <summary>
    /// 把客户区抓成 BMP 字节；失败或得到空白画面时返回 <see langword="null"/>。
    /// BMP 头固定 54 字节，32 位 BGRA，自下而上。
    /// </summary>
    public static byte[]? CaptureClientArea(nint hwnd)
    {
        if (hwnd == 0 || !GetClientRect(hwnd, out RECT client))
        {
            return null;
        }

        int width = client.Right - client.Left;
        int height = client.Bottom - client.Top;
        if (width <= 0 || height <= 0 || width > 16000 || height > 16000)
        {
            return null;
        }

        nint windowDc = GetDC(hwnd);
        if (windowDc == 0)
        {
            return null;
        }

        nint memoryDc = 0;
        nint bitmap = 0;
        nint previous = 0;
        try
        {
            memoryDc = CreateCompatibleDC(windowDc);
            bitmap = CreateCompatibleBitmap(windowDc, width, height);
            if (memoryDc == 0 || bitmap == 0)
            {
                return null;
            }

            previous = SelectObject(memoryDc, bitmap);
            if (!PrintWindow(hwnd, memoryDc, PwClientOnly | PwRenderFullContent))
            {
                return null;
            }

            // GetDIBits 要求位图未被选入 DC。
            SelectObject(memoryDc, previous);
            previous = 0;

            var info = new BitmapInfo
            {
                Header = new BitmapInfoHeader
                {
                    Size = BitmapInfoHeaderSize,
                    Width = width,
                    Height = height,
                    Planes = 1,
                    BitCount = 32,
                    Compression = 0,
                },
            };

            int stride = width * 4;
            var pixels = new byte[stride * height];
            if (GetDIBits(memoryDc, bitmap, 0, (uint)height, pixels, ref info, DibRgbColors) == 0)
            {
                return null;
            }

            if (IsBlank(pixels))
            {
                return null;
            }

            return BuildBmp(pixels, width, height);
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            if (previous != 0 && memoryDc != 0)
            {
                SelectObject(memoryDc, previous);
            }

            if (bitmap != 0)
            {
                DeleteObject(bitmap);
            }

            if (memoryDc != 0)
            {
                DeleteDC(memoryDc);
            }

            ReleaseDC(hwnd, windowDc);
        }
    }

    /// <summary>抽查若干像素，全黑说明 PrintWindow 没拿到内容（部分显卡/合成模式会这样）。</summary>
    private static bool IsBlank(byte[] pixels)
    {
        for (int i = 0; i + 3 < pixels.Length; i += 4 * 4093)
        {
            if ((pixels[i] | pixels[i + 1] | pixels[i + 2]) != 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>把 32 位 BGRA 像素包装成 BMP：文件头 + 40 字节信息头 + 自下而上的像素行。</summary>
    private static byte[] BuildBmp(byte[] pixels, int width, int height)
    {
        int stride = width * 4;
        int imageSize = stride * height;
        int fileSize = FileHeaderSize + BitmapInfoHeaderSize + imageSize;
        var bmp = new byte[fileSize];

        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';
        WriteInt32(bmp, 2, fileSize);
        WriteInt32(bmp, 10, FileHeaderSize + BitmapInfoHeaderSize);

        WriteInt32(bmp, 14, BitmapInfoHeaderSize);
        WriteInt32(bmp, 18, width);
        WriteInt32(bmp, 22, height);
        WriteInt16(bmp, 26, 1);
        WriteInt16(bmp, 28, 32);
        WriteInt32(bmp, 30, 0);
        WriteInt32(bmp, 34, imageSize);
        WriteInt32(bmp, 38, 2835);
        WriteInt32(bmp, 42, 2835);

        int offset = FileHeaderSize + BitmapInfoHeaderSize;
        // GetDIBits 给的是自下而上的行，BMP 文件里的像素行同样是自下而上，顺序复制即可。
        for (int row = 0; row < height; row++)
        {
            int source = row * stride;
            int target = offset + (row * stride);
            for (int x = 0; x < width; x++)
            {
                int s = source + (x * 4);
                int t = target + (x * 4);
                bmp[t] = pixels[s];
                bmp[t + 1] = pixels[s + 1];
                bmp[t + 2] = pixels[s + 2];
                // GetDIBits 的 32 位 BI_RGB 不写 alpha，显式置为不透明，否则解码后可能整张透明。
                bmp[t + 3] = 0xFF;
            }
        }

        return bmp;
    }

    private static void WriteInt32(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)value;
        buffer[offset + 1] = (byte)(value >> 8);
        buffer[offset + 2] = (byte)(value >> 16);
        buffer[offset + 3] = (byte)(value >> 24);
    }

    private static void WriteInt16(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)value;
        buffer[offset + 1] = (byte)(value >> 8);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public int Size;
        public int Width;
        public int Height;
        public short Planes;
        public short BitCount;
        public int Compression;
        public int SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public int ClrUsed;
        public int ClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public BitmapInfoHeader Header;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetClientRect(nint hwnd, out RECT rect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint GetDC(nint hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int ReleaseDC(nint hwnd, nint hdc);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PrintWindow(nint hwnd, nint hdc, uint flags);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern nint CreateCompatibleDC(nint hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern nint CreateCompatibleBitmap(nint hdc, int width, int height);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern nint SelectObject(nint hdc, nint obj);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool DeleteObject(nint obj);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool DeleteDC(nint hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int GetDIBits(
        nint hdc, nint bitmap, uint start, uint lines, byte[] bits, ref BitmapInfo info, uint usage);
}

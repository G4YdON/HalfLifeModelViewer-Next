using System.IO;
using System.Numerics;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace HalfLifeModelViewer.Rendering;

/// <summary>
/// 一个 <c>SwapChainPanel</c> 对应的交换链与渲染目标。
/// 每个标签一个实例，尺寸按物理像素维护。
/// </summary>
public sealed class SwapChainTarget : IDisposable
{
    /// <summary>交换链后缓冲格式，统一使用 BGRA8 以便合成。</summary>
    public const Format BackBufferFormat = Format.B8G8R8A8_UNorm;

    private const uint BufferCount = 2;

    private readonly GraphicsDevice _device;
    private readonly IDXGISwapChain1 _swapChain;
    private readonly IDXGISwapChain2 _swapChain2;

    private ID3D11Texture2D? _backBuffer;
    private ID3D11RenderTargetView? _backBufferView;
    private ID3D11Texture2D? _multisampleColor;
    private ID3D11RenderTargetView? _multisampleView;
    private ID3D11Texture2D? _depthTexture;
    private ID3D11DepthStencilView? _depthView;
    private bool _disposed;

    private SwapChainTarget(
        GraphicsDevice device,
        IDXGISwapChain1 swapChain,
        IDXGISwapChain2 swapChain2,
        int pixelWidth,
        int pixelHeight,
        int sampleCount)
    {
        _device = device;
        _swapChain = swapChain;
        _swapChain2 = swapChain2;
        PixelWidth = pixelWidth;
        PixelHeight = pixelHeight;
        SampleCount = sampleCount;
    }

    /// <summary>后缓冲宽度，单位为物理像素。</summary>
    public int PixelWidth { get; private set; }

    /// <summary>后缓冲高度，单位为物理像素。</summary>
    public int PixelHeight { get; private set; }

    /// <summary>实际启用的多重采样数；为 1 时直接渲染到后缓冲。</summary>
    public int SampleCount { get; }

    public bool Vsync { get; set; } = true;

    /// <summary>使用设备创建合成交换链；由 App 层绑定到具体的 SwapChainPanel。</summary>
    public static SwapChainTarget Create(
        GraphicsDevice device,
        int pixelWidth,
        int pixelHeight,
        int sampleCount = 4)
    {
        ArgumentNullException.ThrowIfNull(device);
        pixelWidth = Math.Max(1, pixelWidth);
        pixelHeight = Math.Max(1, pixelHeight);

        var supportedSampleCount = ResolveSampleCount(device, sampleCount);

        var description = new SwapChainDescription1
        {
            Width = (uint)pixelWidth,
            Height = (uint)pixelHeight,
            Format = BackBufferFormat,
            Stereo = false,
            SampleDescription = new SampleDescription(1, 0),
            BufferUsage = Usage.RenderTargetOutput,
            BufferCount = BufferCount,
            Scaling = Scaling.Stretch,
            SwapEffect = SwapEffect.FlipSequential,
            AlphaMode = AlphaMode.Premultiplied,
            Flags = SwapChainFlags.None,
        };

        var stage = "CreateSwapChainForComposition";
        IDXGISwapChain1? swapChain = null;
        IDXGISwapChain2? swapChain2 = null;
        SwapChainTarget? target = null;
        try
        {
            swapChain = device.Factory.CreateSwapChainForComposition(device.Device, description, null);
            stage = "QueryInterface<IDXGISwapChain2>";
            swapChain2 = swapChain.QueryInterface<IDXGISwapChain2>();
            target = new SwapChainTarget(device, swapChain, swapChain2, pixelWidth, pixelHeight, supportedSampleCount);

            // 合成交换链不支持 SetMaximumFrameLatency，帧延迟由 XAML 合成器控制。
            stage = "CreateTargets";
            target.CreateTargets();
            return target;
        }
        catch (Exception ex)
        {
            target?.Dispose();
            if (target is null)
            {
                swapChain2?.Dispose();
                swapChain?.Dispose();
            }

            throw new InvalidOperationException($"Swap chain initialization failed ({stage}): {ex.Message}", ex);
        }
    }

    /// <summary>交换链原生指针，供 App 层绑定到 SwapChainPanel。</summary>
    public nint NativeSwapChain => _swapChain.NativePointer;

    /// <summary>按面板的合成比例设置缩放，保持 1 像素对应 1 物理像素。</summary>
    public void SetCompositionScale(float scaleX, float scaleY)
    {
        if (scaleX <= 0f)
        {
            scaleX = 1f;
        }

        if (scaleY <= 0f)
        {
            scaleY = 1f;
        }

        _swapChain2.MatrixTransform = Matrix3x2.CreateScale(1f / scaleX, 1f / scaleY);
    }

    /// <summary>按物理像素调整后缓冲；尺寸未变化时不做任何操作。</summary>
    public void Resize(int pixelWidth, int pixelHeight)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        pixelWidth = Math.Max(1, pixelWidth);
        pixelHeight = Math.Max(1, pixelHeight);
        if (pixelWidth == PixelWidth && pixelHeight == PixelHeight)
        {
            return;
        }

        // ResizeBuffers 要求先解除所有对后缓冲的引用。
        _device.Context.ClearState();
        ReleaseTargets();
        _swapChain.ResizeBuffers(BufferCount, (uint)pixelWidth, (uint)pixelHeight, BackBufferFormat, SwapChainFlags.None);
        PixelWidth = pixelWidth;
        PixelHeight = pixelHeight;
        CreateTargets();
    }

    /// <summary>绑定渲染目标、设置视口并清屏；由调用方在绘制多趟内容前使用。</summary>
    public void Clear(in Color4 background)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var context = _device.Context;
        var renderTarget = SampleCount > 1 ? _multisampleView! : _backBufferView!;
        context.OMSetRenderTargets(renderTarget, _depthView);
        context.RSSetViewport(new Viewport(0f, 0f, PixelWidth, PixelHeight, 0f, 1f));
        context.ClearRenderTargetView(renderTarget, background);
        context.ClearDepthStencilView(
            _depthView,
            DepthStencilClearFlags.Depth | DepthStencilClearFlags.Stencil,
            1f,
            0);
    }

    /// <summary>解析多重采样并呈现。设备失效时返回 <see langword="false"/>。</summary>
    public bool Present()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var context = _device.Context;
        if (SampleCount > 1)
        {
            context.ResolveSubresource(_backBuffer!, 0, _multisampleColor!, 0, BackBufferFormat);
        }

        var result = _swapChain.Present(Vsync ? 1u : 0u, PresentFlags.None);
        if (result.Failure)
        {
            _device.MarkDeviceLost();
            return false;
        }

        return true;
    }

    private static int ResolveSampleCount(GraphicsDevice device, int requested)    {
        if (requested <= 1)
        {
            return 1;
        }

        var levels = device.Device.CheckMultisampleQualityLevels(BackBufferFormat, (uint)requested);
        return levels > 0 ? requested : 1;
    }

    private void CreateTargets()
    {
        var device = _device.Device;
        _backBuffer = _swapChain.GetBuffer<ID3D11Texture2D>(0);
        _backBufferView = device.CreateRenderTargetView(_backBuffer);

        if (SampleCount > 1)
        {
            _multisampleColor = device.CreateTexture2D(new Texture2DDescription
            {
                Width = (uint)PixelWidth,
                Height = (uint)PixelHeight,
                MipLevels = 1,
                ArraySize = 1,
                Format = BackBufferFormat,
                SampleDescription = new SampleDescription((uint)SampleCount, 0),
                Usage = ResourceUsage.Default,
                BindFlags = BindFlags.RenderTarget,
                CPUAccessFlags = CpuAccessFlags.None,
                MiscFlags = ResourceOptionFlags.None,
            });
            _multisampleView = device.CreateRenderTargetView(_multisampleColor);
        }

        _depthTexture = device.CreateTexture2D(new Texture2DDescription
        {
            Width = (uint)PixelWidth,
            Height = (uint)PixelHeight,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.D24_UNorm_S8_UInt,
            SampleDescription = new SampleDescription((uint)SampleCount, 0),
            Usage = ResourceUsage.Default,
            BindFlags = BindFlags.DepthStencil,
            CPUAccessFlags = CpuAccessFlags.None,
            MiscFlags = ResourceOptionFlags.None,
        });
        _depthView = device.CreateDepthStencilView(_depthTexture);
    }

    private void ReleaseTargets()
    {
        _depthView?.Dispose();
        _depthView = null;
        _depthTexture?.Dispose();
        _depthTexture = null;
        _multisampleView?.Dispose();
        _multisampleView = null;
        _multisampleColor?.Dispose();
        _multisampleColor = null;
        _backBufferView?.Dispose();
        _backBufferView = null;
        _backBuffer?.Dispose();
        _backBuffer = null;
    }

    /// <summary>把当前后缓冲保存为 32 位 BMP；用于截图与自动验证。</summary>
    public void SaveBackBuffer(string path)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (_backBuffer is null)
        {
            throw new InvalidOperationException("Back buffer has not been created.");
        }

        var description = _backBuffer.Description;
        description.Usage = ResourceUsage.Staging;
        description.BindFlags = BindFlags.None;
        description.CPUAccessFlags = CpuAccessFlags.Read;
        description.MiscFlags = ResourceOptionFlags.None;
        description.MipLevels = 1;
        description.ArraySize = 1;

        using var staging = _device.Device.CreateTexture2D(description);
        var context = _device.Context;
        context.CopyResource(staging, _backBuffer);

        var mapped = context.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        try
        {
            WriteBmp(path, mapped.DataPointer, (int)mapped.RowPitch, PixelWidth, PixelHeight);
        }
        finally
        {
            context.Unmap(staging, 0);
        }
    }

    private static unsafe void WriteBmp(string path, nint data, int rowPitch, int width, int height)
    {
        int imageSize = width * height * 4;
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
        using var writer = new BinaryWriter(stream);

        writer.Write((ushort)0x4D42);       // 'BM'
        writer.Write(54 + imageSize);
        writer.Write(0);
        writer.Write(54);

        writer.Write(40);                   // BITMAPINFOHEADER
        writer.Write(width);
        writer.Write(-height);              // 负高度表示自上而下
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write(0);
        writer.Write(imageSize);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);

        var row = new byte[width * 4];
        for (int y = 0; y < height; y++)
        {
            var source = (byte*)data + (y * rowPitch);
            new ReadOnlySpan<byte>(source, row.Length).CopyTo(row);
            writer.Write(row);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        ReleaseTargets();
        _swapChain2.Dispose();
        _swapChain.Dispose();
    }
}

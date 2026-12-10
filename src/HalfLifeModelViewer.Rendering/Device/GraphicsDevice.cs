using System.Diagnostics;
using SharpGen.Runtime;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace HalfLifeModelViewer.Rendering;

/// <summary>
/// 进程内唯一的 D3D11 设备。所有标签共享该实例，所有调用在 UI 线程执行。
/// </summary>
public sealed class GraphicsDevice : IDisposable
{
    private static readonly FeatureLevel[] SupportedFeatureLevels =
    [
        FeatureLevel.Level_11_0,
    ];

    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly IDXGIFactory2 _factory;
    private readonly CommonStates _states;
    private bool _disposed;

    private GraphicsDevice(ID3D11Device device, ID3D11DeviceContext context, IDXGIFactory2 factory)
    {
        _device = device;
        _context = context;
        _factory = factory;
        _states = new CommonStates(device);
    }

    /// <summary>设备原生指针，供 App 层传递。</summary>
    public nint NativeDevice => _device.NativePointer;

    /// <summary>立即上下文原生指针。</summary>
    public nint NativeContext => _context.NativePointer;

    /// <summary>设备已因驱动重置或移除而失效；此后所有渲染调用作废。</summary>
    public bool IsDeviceLost { get; private set; }

    internal ID3D11Device Device => _device;

    internal ID3D11DeviceContext Context => _context;

    internal IDXGIFactory2 Factory => _factory;

    internal CommonStates States => _states;

    /// <summary>创建硬件设备；硬件不可用时回退到 WARP。</summary>
    public static GraphicsDevice Create()
    {
        // 调试层只在开发机上带调试器时请求：带调试层的设备创建与之后每个 D3D 调用都要走校验，
        // 发布版没必要为此付启动时间；缺少 SDK 层的机器还会白白失败一次再重试。
        if (TryCreateDevice(DriverType.Hardware, UseDebugLayer(), out var device, out var context)
            || TryCreateDevice(DriverType.Hardware, enableDebugLayer: false, out device, out context)
            || TryCreateDevice(DriverType.Warp, enableDebugLayer: false, out device, out context))
        {
            try
            {
                using var dxgiDevice = device.QueryInterface<IDXGIDevice>();
                using var adapter = dxgiDevice.GetAdapter();
                var factory = adapter.GetParent<IDXGIFactory2>();
                return new GraphicsDevice(device, context, factory);
            }
            catch
            {
                device.Dispose();
                context.Dispose();
                throw;
            }
        }

        throw new InvalidOperationException("Cannot create Direct3D 11 device.");
    }

    /// <summary>是否需要带 D3D 调试层创建设备；只在 Debug 构建且调试器已挂载时为真。</summary>
    private static bool UseDebugLayer()
    {
#if DEBUG
        return Debugger.IsAttached;
#else
        return false;
#endif
    }

    private static bool TryCreateDevice(
        DriverType driverType,
        bool enableDebugLayer,
        out ID3D11Device device,
        out ID3D11DeviceContext context)
    {
        var flags = DeviceCreationFlags.BgraSupport;
        if (enableDebugLayer)
        {
            flags |= DeviceCreationFlags.Debug;
        }

        var result = D3D11.D3D11CreateDevice(
            IntPtr.Zero,
            driverType,
            flags,
            SupportedFeatureLevels,
            out device,
            out _,
            out context);

        if (result.Success)
        {
            return true;
        }

        device?.Dispose();
        context?.Dispose();
        device = null!;
        context = null!;
        return false;
    }

    /// <summary>由交换链在 Present 失败时调用，标记设备失效。</summary>
    internal void MarkDeviceLost() => IsDeviceLost = true;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _states.Dispose();
        _context.Dispose();
        _device.Dispose();
        _factory.Dispose();
    }
}

using HalfLifeModelViewer.Rendering;

namespace HalfLifeModelViewer_Next.Services;

/// <summary>
/// 进程级图形服务。所有标签共享同一个 D3D11 设备，设备由本类负责生命周期。
/// 只允许在 UI 线程访问。
/// </summary>
public sealed class GraphicsService : IDisposable
{
    private GraphicsDevice? _device;

    public static GraphicsService Current { get; } = new();

    /// <summary>首次访问时创建设备；创建失败以异常形式抛出。</summary>
    public GraphicsDevice Device => _device ??= GraphicsDevice.Create();

    public void Dispose()
    {
        _device?.Dispose();
        _device = null;
    }
}

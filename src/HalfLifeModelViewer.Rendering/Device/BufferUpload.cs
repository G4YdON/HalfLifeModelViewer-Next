using Vortice.Direct3D11;
using Vortice.Mathematics;

namespace HalfLifeModelViewer.Rendering;

/// <summary>
/// D3D11 缓冲区上传范围计算。
/// <c>UpdateSubresource</c> 在 <see cref="Box"/> 为空时按**整个资源大小**从源指针复制，
/// 而缓冲区按容量分配、可能比本次写入的顶点数更长——不限定范围就会越界读。
/// 抽成纯函数以便单元测试。
/// </summary>
public static class BufferUpload
{
    /// <summary>本次上传应覆盖的字节数与 Box；空输入返回 <see langword="null"/>（不执行上传）。</summary>
    public static Box? ComputeBox<T>(int count)
        where T : unmanaged
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        if (count == 0)
        {
            return null;
        }

        int bytes = checked(count * System.Runtime.CompilerServices.Unsafe.SizeOf<T>());
        return new Box(0, 0, 0, bytes, 1, 1);
    }
}

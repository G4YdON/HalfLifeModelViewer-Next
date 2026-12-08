using System.Runtime.CompilerServices;
using Xunit;

namespace HalfLifeModelViewer.Rendering.Tests;

/// <summary>
/// 回归自提交 <c>ab2ba0f</c>：D3D11 <c>UpdateSubresource</c> 在 Box 为空时按整个资源大小
/// 从源指针复制，而缓冲区按容量分配、可能长于本次写入 → 越界读。
/// 性质：Box 的字节数恒等于 count × sizeof(T)，且不超过容量；count 为 0 时不上传。
/// </summary>
public sealed class BufferUploadTests
{
    [Fact]
    public void ComputeBox_ByteWidthIsCountTimesElementSize()
    {
        var box = BufferUpload.ComputeBox<byte>(17);

        Assert.NotNull(box);
        Assert.Equal(17, box!.Value.Right - box.Value.Left);
        Assert.Equal(1, box.Value.Bottom - box.Value.Top);
        Assert.Equal(1, box.Value.Back - box.Value.Front);
    }

    [Fact]
    public void ComputeBox_ZeroCount_MeansNoUpload()
    {
        Assert.Null(BufferUpload.ComputeBox<byte>(0));
    }

    [Fact]
    public void ComputeBox_NeverExceedsRequestedElementCount()
    {
        int size = Unsafe.SizeOf<long>();
        for (int count = 1; count <= 64; count++)
        {
            var box = BufferUpload.ComputeBox<long>(count);

            Assert.NotNull(box);
            int bytes = box!.Value.Right - box.Value.Left;
            Assert.Equal(count * size, bytes);
        }
    }

    [Fact]
    public void ComputeBox_NegativeCount_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BufferUpload.ComputeBox<byte>(-1));
    }

    [Fact]
    public void ComputeBox_ElementSizeIsRespected()
    {
        // 越界读的根因正是“按 capacity 而不是 count 取字节”，与元素大小无关；
        // 这里固定几种常见顶点尺寸，防止将来把 sizeof 写成硬编码常量。
        Assert.Equal(12, BufferUpload.ComputeBox<System.Numerics.Vector3>(1)!.Value.Right);
        Assert.Equal(16, BufferUpload.ComputeBox<System.Numerics.Vector4>(1)!.Value.Right);
        Assert.Equal(32, BufferUpload.ComputeBox<PackedVertex>(1)!.Value.Right);
    }
}

using HalfLifeModelViewer.Core.Textures;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace HalfLifeModelViewer.Rendering;

/// <summary>把 BGRA8 图像上传为纹理视图；模型纹理与地面/背景共用。</summary>
internal static class TextureFactory
{
    public static ID3D11ShaderResourceView Create(
        ID3D11Device device,
        ID3D11DeviceContext context,
        TextureImage image,
        bool generateMipmaps = true)
    {
        var description = new Texture2DDescription
        {
            Width = (uint)image.Width,
            Height = (uint)image.Height,
            MipLevels = generateMipmaps ? 0u : 1u,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Default,
            BindFlags = generateMipmaps
                ? BindFlags.ShaderResource | BindFlags.RenderTarget
                : BindFlags.ShaderResource,
            CPUAccessFlags = CpuAccessFlags.None,
            MiscFlags = generateMipmaps ? ResourceOptionFlags.GenerateMips : ResourceOptionFlags.None,
        };

        using var texture = device.CreateTexture2D(description);
        context.UpdateSubresource(image.Bgra32, texture, 0, (uint)image.Width * 4, 0);
        var view = device.CreateShaderResourceView(texture);
        if (generateMipmaps)
        {
            context.GenerateMips(view);
        }

        return view;
    }
}

using Vortice.Direct3D11;

namespace HalfLifeModelViewer.Rendering;

/// <summary>进程共享的固定渲染状态；材质与混合状态在 WP4 加入。</summary>
internal sealed class CommonStates : IDisposable
{
    private readonly ID3D11RasterizerState _solidNoCull;
    private readonly ID3D11RasterizerState _wireframeNoCull;
    private readonly ID3D11DepthStencilState _depthDefault;

    public CommonStates(ID3D11Device device)
    {
        _solidNoCull = device.CreateRasterizerState(new RasterizerDescription
        {
            FillMode = FillMode.Solid,
            CullMode = CullMode.None,
            FrontCounterClockwise = false,
            DepthClipEnable = true,
            ScissorEnable = false,
            MultisampleEnable = true,
            AntialiasedLineEnable = false,
        });

        _wireframeNoCull = device.CreateRasterizerState(new RasterizerDescription
        {
            FillMode = FillMode.Wireframe,
            CullMode = CullMode.None,
            FrontCounterClockwise = false,
            DepthClipEnable = true,
            ScissorEnable = false,
            MultisampleEnable = true,
            AntialiasedLineEnable = false,
        });

        _depthDefault = device.CreateDepthStencilState(new DepthStencilDescription
        {
            DepthEnable = true,
            DepthWriteMask = DepthWriteMask.All,
            DepthFunc = ComparisonFunction.LessEqual,
            StencilEnable = false,
        });
    }

    public ID3D11RasterizerState SolidNoCull => _solidNoCull;

    public ID3D11RasterizerState WireframeNoCull => _wireframeNoCull;

    public ID3D11DepthStencilState DepthDefault => _depthDefault;

    public void Dispose()
    {
        _depthDefault.Dispose();
        _wireframeNoCull.Dispose();
        _solidNoCull.Dispose();
    }
}

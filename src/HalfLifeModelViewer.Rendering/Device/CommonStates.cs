using Vortice.Direct3D11;

namespace HalfLifeModelViewer.Rendering;

/// <summary>进程共享的固定渲染状态。</summary>
internal sealed class CommonStates : IDisposable
{
    private readonly ID3D11RasterizerState _solidNoCull;
    private readonly ID3D11RasterizerState _solidCull;
    private readonly ID3D11RasterizerState _wireframeNoCull;
    private readonly ID3D11RasterizerState _wireframeCull;
    private readonly ID3D11DepthStencilState _depthDefault;
    private readonly ID3D11DepthStencilState _depthReadOnly;
    private readonly ID3D11DepthStencilState _depthNone;
    private readonly ID3D11BlendState _opaqueBlend;
    private readonly ID3D11BlendState _alphaBlend;
    private readonly ID3D11BlendState _additiveBlend;
    private readonly ID3D11SamplerState _linearWrap;
    private readonly ID3D11SamplerState _linearClamp;
    private readonly ID3D11SamplerState _linearMirror;

    public CommonStates(ID3D11Device device)
    {
        _solidNoCull = CreateRasterizer(device, FillMode.Solid, CullMode.None);
        _solidCull = CreateRasterizer(device, FillMode.Solid, CullMode.Back);
        _wireframeNoCull = CreateRasterizer(device, FillMode.Wireframe, CullMode.None);
        _wireframeCull = CreateRasterizer(device, FillMode.Wireframe, CullMode.Back);

        _depthDefault = device.CreateDepthStencilState(new DepthStencilDescription
        {
            DepthEnable = true,
            DepthWriteMask = DepthWriteMask.All,
            DepthFunc = ComparisonFunction.LessEqual,
            StencilEnable = false,
        });

        _depthReadOnly = device.CreateDepthStencilState(new DepthStencilDescription
        {
            DepthEnable = true,
            DepthWriteMask = DepthWriteMask.Zero,
            DepthFunc = ComparisonFunction.LessEqual,
            StencilEnable = false,
        });

        _depthNone = device.CreateDepthStencilState(new DepthStencilDescription
        {
            DepthEnable = false,
            DepthWriteMask = DepthWriteMask.Zero,
            DepthFunc = ComparisonFunction.Always,
            StencilEnable = false,
        });

        _opaqueBlend = device.CreateBlendState(BlendDescription.Opaque);
        _alphaBlend = device.CreateBlendState(BlendDescription.NonPremultiplied);

        // 加法混合用 SrcAlpha/One，使纹理透明度与整体不透明度都能调制亮度。
        var additive = new BlendDescription
        {
            AlphaToCoverageEnable = false,
            IndependentBlendEnable = false,
        };
        additive.RenderTarget[0] = new RenderTargetBlendDescription
        {
            BlendEnable = true,
            SourceBlend = Blend.SourceAlpha,
            DestinationBlend = Blend.One,
            BlendOperation = BlendOperation.Add,
            SourceBlendAlpha = Blend.One,
            DestinationBlendAlpha = Blend.One,
            BlendOperationAlpha = BlendOperation.Add,
            RenderTargetWriteMask = ColorWriteEnable.All,
        };
        _additiveBlend = device.CreateBlendState(additive);

        _linearWrap = CreateSampler(device, TextureAddressMode.Wrap);
        _linearClamp = CreateSampler(device, TextureAddressMode.Clamp);
        _linearMirror = CreateSampler(device, TextureAddressMode.Mirror);
    }

    public ID3D11RasterizerState SolidNoCull => _solidNoCull;

    public ID3D11RasterizerState SolidCull => _solidCull;

    public ID3D11RasterizerState WireframeNoCull => _wireframeNoCull;

    public ID3D11RasterizerState WireframeCull => _wireframeCull;

    public ID3D11DepthStencilState DepthDefault => _depthDefault;

    public ID3D11DepthStencilState DepthReadOnly => _depthReadOnly;

    public ID3D11DepthStencilState DepthNone => _depthNone;

    public ID3D11BlendState OpaqueBlend => _opaqueBlend;

    public ID3D11BlendState AlphaBlend => _alphaBlend;

    public ID3D11BlendState AdditiveBlend => _additiveBlend;

    public ID3D11SamplerState LinearWrap => _linearWrap;

    public ID3D11SamplerState LinearClamp => _linearClamp;

    public ID3D11SamplerState LinearMirror => _linearMirror;

    private static ID3D11SamplerState CreateSampler(ID3D11Device device, TextureAddressMode addressMode)
        => device.CreateSamplerState(new SamplerDescription
        {
            Filter = Filter.Anisotropic,
            AddressU = addressMode,
            AddressV = addressMode,
            AddressW = addressMode,
            MipLODBias = 0f,
            MaxAnisotropy = 8,
            ComparisonFunc = ComparisonFunction.Never,
            MinLOD = 0f,
            MaxLOD = float.MaxValue,
        });

    private static ID3D11RasterizerState CreateRasterizer(ID3D11Device device, FillMode fillMode, CullMode cullMode)
        => device.CreateRasterizerState(new RasterizerDescription
        {
            FillMode = fillMode,
            CullMode = cullMode,
            FrontCounterClockwise = false,
            DepthClipEnable = true,
            ScissorEnable = false,
            MultisampleEnable = true,
            AntialiasedLineEnable = false,
        });

    public void Dispose()
    {
        _linearMirror.Dispose();
        _linearClamp.Dispose();
        _linearWrap.Dispose();
        _additiveBlend.Dispose();
        _alphaBlend.Dispose();
        _opaqueBlend.Dispose();
        _depthNone.Dispose();
        _depthReadOnly.Dispose();
        _depthDefault.Dispose();
        _wireframeCull.Dispose();
        _wireframeNoCull.Dispose();
        _solidCull.Dispose();
        _solidNoCull.Dispose();
    }
}

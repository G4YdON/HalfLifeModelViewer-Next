using System.Numerics;
using System.Runtime.InteropServices;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Core.Textures;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace HalfLifeModelViewer.Rendering;

/// <summary>
/// 模型渲染器：解码三角形命令、按皮肤选纹理、每帧 CPU 蒙皮并绘制。
/// 每个标签页一个实例；设备由 <see cref="GraphicsDevice"/> 共享。
/// </summary>
public sealed class SceneRenderer : IDisposable
{
    private const string ShaderFile = "Model.hlsl";

    private static readonly InputElementDescription[] InputElements =
    [
        new("POSITION", 0, Format.R32G32B32_Float, 0, 0),
        new("NORMAL", 0, Format.R32G32B32_Float, 12, 0),
        new("TEXCOORD", 0, Format.R32G32_Float, 24, 0),
    ];

    private readonly GraphicsDevice _device;
    private readonly StudioModelDocument _document;
    private readonly ID3D11VertexShader _vertexShader;
    private readonly ID3D11PixelShader _pixelShader;
    private readonly ID3D11InputLayout _inputLayout;
    private readonly ID3D11Buffer _constantBuffer;

    private readonly ID3D11ShaderResourceView?[] _textures;
    private readonly int[] _subModelSelection;
    private readonly List<MeshBatch> _opaqueBatches = [];
    private readonly List<MeshBatch> _maskedBatches = [];
    private readonly List<MeshBatch> _additiveBatches = [];
    private readonly Matrix4x4[] _boneMatrices;

    private int _skinIndex;
    private int _topColor;
    private int _bottomColor;
    private Vector3 _modelOffset;
    private bool _disposed;

    /// <summary>
    /// 姿态版本号。同一帧内模型会被绘制多次（主绘制、线框叠加、阴影），
    /// 每次都用同一组骨骼矩阵；版本号让蒙皮与顶点上传每帧只发生一次。
    /// </summary>
    private int _poseVersion;

    public SceneRenderer(GraphicsDevice device, StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(document);

        _device = device;
        _document = document;

        (_vertexShader, _inputLayout) = ShaderLibrary.CreateVertexShader(
            device.Device,
            ShaderFile,
            "VSMain",
            "vs_5_0",
            InputElements);
        _pixelShader = ShaderLibrary.CreatePixelShader(device.Device, ShaderFile, "PSMain", "ps_5_0");
        _constantBuffer = device.Device.CreateBuffer<ModelConstants>(
            new[] { default(ModelConstants) },
            BindFlags.ConstantBuffer);

        _textures = new ID3D11ShaderResourceView?[document.Textures.Count];
        for (int i = 0; i < document.Textures.Count; i++)
        {
            _textures[i] = TryCreateTextureView(document.Textures[i]);
        }

        _subModelSelection = new int[document.BodyParts.Count];
        _boneMatrices = new Matrix4x4[Math.Max(1, document.Bones.Count)];
        ResetBoneMatrices();

        RebuildGeometry();
    }

    /// <summary>当前可见网格的三角形总数。</summary>
    public int TriangleCount { get; private set; }

    public StudioModelDocument Document => _document;

    /// <summary>
    /// 按玩家颜色重映射全部纹理：调色板索引在 <paramref name="topColor"/> 与 <paramref name="bottomColor"/>
    /// 之间的颜色做线性渐变。两者为 0 时恢复原调色板。
    /// </summary>
    public void SetColormap(int topColor, int bottomColor)
    {
        if (topColor == _topColor && bottomColor == _bottomColor)
        {
            return;
        }

        _topColor = topColor;
        _bottomColor = bottomColor;
        ReloadTextures();
    }

    /// <summary>重新上传全部纹理；纹理像素或标志变化后调用。</summary>
    public void ReloadTextures()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        for (int i = 0; i < _textures.Length && i < _document.Textures.Count; i++)
        {
            _textures[i]?.Dispose();
            _textures[i] = TryCreateTextureView(_document.Textures[i]);
        }
    }

    /// <summary>
    /// 只重传指定纹理。编辑单张纹理时比 <see cref="ReloadTextures"/> 少做
    /// “其余纹理的转换 + GPU 上传”，大模型上差距与纹理数量成正比。
    /// </summary>
    public void ReloadTextures(IReadOnlyCollection<int> textureIndices)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(textureIndices);

        foreach (int i in textureIndices)
        {
            if ((uint)i >= (uint)_textures.Length || i >= _document.Textures.Count)
            {
                continue;
            }

            _textures[i]?.Dispose();
            _textures[i] = TryCreateTextureView(_document.Textures[i]);
        }
    }

    /// <summary>按当前身体部件选择重建几何；顶点、法线或网格数据变化后调用。</summary>
    public void RebuildGeometry()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ClearBatches();

        int triangleCount = 0;

        for (int partIndex = 0; partIndex < _document.BodyParts.Count; partIndex++)
        {
            var bodyPart = _document.BodyParts[partIndex];
            if (bodyPart.SubModels.Count == 0)
            {
                continue;
            }

            int selection = Math.Clamp(_subModelSelection[partIndex], 0, bodyPart.SubModels.Count - 1);
            var subModel = bodyPart.SubModels[selection];

            foreach (var mesh in subModel.Meshes)
            {
                var decoded = TriangleDecoder.Decode(subModel, mesh);
                if (decoded.TriangleCount == 0)
                {
                    continue;
                }

                var batch = CreateBatch(decoded, ResolveTextureIndex(mesh.SkinRef));
                triangleCount += batch.TriangleCount;

                var flags = GetTextureFlags(batch.TextureIndex);
                if ((flags & StudioTextureFlags.Additive) != 0)
                {
                    _additiveBatches.Add(batch);
                }
                else if ((flags & StudioTextureFlags.Masked) != 0)
                {
                    _maskedBatches.Add(batch);
                }
                else
                {
                    _opaqueBatches.Add(batch);
                }
            }
        }

        TriangleCount = triangleCount;
    }

    /// <summary>替换单张纹理；像素、调色板或标志变化后调用。</summary>
    public void UpdateTexture(int textureIndex, TextureImage image)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if ((uint)textureIndex >= (uint)_textures.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(textureIndex));
        }

        _textures[textureIndex]?.Dispose();
        _textures[textureIndex] = CreateTextureView(image);
    }

    /// <summary>设置皮肤族；超出范围时忽略。</summary>
    public void SetSkin(int skinIndex)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_document.SkinFamilies.Count == 0)
        {
            return;
        }

        int clamped = Math.Clamp(skinIndex, 0, _document.SkinFamilies.Count - 1);
        if (clamped == _skinIndex)
        {
            return;
        }

        _skinIndex = clamped;
        RebuildGeometry();
    }

    /// <summary>切换某身体部件的子模型；超出范围时忽略。</summary>
    public void SetBodyPartSubModel(int bodyPartIndex, int subModelIndex)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if ((uint)bodyPartIndex >= (uint)_document.BodyParts.Count)
        {
            return;
        }

        var bodyPart = _document.BodyParts[bodyPartIndex];
        if (bodyPart.SubModels.Count == 0)
        {
            return;
        }

        int clamped = Math.Clamp(subModelIndex, 0, bodyPart.SubModels.Count - 1);
        if (_subModelSelection[bodyPartIndex] == clamped)
        {
            return;
        }

        _subModelSelection[bodyPartIndex] = clamped;
        RebuildGeometry();
    }

    /// <summary>每帧设置模型空间骨骼矩阵；数量不足的部分保持单位矩阵。</summary>
    public void SetPose(ReadOnlySpan<Matrix4x4> boneMatrices)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        int count = Math.Min(boneMatrices.Length, _boneMatrices.Length);
        boneMatrices[..count].CopyTo(_boneMatrices);
        for (int i = count; i < _boneMatrices.Length; i++)
        {
            _boneMatrices[i] = Matrix4x4.Identity;
        }

        // 新姿态使所有批次已上传的顶点过期。
        _poseVersion++;
    }

    /// <summary>
    /// 设置模型整体偏移（GoldSrc 模型空间）。
    /// 序列动画把原点放在身体中心，需要按序列包围盒把脚底移到地面。
    /// </summary>
    public void SetModelOffset(Vector3 offset)
    {
        _modelOffset = offset;
    }

    /// <summary>绘制一帧并呈递；设备失效时返回 <see langword="false"/>。</summary>
    public bool Render(SwapChainTarget target, in RenderSettings settings, in CameraState camera)
    {
        ArgumentNullException.ThrowIfNull(target);
        ObjectDisposedException.ThrowIf(_disposed, this);

        target.Clear(new Color4(
            settings.Background.X,
            settings.Background.Y,
            settings.Background.Z,
            settings.Background.W));
        Draw(target, settings, camera);
        return target.Present();
    }

    /// <summary>
    /// 绘制模型与投影阴影，不清屏也不呈递；供调用方插入背景、地面与其他辅助对象。
    /// </summary>
    public void Draw(SwapChainTarget target, in RenderSettings settings, in CameraState camera)
    {
        ArgumentNullException.ThrowIfNull(target);
        ObjectDisposedException.ThrowIf(_disposed, this);

        var context = _device.Context;
        context.IASetInputLayout(_inputLayout);
        context.VSSetShader(_vertexShader);
        context.VSSetConstantBuffer(0, _constantBuffer);
        context.PSSetShader(_pixelShader);
        context.PSSetConstantBuffer(0, _constantBuffer);
        context.PSSetSampler(0, _device.States.LinearWrap);
        context.IASetPrimitiveTopology(Vortice.Direct3D.PrimitiveTopology.TriangleList);

        var aspect = target.PixelHeight > 0 ? (float)target.PixelWidth / target.PixelHeight : 1f;
        var view = camera.CreateViewMatrix();
        var viewProjection = view * camera.CreateProjectionMatrix(aspect);
        // 模型偏移在镜像之前施加，镜像时随之翻转。
        var world = Matrix4x4.CreateTranslation(_modelOffset)
            * HelperGeometry.CreateMirror(settings.MirrorX, settings.MirrorY, settings.MirrorZ);
        var worldViewProjection = world * viewProjection;

        var frame = new ModelConstants
        {
            WorldViewProjection = Matrix4x4.Transpose(worldViewProjection),
            LightDirection = new Vector4(settings.LightDirection, 0f),
            LightColor = new Vector4(settings.LightColor, 0f),
            AmbientColor = new Vector4(settings.AmbientColor, 0f),
            CameraPosition = new Vector4(camera.GetEyePosition(), 1f),
            WorldView = Matrix4x4.Transpose(world * view),
        };

        float opacity = Math.Clamp(settings.Opacity, 0f, 1f);
        bool wireframe = settings.Mode == RenderMode.Wireframe;

        foreach (var batch in _opaqueBatches)
        {
            DrawBatch(context, batch, settings, frame, wireframe, opacity, blendAdditive: false);
        }

        foreach (var batch in _maskedBatches)
        {
            DrawBatch(context, batch, settings, frame, wireframe, opacity, blendAdditive: false);
        }

        // 加法混合最后绘制，只读深度，避免互相遮挡。
        context.OMSetDepthStencilState(_device.States.DepthReadOnly);
        context.OMSetBlendState(_device.States.AdditiveBlend);
        foreach (var batch in _additiveBatches)
        {
            DrawBatch(context, batch, settings, frame, wireframe, opacity, blendAdditive: true);
        }

        if (settings.WireframeOverlay && !wireframe)
        {
            context.RSSetState(settings.CullBackfaces
                ? _device.States.WireframeCull
                : _device.States.WireframeNoCull);
            context.OMSetDepthStencilState(_device.States.DepthReadOnly);
            context.OMSetBlendState(_device.States.OpaqueBlend);
            var overlay = frame;
            overlay.Options = new Vector4(0f, 1f, 1f, 0f);
            overlay.AmbientColor = new Vector4(0.85f, 0.85f, 0.85f, 0f);
            overlay.LightColor = Vector4.Zero;

            foreach (var batch in _opaqueBatches)
            {
                DrawPrepared(context, batch, overlay);
            }

            foreach (var batch in _maskedBatches)
            {
                DrawPrepared(context, batch, overlay);
            }
        }

        if (settings.ShowShadows)
        {
            DrawShadow(context, settings, viewProjection, world, opacity);
        }
    }

    /// <summary>沿光照方向把当前姿态的网格投影到地面，作为原始阴影。</summary>
    private void DrawShadow(
        ID3D11DeviceContext context,
        in RenderSettings settings,
        Matrix4x4 viewProjection,
        Matrix4x4 world,
        float opacity)
    {
        float height = settings.FixShadowZFighting ? 1.5f : 0.5f;
        var projection = HelperGeometry.CreateShadowProjection(settings.LightDirection, height);
        var shadowWorldViewProjection = world * projection * viewProjection;

        float alpha = Math.Clamp(settings.ShadowOpacity, 0f, 1f) * opacity * 0.5f;
        var constants = new ModelConstants
        {
            WorldViewProjection = Matrix4x4.Transpose(shadowWorldViewProjection),
            LightDirection = Vector4.Zero,
            LightColor = Vector4.Zero,
            AmbientColor = Vector4.Zero,
            Options = new Vector4(0f, 1f, alpha, 0f),
            CameraPosition = Vector4.Zero,
        };

        context.RSSetState(_device.States.SolidNoCull);
        context.OMSetDepthStencilState(_device.States.DepthReadOnly);
        context.OMSetBlendState(_device.States.AlphaBlend);

        foreach (var batch in _opaqueBatches)
        {
            DrawPrepared(context, batch, constants);
        }

        foreach (var batch in _maskedBatches)
        {
            DrawPrepared(context, batch, constants);
        }
    }

    private void DrawBatch(
        ID3D11DeviceContext context,
        MeshBatch batch,
        in RenderSettings settings,
        ModelConstants frame,
        bool wireframe,
        float opacity,
        bool blendAdditive)
    {
        context.RSSetState(settings.CullBackfaces
            ? (wireframe ? _device.States.WireframeCull : _device.States.SolidCull)
            : (wireframe ? _device.States.WireframeNoCull : _device.States.SolidNoCull));

        bool transparent = opacity < 0.999f;
        context.OMSetBlendState(
            blendAdditive ? _device.States.AdditiveBlend
            : transparent ? _device.States.AlphaBlend
            : _device.States.OpaqueBlend);
        context.OMSetDepthStencilState(
            blendAdditive || transparent || wireframe
                ? _device.States.DepthReadOnly
                : _device.States.DepthDefault);

        bool useTexture = settings.Mode == RenderMode.TextureShaded && batch.TextureIndex >= 0;
        bool flatShade = wireframe || settings.Mode == RenderMode.FlatShaded;
        // FLATSHADE / FULLBRIGHT 是贴图标记，只在真正采样该贴图时生效。
        bool flatShadeTexture = useTexture && batch.FitsFlatShade;
        bool fullBrightTexture = useTexture && batch.FullBright;
        float alphaTest = batch.Masked ? 0.5f : 0f;

        frame.Options = new Vector4(useTexture ? 1f : 0f, flatShade ? 1f : 0f, opacity, alphaTest);
        frame.ChromeOptions = new Vector4(
            batch.Chrome ? 1f : 0f,
            flatShadeTexture ? 1f : 0f,
            fullBrightTexture ? 1f : 0f,
            0f);
        DrawPrepared(context, batch, frame);
    }

    private void DrawPrepared(
        ID3D11DeviceContext context,
        MeshBatch batch,
        ModelConstants constants)
    {
        // 同一帧内批次会被绘制多次（主绘制 / 线框叠加 / 阴影），
        // 蒙皮与顶点上传只在姿态变化后的第一次发生时进行。
        if (batch.UploadedPoseVersion != _poseVersion)
        {
            SkinBatch(batch);
            context.UpdateSubresource(batch.SkinnedVertices, batch.VertexBuffer);
            batch.UploadedPoseVersion = _poseVersion;
        }

        context.UpdateSubresource(in constants, _constantBuffer);
        context.IASetVertexBuffer(0, batch.VertexBuffer, PackedVertex.SizeInBytes, 0);
        context.IASetIndexBuffer(batch.IndexBuffer, Format.R32_UInt, 0);
        var view = constants.Options.X > 0.5f && batch.TextureIndex >= 0
            ? _textures[batch.TextureIndex]
            : null;
        context.PSSetShaderResource(0, view!);
        context.DrawIndexed((uint)batch.IndexCount, 0, 0);
    }

    /// <summary>按当前骨骼矩阵把基础顶点变换到模型空间，写入可上传的顶点数组。</summary>
    private void SkinBatch(MeshBatch batch)
        => Skinner.Skin(batch.SourceVertices, batch.SkinnedVertices, _boneMatrices, batch.UvScale);

    private MeshBatch CreateBatch(DecodedMesh mesh, int textureIndex)
    {
        var texture = (uint)textureIndex < (uint)_document.Textures.Count
            ? _document.Textures[textureIndex]
            : null;

        float scaleX = texture is { Width: > 0 } ? 1f / texture.Width : 1f;
        float scaleY = texture is { Height: > 0 } ? 1f / texture.Height : 1f;

        var source = mesh.Vertices;
        var skinned = new PackedVertex[source.Length];
        var uvScale = new Vector2(scaleX, scaleY);
        for (int i = 0; i < source.Length; i++)
        {
            var vertex = source[i];
            skinned[i] = new PackedVertex(
                vertex.Position,
                vertex.Normal,
                new Vector2(vertex.TexCoord.X * scaleX, vertex.TexCoord.Y * scaleY));
        }

        var device = _device.Device;
        return new MeshBatch
        {
            SourceVertices = source,
            SkinnedVertices = skinned,
            UvScale = uvScale,
            VertexBuffer = device.CreateBuffer<PackedVertex>(skinned, BindFlags.VertexBuffer),
            IndexBuffer = device.CreateBuffer<uint>(mesh.Indices, BindFlags.IndexBuffer),
            IndexCount = mesh.Indices.Length,
            TextureIndex = (uint)textureIndex < (uint)_textures.Length && _textures[textureIndex] is not null
                ? textureIndex
                : -1,
            Masked = texture is not null && (texture.Flags & StudioTextureFlags.Masked) != 0,
            Chrome = texture is not null && (texture.Flags & StudioTextureFlags.Chrome) != 0,
            FitsFlatShade = texture is not null && (texture.Flags & StudioTextureFlags.FlatShade) != 0,
            FullBright = texture is not null && (texture.Flags & StudioTextureFlags.FullBright) != 0,
        };
    }

    private int ResolveTextureIndex(int skinRef)
    {
        if (_document.SkinFamilies.Count == 0)
        {
            return skinRef;
        }

        var family = _document.SkinFamilies[Math.Clamp(_skinIndex, 0, _document.SkinFamilies.Count - 1)];
        if ((uint)skinRef >= (uint)family.TextureIndices.Count)
        {
            return skinRef;
        }

        int index = family.TextureIndices[skinRef];
        return (uint)index < (uint)_document.Textures.Count ? index : -1;
    }

    private StudioTextureFlags GetTextureFlags(int textureIndex)
        => (uint)textureIndex < (uint)_document.Textures.Count
            ? _document.Textures[textureIndex].Flags
            : StudioTextureFlags.None;

    private ID3D11ShaderResourceView? TryCreateTextureView(StudioTexture texture)
    {
        try
        {
            return CreateTextureView(TextureConverter.Convert(texture, _topColor, _bottomColor));
        }
        catch (Exception)
        {
            // 单张纹理损坏不应阻止模型显示；对应网格回退为无纹理。
            return null;
        }
    }

    private ID3D11ShaderResourceView CreateTextureView(TextureImage image)
        => TextureFactory.Create(_device.Device, _device.Context, image);

    private void ResetBoneMatrices()
    {
        Array.Fill(_boneMatrices, Matrix4x4.Identity);
    }

    private void ClearBatches()
    {
        DisposeBatches(_additiveBatches);
        DisposeBatches(_maskedBatches);
        DisposeBatches(_opaqueBatches);
    }

    private static void DisposeBatches(List<MeshBatch> batches)
    {
        foreach (var batch in batches)
        {
            batch.Dispose();
        }

        batches.Clear();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        ClearBatches();

        foreach (var texture in _textures)
        {
            texture?.Dispose();
        }

        _constantBuffer.Dispose();
        _inputLayout.Dispose();
        _pixelShader.Dispose();
        _vertexShader.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ModelConstants
    {
        public Matrix4x4 WorldViewProjection;
        public Vector4 LightDirection;
        public Vector4 LightColor;
        public Vector4 AmbientColor;
        public Vector4 Options;
        public Vector4 CameraPosition;
        public Matrix4x4 WorldView;
        public Vector4 ChromeOptions;
    }

    private sealed class MeshBatch : IDisposable
    {
        public required ModelVertex[] SourceVertices { get; init; }

        public required PackedVertex[] SkinnedVertices { get; init; }

        /// <summary>纹素坐标除以纹理尺寸后的缩放，蒙皮时与创建时共用，避免两者不一致。</summary>
        public required Vector2 UvScale { get; init; }

        public required ID3D11Buffer VertexBuffer { get; init; }

        public required ID3D11Buffer IndexBuffer { get; init; }

        public required int IndexCount { get; init; }

        public required int TextureIndex { get; init; }

        public required bool Masked { get; init; }

        /// <summary>铬面纹理：UV 由视线相关的球面映射在像素着色器中生成。</summary>
        public required bool Chrome { get; init; }

        public required bool FitsFlatShade { get; init; }

        /// <summary>FULLBRIGHT 纹理：不参与光照，直接输出纹理颜色。</summary>
        public required bool FullBright { get; init; }

        /// <summary>已上传顶点对应的姿态版本；与渲染器的当前版本不一致时需要重新蒙皮。</summary>
        public int UploadedPoseVersion { get; set; } = -1;

        public int TriangleCount => IndexCount / 3;

        public void Dispose()
        {
            IndexBuffer.Dispose();
            VertexBuffer.Dispose();
        }
    }
}

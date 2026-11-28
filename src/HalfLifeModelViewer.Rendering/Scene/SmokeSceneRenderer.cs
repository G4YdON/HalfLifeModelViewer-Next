using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace HalfLifeModelViewer.Rendering;

/// <summary>
/// WP3 的冒烟场景：世界坐标轴、地面网格与测试立方体。
/// 用于验证设备、交换链、DPI 缩放、MSAA 与相机，WP4 的模型渲染器完成后本类仅保留为调试用途。
/// </summary>
public sealed class SmokeSceneRenderer : IDisposable
{
    private const string ShaderFile = "Color.hlsl";

    private static readonly InputElementDescription[] InputElements =
    [
        new("POSITION", 0, Format.R32G32B32_Float, 0, 0),
        new("COLOR", 0, Format.R32G32B32A32_Float, 12, 0),
    ];

    private readonly GraphicsDevice _device;
    private readonly ID3D11VertexShader _vertexShader;
    private readonly ID3D11PixelShader _pixelShader;
    private readonly ID3D11InputLayout _inputLayout;
    private readonly ID3D11Buffer _constantBuffer;

    private readonly ID3D11Buffer _lineVertexBuffer;
    private readonly ID3D11Buffer _lineIndexBuffer;
    private readonly int _lineIndexCount;

    private readonly ID3D11Buffer _triangleVertexBuffer;
    private readonly ID3D11Buffer _triangleIndexBuffer;
    private readonly int _triangleIndexCount;

    private bool _disposed;

    public SmokeSceneRenderer(GraphicsDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        _device = device;

        (_vertexShader, _inputLayout) = ShaderLibrary.CreateVertexShader(
            device.Device,
            ShaderFile,
            "VSMain",
            "vs_5_0",
            InputElements);
        _pixelShader = ShaderLibrary.CreatePixelShader(device.Device, ShaderFile, "PSMain", "ps_5_0");
        _constantBuffer = device.Device.CreateBuffer(
            new[] { Matrix4x4.Identity },
            BindFlags.ConstantBuffer,
            ResourceUsage.Default,
            CpuAccessFlags.None,
            ResourceOptionFlags.None,
            0,
            0);

        var (lineVertices, lineIndices) = BuildReferenceGeometry();
        _lineVertexBuffer = device.Device.CreateBuffer<SmokeVertex>(lineVertices, BindFlags.VertexBuffer);
        _lineIndexBuffer = device.Device.CreateBuffer<uint>(lineIndices, BindFlags.IndexBuffer);
        _lineIndexCount = lineIndices.Length;

        var (cubeVertices, cubeIndices) = BuildTestCube();
        _triangleVertexBuffer = device.Device.CreateBuffer<SmokeVertex>(cubeVertices, BindFlags.VertexBuffer);
        _triangleIndexBuffer = device.Device.CreateBuffer<uint>(cubeIndices, BindFlags.IndexBuffer);
        _triangleIndexCount = cubeIndices.Length;
    }

    /// <summary>显示世界坐标轴与地面网格。</summary>
    public bool ShowReferenceGeometry { get; set; } = true;

    /// <summary>显示测试立方体。</summary>
    public bool ShowTestCube { get; set; } = true;

    /// <summary>线框模式。</summary>
    public bool Wireframe { get; set; }

    public Color4 Background { get; set; } = new(0.11f, 0.13f, 0.17f, 1f);

    /// <summary>绘制一帧并呈递；设备失效时返回 <see langword="false"/>。</summary>
    public bool Render(SwapChainTarget target, in CameraState camera)
    {
        ArgumentNullException.ThrowIfNull(target);
        ObjectDisposedException.ThrowIf(_disposed, this);

        target.Clear(Background);

        var context = _device.Context;
        context.IASetInputLayout(_inputLayout);
        context.VSSetShader(_vertexShader);
        context.PSSetShader(_pixelShader);
        context.VSSetConstantBuffer(0, _constantBuffer);
        context.OMSetDepthStencilState(_device.States.DepthDefault);
        context.RSSetState(Wireframe ? _device.States.WireframeNoCull : _device.States.SolidNoCull);

        var aspect = target.PixelHeight > 0 ? (float)target.PixelWidth / target.PixelHeight : 1f;
        var viewProjection = camera.CreateViewMatrix() * camera.CreateProjectionMatrix(aspect);
        var constants = Matrix4x4.Transpose(viewProjection);
        context.UpdateSubresource(in constants, _constantBuffer);

        if (ShowReferenceGeometry)
        {
            context.IASetPrimitiveTopology(PrimitiveTopology.LineList);
            context.IASetVertexBuffer(0, _lineVertexBuffer, SmokeVertex.SizeInBytes, 0);
            context.IASetIndexBuffer(_lineIndexBuffer, Format.R32_UInt, 0);
            context.DrawIndexed((uint)_lineIndexCount, 0, 0);
        }

        if (ShowTestCube)
        {
            context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
            context.IASetVertexBuffer(0, _triangleVertexBuffer, SmokeVertex.SizeInBytes, 0);
            context.IASetIndexBuffer(_triangleIndexBuffer, Format.R32_UInt, 0);
            context.DrawIndexed((uint)_triangleIndexCount, 0, 0);
        }

        return target.Present();
    }

    /// <summary>坐标轴 + 地面网格，线段列表。</summary>
    private static (SmokeVertex[] Vertices, uint[] Indices) BuildReferenceGeometry()
    {
        var vertices = new List<SmokeVertex>(512);
        var indices = new List<uint>(768);

        var axisX = new Vector4(0.95f, 0.32f, 0.32f, 1f);
        var axisY = new Vector4(0.42f, 0.95f, 0.42f, 1f);
        var axisZ = new Vector4(0.42f, 0.62f, 1f, 1f);
        var grid = new Vector4(0.35f, 0.37f, 0.42f, 1f);
        var gridCenter = new Vector4(0.55f, 0.57f, 0.62f, 1f);

        const float extent = 256f;
        const float step = 32f;
        for (var offset = -extent; offset <= extent; offset += step)
        {
            var color = MathF.Abs(offset) < 0.5f ? gridCenter : grid;
            AddLine(vertices, indices, new Vector3(offset, 0f, -extent), new Vector3(offset, 0f, extent), color);
            AddLine(vertices, indices, new Vector3(-extent, 0f, offset), new Vector3(extent, 0f, offset), color);
        }

        // GoldSrc 转换后：模型 X 向前对应 D3D +Z，模型 Z 向上对应 D3D +Y。
        AddLine(vertices, indices, Vector3.Zero, new Vector3(0f, 0f, 64f), axisZ);
        AddLine(vertices, indices, Vector3.Zero, new Vector3(0f, 64f, 0f), axisY);
        AddLine(vertices, indices, Vector3.Zero, new Vector3(64f, 0f, 0f), axisX);

        return (vertices.ToArray(), indices.ToArray());
    }

    private static void AddLine(
        List<SmokeVertex> vertices,
        List<uint> indices,
        Vector3 from,
        Vector3 to,
        Vector4 color)
    {
        indices.Add((uint)vertices.Count);
        vertices.Add(new SmokeVertex(from, color));
        indices.Add((uint)vertices.Count);
        vertices.Add(new SmokeVertex(to, color));
    }

    /// <summary>边长 32 的立方体，底面贴合地面，每个面单独着色。</summary>
    private static (SmokeVertex[] Vertices, uint[] Indices) BuildTestCube()
    {
        const float half = 16f;
        var faces = new (Vector3 Normal, Vector3 A, Vector3 B, Vector3 C, Vector3 D, Vector4 Color)[]
        {
            (new Vector3(0f, 0f, -1f), new(-half, 0f, -half), new(-half, 32f, -half), new(half, 32f, -half), new(half, 0f, -half), new(0.85f, 0.45f, 0.30f, 1f)),
            (new Vector3(0f, 0f, 1f), new(half, 0f, half), new(half, 32f, half), new(-half, 32f, half), new(-half, 0f, half), new(0.30f, 0.55f, 0.85f, 1f)),
            (new Vector3(-1f, 0f, 0f), new(-half, 0f, half), new(-half, 32f, half), new(-half, 32f, -half), new(-half, 0f, -half), new(0.55f, 0.80f, 0.45f, 1f)),
            (new Vector3(1f, 0f, 0f), new(half, 0f, -half), new(half, 32f, -half), new(half, 32f, half), new(half, 0f, half), new(0.85f, 0.75f, 0.35f, 1f)),
            (new Vector3(0f, -1f, 0f), new(-half, 0f, half), new(half, 0f, half), new(half, 0f, -half), new(-half, 0f, -half), new(0.45f, 0.45f, 0.50f, 1f)),
            (new Vector3(0f, 1f, 0f), new(-half, 32f, -half), new(half, 32f, -half), new(half, 32f, half), new(-half, 32f, half), new(0.90f, 0.90f, 0.92f, 1f)),
        };

        var vertices = new SmokeVertex[faces.Length * 4];
        var indices = new uint[faces.Length * 6];
        for (var i = 0; i < faces.Length; i++)
        {
            var face = faces[i];
            var start = i * 4;
            vertices[start + 0] = new SmokeVertex(face.A, face.Color);
            vertices[start + 1] = new SmokeVertex(face.B, face.Color);
            vertices[start + 2] = new SmokeVertex(face.C, face.Color);
            vertices[start + 3] = new SmokeVertex(face.D, face.Color);

            var indexStart = i * 6;
            indices[indexStart + 0] = (uint)(start + 0);
            indices[indexStart + 1] = (uint)(start + 1);
            indices[indexStart + 2] = (uint)(start + 2);
            indices[indexStart + 3] = (uint)(start + 0);
            indices[indexStart + 4] = (uint)(start + 2);
            indices[indexStart + 5] = (uint)(start + 3);
        }

        return (vertices, indices);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _triangleIndexBuffer.Dispose();
        _triangleVertexBuffer.Dispose();
        _lineIndexBuffer.Dispose();
        _lineVertexBuffer.Dispose();
        _constantBuffer.Dispose();
        _inputLayout.Dispose();
        _pixelShader.Dispose();
        _vertexShader.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct SmokeVertex
    {
        public const int SizeInBytes = 28;

        public SmokeVertex(Vector3 position, Vector4 color)
        {
            Position = position;
            Color = color;
        }

        public readonly Vector3 Position;

        public readonly Vector4 Color;
    }
}

using System.Numerics;
using System.Runtime.InteropServices;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Core.Textures;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace HalfLifeModelViewer.Rendering;

/// <summary>
/// 场景辅助对象：背景图、地面、坐标轴、骨骼、附件、碰撞盒、包围盒、裁剪盒、
/// 视点、法线、玩家碰撞盒、准星、参考线与越界区域。
/// 每个开关独立生效；3D 辅助线不写深度，避免遮挡模型。
/// </summary>
public sealed class SceneHelperRenderer : IDisposable
{
    private const string ShaderFile = "Helper.hlsl";
    private const float GroundExtent = 2048f;
    private const int InitialLineCapacity = 4096;

    private static readonly InputElementDescription[] LineElements =
    [
        new("POSITION", 0, Format.R32G32B32_Float, 0, 0),
        new("COLOR", 0, Format.R32G32B32A32_Float, 12, 0),
    ];

    private static readonly InputElementDescription[] TexturedElements =
    [
        new("POSITION", 0, Format.R32G32B32_Float, 0, 0),
        new("TEXCOORD", 0, Format.R32G32_Float, 12, 0),
    ];

    private static readonly Vector4 AxisXColor = new(0.95f, 0.32f, 0.32f, 1f);
    private static readonly Vector4 AxisYColor = new(0.42f, 0.95f, 0.42f, 1f);
    private static readonly Vector4 AxisZColor = new(0.42f, 0.62f, 1f, 1f);
    private static readonly Vector4 BoneColor = new(1f, 0.65f, 0f, 1f);
    private static readonly Vector4 RootBoneColor = new(0.9f, 0.15f, 0.15f, 1f);
    private static readonly Vector4 ControllerColor = new(0.72f, 0.55f, 1f, 1f);
    private static readonly Vector4 AttachmentColor = new(1f, 0.2f, 0.85f, 1f);
    private static readonly Vector4 HitboxColor = new(1f, 0.55f, 0.1f, 0.9f);

    /// <summary>Structure 页单独选中的条目使用的高亮色；与橙/品红/紫等基础色都区分得开。</summary>
    private static readonly Vector4 HighlightColor = new(0.2f, 1f, 1f, 1f);
    private static readonly Vector4 BoundingBoxColor = new(0.4f, 0.8f, 1f, 0.9f);
    private static readonly Vector4 ClippingBoxColor = new(1f, 0.45f, 0f, 0.9f);
    private static readonly Vector4 EyePositionColor = new(1f, 0f, 1f, 1f);
    private static readonly Vector4 NormalColor = new(0.7f, 0.95f, 0.3f, 1f);
    private static readonly Vector4 PlayerBoxColor = new(0.3f, 1f, 0.9f, 0.9f);
    private static readonly Vector4 ReferenceLineColor = new(0.85f, 0.85f, 0.9f, 0.7f);
    private static readonly Vector4 CrosshairColor = new(1f, 1f, 1f, 0.9f);
    private static readonly Vector4 OutOfBoundsColor = new(0f, 0f, 0f, 0.45f);

    private readonly GraphicsDevice _device;
    private readonly StudioModelDocument _document;
    private readonly ID3D11VertexShader _lineVertexShader;
    private readonly ID3D11PixelShader _linePixelShader;
    private readonly ID3D11VertexShader _texturedVertexShader;
    private readonly ID3D11PixelShader _texturedPixelShader;
    private readonly ID3D11InputLayout _lineLayout;
    private readonly ID3D11InputLayout _texturedLayout;
    private readonly ID3D11Buffer _constantBuffer;

    private readonly ID3D11Buffer _groundVertexBuffer;
    private readonly ID3D11Buffer _groundIndexBuffer;
    private readonly ID3D11ShaderResourceView _groundTexture;
    private readonly ID3D11Buffer _backgroundVertexBuffer;
    private readonly ID3D11Buffer _backgroundIndexBuffer;

    private readonly List<LineVertex> _alwaysVisibleLines = [];
    private readonly List<LineVertex> _depthTestedLines = [];
    private readonly List<LineVertex> _overlayLines = [];
    private readonly List<LineVertex> _overlayTriangles = [];
    private readonly Matrix4x4[] _boneMatrices;
    private readonly int[] _subModelSelection;

    private ID3D11Buffer? _lineBuffer;
    private int _lineCapacity;
    private ID3D11Buffer? _overlayBuffer;
    private int _overlayCapacity;
    private ID3D11ShaderResourceView? _backgroundTexture;
    private int _backgroundWidth;
    private int _backgroundHeight;
    private Vector3 _modelOffset;
    private bool _disposed;

    public SceneHelperRenderer(GraphicsDevice device, StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(document);

        _device = device;
        _document = document;

        (_lineVertexShader, _lineLayout) = ShaderLibrary.CreateVertexShader(
            device.Device,
            ShaderFile,
            "VSLine",
            "vs_5_0",
            LineElements);
        _linePixelShader = ShaderLibrary.CreatePixelShader(device.Device, ShaderFile, "PSLine", "ps_5_0");
        (_texturedVertexShader, _texturedLayout) = ShaderLibrary.CreateVertexShader(
            device.Device,
            ShaderFile,
            "VSTextured",
            "vs_5_0",
            TexturedElements);
        _texturedPixelShader = ShaderLibrary.CreatePixelShader(device.Device, ShaderFile, "PSTextured", "ps_5_0");
        _constantBuffer = device.Device.CreateBuffer<HelperConstants>(
            new[] { default(HelperConstants) },
            BindFlags.ConstantBuffer);

        (_groundVertexBuffer, _groundIndexBuffer) = CreateGroundGeometry(device);
        _groundTexture = TextureFactory.Create(device.Device, device.Context, CreateGroundImage());
        (_backgroundVertexBuffer, _backgroundIndexBuffer) = CreateBackgroundGeometry(device);

        _boneMatrices = new Matrix4x4[Math.Max(1, document.Bones.Count)];
        _subModelSelection = new int[document.BodyParts.Count];
        Array.Fill(_boneMatrices, Matrix4x4.Identity);
    }

    /// <summary>设置骨骼矩阵；与 <see cref="SceneRenderer"/> 使用同一组数据。</summary>
    public void SetPose(ReadOnlySpan<Matrix4x4> boneMatrices)
    {
        int count = Math.Min(boneMatrices.Length, _boneMatrices.Length);
        boneMatrices[..count].CopyTo(_boneMatrices);
        for (int i = count; i < _boneMatrices.Length; i++)
        {
            _boneMatrices[i] = Matrix4x4.Identity;
        }
    }

    /// <summary>切换某身体部件的子模型，使法线辅助与可见网格一致。</summary>
    public void SetBodyPartSubModel(int bodyPartIndex, int subModelIndex)
    {
        if ((uint)bodyPartIndex >= (uint)_document.BodyParts.Count)
        {
            return;
        }

        int count = _document.BodyParts[bodyPartIndex].SubModels.Count;
        if (count > 0)
        {
            _subModelSelection[bodyPartIndex] = Math.Clamp(subModelIndex, 0, count - 1);
        }
    }

    /// <summary>设置模型整体偏移（GoldSrc 模型空间），使骨骼、附件与碰撞盒跟随模型。</summary>
    public void SetModelOffset(Vector3 offset)
    {
        _modelOffset = offset;
    }

    /// <summary>设置背景图；传 <see langword="null"/> 清除。</summary>
    public void SetBackgroundImage(TextureImage? image)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _backgroundTexture?.Dispose();
        _backgroundTexture = null;
        _backgroundWidth = 0;
        _backgroundHeight = 0;

        if (image is { Width: > 0, Height: > 0 } value)
        {
            _backgroundTexture = TextureFactory.Create(_device.Device, _device.Context, value, generateMipmaps: false);
            _backgroundWidth = value.Width;
            _backgroundHeight = value.Height;
        }
    }

    /// <summary>绘制背景图，在清屏之后、模型之前调用；没有设置背景图时什么也不画。</summary>
    public void DrawBackground(SwapChainTarget target)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(target);

        if (_backgroundTexture is null)
        {
            return;
        }

        float viewportAspect = target.PixelHeight > 0
            ? (float)target.PixelWidth / target.PixelHeight
            : 1f;
        float imageAspect = _backgroundWidth / (float)_backgroundHeight;

        float halfWidth = 1f;
        float halfHeight = 1f;
        if (viewportAspect >= imageAspect)
        {
            halfWidth = imageAspect / viewportAspect;
        }
        else
        {
            halfHeight = viewportAspect / imageAspect;
        }

        var vertices = new[]
        {
            new TexturedVertex(new Vector3(-halfWidth, -halfHeight, 0f), new Vector2(0f, 1f)),
            new TexturedVertex(new Vector3(halfWidth, -halfHeight, 0f), new Vector2(1f, 1f)),
            new TexturedVertex(new Vector3(halfWidth, halfHeight, 0f), new Vector2(1f, 0f)),
            new TexturedVertex(new Vector3(-halfWidth, halfHeight, 0f), new Vector2(0f, 0f)),
        };

        var context = _device.Context;
        context.UpdateSubresource(vertices, _backgroundVertexBuffer);

        var constants = new HelperConstants
        {
            ViewProjection = Matrix4x4.Identity,
            Color = Vector4.One,
            Options = new Vector4(1f, 0f, 0f, 0f),
        };

        ApplyTexturedPipeline(context, constants, _backgroundTexture, _device.States.LinearClamp);
        context.OMSetDepthStencilState(_device.States.DepthNone);
        context.OMSetBlendState(_device.States.OpaqueBlend);
        context.IASetVertexBuffer(0, _backgroundVertexBuffer, TexturedVertex.SizeInBytes, 0);
        context.IASetIndexBuffer(_backgroundIndexBuffer, Format.R32_UInt, 0);
        context.DrawIndexed(6, 0, 0);
    }

    /// <summary>绘制地面，在模型之前调用，使模型正确遮挡地面。</summary>
    public void DrawGround(SwapChainTarget target, in RenderSettings settings, in CameraState camera)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(target);

        if (!settings.ShowGround)
        {
            return;
        }

        float aspect = target.PixelHeight > 0 ? (float)target.PixelWidth / target.PixelHeight : 1f;
        var viewProjection = camera.CreateViewMatrix() * camera.CreateProjectionMatrix(aspect);
        float tiling = float.IsFinite(settings.GroundTiling) && settings.GroundTiling > 0f
            ? settings.GroundTiling
            : 1f;

        var constants = new HelperConstants
        {
            ViewProjection = Matrix4x4.Transpose(viewProjection),
            Color = new Vector4(0.9f, 0.92f, 1f, 1f),
            Options = new Vector4(tiling, 0f, 0f, 0f),
        };

        var context = _device.Context;
        ApplyTexturedPipeline(context, constants, _groundTexture, _device.States.LinearWrap);
        context.OMSetDepthStencilState(_device.States.DepthDefault);
        context.OMSetBlendState(_device.States.OpaqueBlend);
        context.IASetVertexBuffer(0, _groundVertexBuffer, TexturedVertex.SizeInBytes, 0);
        context.IASetIndexBuffer(_groundIndexBuffer, Format.R32_UInt, 0);
        context.DrawIndexed(6, 0, 0);
    }

    /// <summary>绘制全部 3D 与 2D 辅助对象，在模型之后调用。</summary>
    public void DrawOverlays(SwapChainTarget target, in RenderSettings settings, in CameraState camera)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(target);

        BuildSceneLines(settings);

        float aspect = target.PixelHeight > 0 ? (float)target.PixelWidth / target.PixelHeight : 1f;
        var viewProjection = camera.CreateViewMatrix() * camera.CreateProjectionMatrix(aspect);

        BuildScreenOverlays(target, settings, viewProjection);

        var context = _device.Context;
        context.IASetInputLayout(_lineLayout);
        context.VSSetShader(_lineVertexShader);
        context.PSSetShader(_linePixelShader);
        context.VSSetConstantBuffer(0, _constantBuffer);
        context.PSSetConstantBuffer(0, _constantBuffer);
        context.RSSetState(_device.States.SolidNoCull);
        context.OMSetBlendState(_device.States.AlphaBlend);

        DrawLineList(context, _alwaysVisibleLines, viewProjection, _device.States.DepthNone);
        DrawLineList(context, _depthTestedLines, viewProjection, _device.States.DepthReadOnly);
        DrawLineList(context, _overlayLines, Matrix4x4.Identity, _device.States.DepthNone, alphaBlend: true);
        DrawOverlayTriangles(context);
    }

    private void BuildSceneLines(in RenderSettings settings)
    {
        _alwaysVisibleLines.Clear();
        _depthTestedLines.Clear();

        var mirror = HelperGeometry.CreateMirror(settings.MirrorX, settings.MirrorY, settings.MirrorZ);

        if (settings.ShowAxes)
        {
            AddLine(_alwaysVisibleLines, Vector3.Zero, new Vector3(64f, 0f, 0f), AxisXColor, mirror);
            AddLine(_alwaysVisibleLines, Vector3.Zero, new Vector3(0f, 64f, 0f), AxisYColor, mirror);
            AddLine(_alwaysVisibleLines, Vector3.Zero, new Vector3(0f, 0f, 64f), AxisZColor, mirror);
        }

        if (settings.ShowBones || settings.SelectedBone is not null)
        {
            AddBones(mirror, settings.ShowBones, settings.SelectedBone);
        }

        if (settings.ShowBoneControllers || settings.SelectedBoneController is not null)
        {
            AddBoneControllers(mirror, settings.ShowBoneControllers, settings.SelectedBoneController);
        }

        if (settings.ShowAttachments || settings.SelectedAttachment is not null)
        {
            AddAttachments(mirror, settings.ShowAttachments, settings.SelectedAttachment);
        }

        if (settings.ShowEyePosition)
        {
            AddPointCross(_alwaysVisibleLines, _document.Header.EyePosition, 4f, EyePositionColor, mirror);
        }

        if (settings.ShowHitboxes || settings.SelectedHitbox is not null)
        {
            AddHitboxes(mirror, settings.ShowHitboxes, settings.SelectedHitbox);
        }

        if (settings.ShowBoundingBox)
        {
            AddModelBox(_document.Header.Min, _document.Header.Max, BoundingBoxColor, mirror);
        }

        if (settings.ShowClippingBox)
        {
            AddModelBox(_document.Header.ClipMin, _document.Header.ClipMax, ClippingBoxColor, mirror);
        }

        if (settings.ShowNormals)
        {
            AddNormals(mirror);
        }

        if (settings.ShowPlayerHitbox)
        {
            // 站立状态的标准玩家包围盒，GoldSrc 单位。
            AddModelBox(new Vector3(-16f, -16f, 0f), new Vector3(16f, 16f, 72f), PlayerBoxColor, mirror);
        }
    }

    private void AddBones(Matrix4x4 mirror, bool showAll, int? selected)
    {
        for (int i = 0; i < _document.Bones.Count && i < _boneMatrices.Length; i++)
        {
            bool highlight = selected == i;
            if (!showAll && !highlight)
            {
                continue;
            }

            var bone = _document.Bones[i];
            var position = _boneMatrices[i].Translation + _modelOffset;
            var color = highlight ? HighlightColor : BoneColor;

            if (bone.ParentIndex >= 0 && bone.ParentIndex < _boneMatrices.Length)
            {
                var parent = _boneMatrices[bone.ParentIndex].Translation + _modelOffset;
                AddLine(_alwaysVisibleLines, parent, position, color, mirror);
            }
            else
            {
                AddPointCross(_alwaysVisibleLines, position, 2.5f, highlight ? HighlightColor : RootBoneColor, mirror);
            }

            if (highlight)
            {
                // 选中项再加一个更大的十字，只有一根线时也能在画面里找到。
                AddPointCross(_alwaysVisibleLines, position, 4f, HighlightColor, mirror);
            }
        }
    }

    /// <summary>骨骼控制器的 3D 表示：在被驱动的骨骼处画标记，并与父骨骼相连。</summary>
    private void AddBoneControllers(Matrix4x4 mirror, bool showAll, int? selected)
    {
        for (int i = 0; i < _document.BoneControllers.Count; i++)
        {
            bool highlight = selected == i;
            if (!showAll && !highlight)
            {
                continue;
            }

            var controller = _document.BoneControllers[i];
            if ((uint)controller.BoneIndex >= (uint)_boneMatrices.Length)
            {
                continue;
            }

            var color = highlight ? HighlightColor : ControllerColor;
            var position = _boneMatrices[controller.BoneIndex].Translation + _modelOffset;
            AddPointCross(_alwaysVisibleLines, position, highlight ? 4f : 2.5f, color, mirror);

            var bone = _document.Bones.FirstOrDefault(b => b.Index == controller.BoneIndex);
            if (bone is { ParentIndex: >= 0 } && bone.ParentIndex < _boneMatrices.Length)
            {
                var parent = _boneMatrices[bone.ParentIndex].Translation + _modelOffset;
                AddLine(_alwaysVisibleLines, parent, position, color, mirror);
            }
        }
    }

    private void AddAttachments(Matrix4x4 mirror, bool showAll, int? selected)
    {
        for (int i = 0; i < _document.Attachments.Count; i++)
        {
            bool highlight = selected == i;
            if (!showAll && !highlight)
            {
                continue;
            }

            var attachment = _document.Attachments[i];
            int boneIndex = attachment.BoneIndex;
            if ((uint)boneIndex >= (uint)_boneMatrices.Length)
            {
                continue;
            }

            var color = highlight ? HighlightColor : AttachmentColor;
            var boneMatrix = _boneMatrices[boneIndex];
            var origin = Vector3.Transform(attachment.Origin, boneMatrix) + _modelOffset;

            foreach (var vector in attachment.Vectors)
            {
                var endpoint = Vector3.Transform(vector, boneMatrix) + _modelOffset;
                AddLine(_alwaysVisibleLines, origin, endpoint, color, mirror);
            }

            AddPointCross(_alwaysVisibleLines, origin, highlight ? 3f : 1.5f, color, mirror);
        }
    }

    private void AddHitboxes(Matrix4x4 mirror, bool showAll, int? selected)
    {
        for (int i = 0; i < _document.Hitboxes.Count; i++)
        {
            bool highlight = selected == i;
            if (!showAll && !highlight)
            {
                continue;
            }

            var hitbox = _document.Hitboxes[i];
            int boneIndex = hitbox.BoneIndex;
            if ((uint)boneIndex >= (uint)_boneMatrices.Length)
            {
                continue;
            }

            var color = highlight ? HighlightColor : HitboxColor;
            var boneMatrix = _boneMatrices[boneIndex];
            foreach (var edge in HelperGeometry.CreateBoxEdges(hitbox.Min, hitbox.Max))
            {
                var from = Vector3.Transform(edge.From, boneMatrix) + _modelOffset;
                var to = Vector3.Transform(edge.To, boneMatrix) + _modelOffset;
                AddLine(_depthTestedLines, from, to, color, mirror);
            }

            if (highlight)
            {
                var center = Vector3.Transform((hitbox.Min + hitbox.Max) * 0.5f, boneMatrix) + _modelOffset;
                AddPointCross(_alwaysVisibleLines, center, 3f, HighlightColor, mirror);
            }
        }
    }

    private void AddNormals(Matrix4x4 mirror)
    {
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
                AddMeshNormals(subModel, mesh, mirror);
            }
        }
    }

    /// <summary>按三角形命令遍历角点，从顶点画到“顶点位置 + 法线”，与参考实现一致。</summary>
    private void AddMeshNormals(StudioSubModel subModel, StudioMesh mesh, Matrix4x4 mirror)
    {
        var commands = mesh.TriangleCommands.Span;
        int cursor = 0;

        while (cursor < commands.Length)
        {
            short count = commands[cursor++];
            if (count == 0)
            {
                break;
            }

            int corners = Math.Abs((int)count);
            if (cursor + (corners * 4) > commands.Length)
            {
                break;
            }

            for (int i = 0; i < corners; i++)
            {
                int offset = cursor + (i * 4);
                int vertexIndex = commands[offset];
                int normalIndex = commands[offset + 1];
                if ((uint)vertexIndex >= (uint)subModel.Vertices.Count
                    || (uint)normalIndex >= (uint)subModel.Normals.Count)
                {
                    continue;
                }

                var vertex = subModel.Vertices[vertexIndex];
                var normal = subModel.Normals[normalIndex];
                var positionMatrix = GetBoneMatrix(vertex.Bone?.Index ?? -1);
                var normalMatrix = GetBoneMatrix(normal.Bone?.Index ?? -1);

                var position = Vector3.Transform(vertex.Position, positionMatrix);
                var direction = Vector3.TransformNormal(normal.Position, normalMatrix);
                if (direction.LengthSquared() < 1e-12f)
                {
                    continue;
                }

                direction = Vector3.Normalize(direction);
                AddLine(
                    _alwaysVisibleLines,
                    position + _modelOffset,
                    position + (direction * 4f) + _modelOffset,
                    NormalColor,
                    mirror);
            }

            cursor += corners * 4;
        }
    }

    private Matrix4x4 GetBoneMatrix(int boneIndex)
        => (uint)boneIndex < (uint)_boneMatrices.Length ? _boneMatrices[boneIndex] : Matrix4x4.Identity;

    private void AddModelBox(Vector3 min, Vector3 max, Vector4 color, Matrix4x4 mirror)
    {
        foreach (var edge in HelperGeometry.CreateBoxEdges(min, max))
        {
            AddLine(
                _depthTestedLines,
                edge.From,
                edge.To,
                color,
                mirror);
        }
    }

    private void BuildScreenOverlays(
        SwapChainTarget target,
        in RenderSettings settings,
        Matrix4x4 viewProjection)
    {
        _overlayLines.Clear();
        _overlayTriangles.Clear();

        float width = target.PixelWidth;
        float height = target.PixelHeight;

        if (settings.ShowAxes)
        {
            var mirror = HelperGeometry.CreateMirror(settings.MirrorX, settings.MirrorY, settings.MirrorZ);

            AddAxisLabel("X", new Vector3(64f, 0f, 0f), Vector3.UnitX, AxisXColor, mirror, viewProjection, width, height);
            AddAxisLabel("Y", new Vector3(0f, 64f, 0f), Vector3.UnitY, AxisYColor, mirror, viewProjection, width, height);
            AddAxisLabel("Z", new Vector3(0f, 0f, 64f), Vector3.UnitZ, AxisZColor, mirror, viewProjection, width, height);
        }

        if (settings.ShowCrosshair)
        {
            var left = HelperGeometry.ToNdc(new Vector2((width / 2f) - 15f, height / 2f), width, height);
            var leftInner = HelperGeometry.ToNdc(new Vector2((width / 2f) - 5f, height / 2f), width, height);
            var right = HelperGeometry.ToNdc(new Vector2((width / 2f) + 15f, height / 2f), width, height);
            var rightInner = HelperGeometry.ToNdc(new Vector2((width / 2f) + 5f, height / 2f), width, height);
            var top = HelperGeometry.ToNdc(new Vector2(width / 2f, (height / 2f) - 15f), width, height);
            var topInner = HelperGeometry.ToNdc(new Vector2(width / 2f, (height / 2f) - 5f), width, height);
            var bottom = HelperGeometry.ToNdc(new Vector2(width / 2f, (height / 2f) + 15f), width, height);
            var bottomInner = HelperGeometry.ToNdc(new Vector2(width / 2f, (height / 2f) + 5f), width, height);

            AddNdcLine(left, leftInner, CrosshairColor);
            AddNdcLine(rightInner, right, CrosshairColor);
            AddNdcLine(topInner, top, CrosshairColor);
            AddNdcLine(bottomInner, bottom, CrosshairColor);
        }

        if (!settings.ShowReferenceLines && !settings.ShowOutOfBounds)
        {
            return;
        }

        var rectangle = HelperGeometry.CreateAspectRectangle(width, height, settings.ReferenceAspectRatio);

        if (settings.ShowReferenceLines)
        {
            AddNdcLine(new Vector2(rectangle.Left, rectangle.Bottom), new Vector2(rectangle.Right, rectangle.Bottom), ReferenceLineColor);
            AddNdcLine(new Vector2(rectangle.Right, rectangle.Bottom), new Vector2(rectangle.Right, rectangle.Top), ReferenceLineColor);
            AddNdcLine(new Vector2(rectangle.Right, rectangle.Top), new Vector2(rectangle.Left, rectangle.Top), ReferenceLineColor);
            AddNdcLine(new Vector2(rectangle.Left, rectangle.Top), new Vector2(rectangle.Left, rectangle.Bottom), ReferenceLineColor);
        }

        if (settings.ShowOutOfBounds)
        {
            AddNdcQuad(-1f, -1f, rectangle.Left, 1f, OutOfBoundsColor);
            AddNdcQuad(rectangle.Right, -1f, 1f, 1f, OutOfBoundsColor);
            AddNdcQuad(rectangle.Left, -1f, rectangle.Right, rectangle.Bottom, OutOfBoundsColor);
            AddNdcQuad(rectangle.Left, rectangle.Top, rectangle.Right, 1f, OutOfBoundsColor);
        }
    }

    private void AddLine(List<LineVertex> vertices, Vector3 from, Vector3 to, Vector4 color, Matrix4x4 mirror)
    {
        vertices.Add(new LineVertex(Vector3.Transform(from, mirror), color));
        vertices.Add(new LineVertex(Vector3.Transform(to, mirror), color));
    }

    private void AddPointCross(List<LineVertex> vertices, Vector3 position, float size, Vector4 color, Matrix4x4 mirror)
    {
        AddLine(vertices, position - new Vector3(size, 0f, 0f), position + new Vector3(size, 0f, 0f), color, mirror);
        AddLine(vertices, position - new Vector3(0f, size, 0f), position + new Vector3(0f, size, 0f), color, mirror);
        AddLine(vertices, position - new Vector3(0f, 0f, size), position + new Vector3(0f, 0f, size), color, mirror);
    }

    private void AddNdcLine(Vector2 from, Vector2 to, Vector4 color)
    {
        _overlayLines.Add(new LineVertex(new Vector3(from, 0f), color));
        _overlayLines.Add(new LineVertex(new Vector3(to, 0f), color));
    }

    private void AddNdcQuad(float left, float bottom, float right, float top, Vector4 color)
    {
        _overlayTriangles.Add(new LineVertex(new Vector3(left, bottom, 0f), color));
        _overlayTriangles.Add(new LineVertex(new Vector3(right, bottom, 0f), color));
        _overlayTriangles.Add(new LineVertex(new Vector3(right, top, 0f), color));
        _overlayTriangles.Add(new LineVertex(new Vector3(left, bottom, 0f), color));
        _overlayTriangles.Add(new LineVertex(new Vector3(right, top, 0f), color));
        _overlayTriangles.Add(new LineVertex(new Vector3(left, top, 0f), color));
    }

    /// <summary>
    /// 在轴端绘制固定像素大小的字母标签。锚点跟随相机投影，字形始终面向屏幕；
    /// 标签沿轴线外移一段，避免字母笔画与轴线重叠。
    /// </summary>
    private void AddAxisLabel(
        string glyph,
        Vector3 tip,
        Vector3 direction,
        Vector4 color,
        Matrix4x4 mirror,
        Matrix4x4 viewProjection,
        float width,
        float height)
    {
        if (!TryProjectToPixels(Vector3.Transform(tip, mirror), viewProjection, width, height, out Vector2 center)
            || !TryProjectToPixels(
                Vector3.Transform(tip - (direction * 8f), mirror),
                viewProjection,
                width,
                height,
                out Vector2 inner))
        {
            return;
        }

        var outward = center - inner;
        float length = outward.Length();

        if (length > 1e-3f)
        {
            center += outward / length * 10f;
        }

        const float half = 7f;

        foreach ((Vector2 from, Vector2 to) in AxisGlyphStrokes(glyph))
        {
            AddNdcLine(
                HelperGeometry.ToNdc(center + (from * half), width, height),
                HelperGeometry.ToNdc(center + (to * half), width, height),
                color);
        }
    }

    private static bool TryProjectToPixels(
        Vector3 world,
        Matrix4x4 viewProjection,
        float width,
        float height,
        out Vector2 pixel)
    {
        pixel = default;

        Vector4 clip = Vector4.Transform(new Vector4(world, 1f), viewProjection);

        if (clip.W <= 1e-4f)
        {
            return false;
        }

        float ndcX = clip.X / clip.W;
        float ndcY = clip.Y / clip.W;

        if (!float.IsFinite(ndcX) || !float.IsFinite(ndcY))
        {
            return false;
        }

        pixel = new Vector2(
            (ndcX + 1f) * 0.5f * width,
            (1f - ndcY) * 0.5f * height);
        return true;
    }

    /// <summary>字母笔画，坐标范围 [−1, 1]，y 轴向下。</summary>
    private static (Vector2 From, Vector2 To)[] AxisGlyphStrokes(string glyph) => glyph switch
    {
        "X" => AxisXStrokes,
        "Y" => AxisYStrokes,
        _ => AxisZStrokes,
    };

    private static readonly (Vector2 From, Vector2 To)[] AxisXStrokes =
    [
        (new Vector2(-1f, -1f), new Vector2(1f, 1f)),
        (new Vector2(-1f, 1f), new Vector2(1f, -1f)),
    ];

    private static readonly (Vector2 From, Vector2 To)[] AxisYStrokes =
    [
        (new Vector2(-1f, -1f), new Vector2(0f, 0f)),
        (new Vector2(1f, -1f), new Vector2(0f, 0f)),
        (new Vector2(0f, 0f), new Vector2(0f, 1f)),
    ];

    private static readonly (Vector2 From, Vector2 To)[] AxisZStrokes =
    [
        (new Vector2(-1f, -1f), new Vector2(1f, -1f)),
        (new Vector2(1f, -1f), new Vector2(-1f, 1f)),
        (new Vector2(-1f, 1f), new Vector2(1f, 1f)),
    ];

    private unsafe void DrawLineList(
        ID3D11DeviceContext context,
        List<LineVertex> vertices,
        Matrix4x4 viewProjection,
        ID3D11DepthStencilState depthState,
        bool alphaBlend = false)
    {
        if (vertices.Count < 2)
        {
            return;
        }

        var constants = new HelperConstants
        {
            ViewProjection = Matrix4x4.Transpose(viewProjection),
            Color = Vector4.One,
            Options = Vector4.Zero,
        };

        context.UpdateSubresource(in constants, _constantBuffer);
        context.OMSetDepthStencilState(depthState);
        context.OMSetBlendState(alphaBlend ? _device.States.AlphaBlend : _device.States.OpaqueBlend);
        context.IASetPrimitiveTopology(Vortice.Direct3D.PrimitiveTopology.LineList);

        var buffer = EnsureBuffer(vertices.Count, ref _lineBuffer, ref _lineCapacity);
        UploadVertices(context, buffer, CollectionsMarshal.AsSpan(vertices));
        context.IASetVertexBuffer(0, buffer, LineVertex.SizeInBytes, 0);
        context.Draw((uint)vertices.Count, 0);
    }

    /// <summary>
    /// 上传顶点数据。D3D11 在 Box 为空时按整个资源大小从源指针复制，
    /// 而缓冲区有增长余量，必须显式限定本次写入的字节范围，否则会越界读取。
    /// </summary>
    private static unsafe void UploadVertices<T>(
        ID3D11DeviceContext context,
        ID3D11Buffer buffer,
        ReadOnlySpan<T> vertices)
        where T : unmanaged
    {
        if (vertices.IsEmpty)
        {
            return;
        }

        Box? box = BufferUpload.ComputeBox<T>(vertices.Length);
        if (box is null)
        {
            return;
        }

        fixed (T* pointer = vertices)
        {
            context.UpdateSubresource(buffer, 0, box.Value, (nint)pointer, 0, 0);
        }
    }

    private void DrawOverlayTriangles(ID3D11DeviceContext context)
    {
        if (_overlayTriangles.Count < 3)
        {
            return;
        }

        var constants = new HelperConstants
        {
            ViewProjection = Matrix4x4.Identity,
            Color = Vector4.One,
            Options = Vector4.Zero,
        };

        context.UpdateSubresource(in constants, _constantBuffer);
        context.OMSetDepthStencilState(_device.States.DepthNone);
        context.OMSetBlendState(_device.States.AlphaBlend);
        context.IASetPrimitiveTopology(Vortice.Direct3D.PrimitiveTopology.TriangleList);

        var buffer = EnsureBuffer(_overlayTriangles.Count, ref _overlayBuffer, ref _overlayCapacity);
        UploadVertices(context, buffer, CollectionsMarshal.AsSpan(_overlayTriangles));
        context.IASetVertexBuffer(0, buffer, LineVertex.SizeInBytes, 0);
        context.Draw((uint)_overlayTriangles.Count, 0);
    }

    private ID3D11Buffer EnsureBuffer(int required, ref ID3D11Buffer? buffer, ref int capacity)
    {
        if (buffer is not null && capacity >= required)
        {
            return buffer;
        }

        int newCapacity = Math.Max(required, Math.Max(InitialLineCapacity, capacity * 2));
        buffer?.Dispose();
        buffer = _device.Device.CreateBuffer<LineVertex>(new LineVertex[newCapacity], BindFlags.VertexBuffer);
        capacity = newCapacity;
        return buffer;
    }

    private void ApplyTexturedPipeline(
        ID3D11DeviceContext context,
        in HelperConstants constants,
        ID3D11ShaderResourceView texture,
        ID3D11SamplerState sampler)
    {
        context.UpdateSubresource(in constants, _constantBuffer);
        context.IASetInputLayout(_texturedLayout);
        context.VSSetShader(_texturedVertexShader);
        context.VSSetConstantBuffer(0, _constantBuffer);
        context.PSSetShader(_texturedPixelShader);
        context.PSSetConstantBuffer(0, _constantBuffer);
        context.PSSetShaderResource(0, texture);
        context.PSSetSampler(0, sampler);
        context.RSSetState(_device.States.SolidNoCull);
        context.IASetPrimitiveTopology(Vortice.Direct3D.PrimitiveTopology.TriangleList);
    }

    private static (ID3D11Buffer Vertices, ID3D11Buffer Indices) CreateGroundGeometry(GraphicsDevice device)
        {
            // 地面为 Z=0 的 XY 平面，与 GoldSrc 的竖直轴一致。
            var vertices = new[]
            {
                new TexturedVertex(new Vector3(-GroundExtent, -GroundExtent, 0f), new Vector2(0f, 1f)),
                new TexturedVertex(new Vector3(GroundExtent, -GroundExtent, 0f), new Vector2(1f, 1f)),
                new TexturedVertex(new Vector3(GroundExtent, GroundExtent, 0f), new Vector2(1f, 0f)),
                new TexturedVertex(new Vector3(-GroundExtent, GroundExtent, 0f), new Vector2(0f, 0f)),
            };
        uint[] indices = [0, 1, 2, 0, 2, 3];

        return (
            device.Device.CreateBuffer<TexturedVertex>(vertices, BindFlags.VertexBuffer),
            device.Device.CreateBuffer<uint>(indices, BindFlags.IndexBuffer));
    }

    private static (ID3D11Buffer Vertices, ID3D11Buffer Indices) CreateBackgroundGeometry(GraphicsDevice device)
    {
        var vertices = new TexturedVertex[4];
        uint[] indices = [0, 1, 2, 0, 2, 3];

        return (
            device.Device.CreateBuffer<TexturedVertex>(vertices, BindFlags.VertexBuffer),
            device.Device.CreateBuffer<uint>(indices, BindFlags.IndexBuffer));
    }

    /// <summary>黑白格地面纹理，带轻微冷色调以便与模型区分。</summary>
    private static TextureImage CreateGroundImage()
    {
        const int size = 64;
        const int cell = 16;
        var pixels = new byte[size * size * 4];
        var dark = new byte[] { 78, 82, 92, 255 };
        var light = new byte[] { 104, 109, 120, 255 };

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                bool isLight = ((x / cell) + (y / cell)) % 2 == 0;
                var color = isLight ? light : dark;
                int offset = ((y * size) + x) * 4;
                pixels[offset] = color[0];
                pixels[offset + 1] = color[1];
                pixels[offset + 2] = color[2];
                pixels[offset + 3] = color[3];
            }
        }

        return new TextureImage(size, size, pixels);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _backgroundTexture?.Dispose();
        _overlayBuffer?.Dispose();
        _lineBuffer?.Dispose();
        _backgroundIndexBuffer.Dispose();
        _backgroundVertexBuffer.Dispose();
        _groundTexture.Dispose();
        _groundIndexBuffer.Dispose();
        _groundVertexBuffer.Dispose();
        _constantBuffer.Dispose();
        _texturedLayout.Dispose();
        _lineLayout.Dispose();
        _texturedPixelShader.Dispose();
        _texturedVertexShader.Dispose();
        _linePixelShader.Dispose();
        _lineVertexShader.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HelperConstants
    {
        public Matrix4x4 ViewProjection;
        public Vector4 Color;
        public Vector4 Options;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct LineVertex
    {
        public const int SizeInBytes = 28;

        public LineVertex(Vector3 position, Vector4 color)
        {
            Position = position;
            Color = color;
        }

        public readonly Vector3 Position;

        public readonly Vector4 Color;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct TexturedVertex
    {
        public const int SizeInBytes = 20;

        public TexturedVertex(Vector3 position, Vector2 texCoord)
        {
            Position = position;
            TexCoord = texCoord;
        }

        public readonly Vector3 Position;

        public readonly Vector2 TexCoord;
    }
}

using System.Numerics;

namespace HalfLifeModelViewer.Rendering;

/// <summary>渲染模式；与参考查看器的四种模式一致。</summary>
public enum RenderMode
{
    /// <summary>只画线框。</summary>
    Wireframe,

    /// <summary>按三角面法线着色，不显示纹理。</summary>
    FlatShaded,

    /// <summary>按顶点法线平滑着色，不显示纹理。</summary>
    SmoothShaded,

    /// <summary>纹理 + 平滑着色。</summary>
    TextureShaded,
}

/// <summary>
/// 一帧的渲染设置。WP4 使用材质与光照字段；显示辅助开关由 WP5 的辅助对象读取。
/// </summary>
public readonly record struct RenderSettings
{
    public RenderMode Mode { get; init; }

    /// <summary>整体不透明度，0–1。</summary>
    public float Opacity { get; init; }

    public bool CullBackfaces { get; init; }

    /// <summary>在实体着色之上叠加线框。</summary>
    public bool WireframeOverlay { get; init; }

    public Vector4 Background { get; init; }

    /// <summary>由表面指向光源的单位向量（GoldSrc 坐标系）。</summary>
    public Vector3 LightDirection { get; init; }

    public Vector3 LightColor { get; init; }

    public Vector3 AmbientColor { get; init; }

    // 以下显示开关由 WP5 消费；WP4 的渲染路径不读取。
    public bool ShowBones { get; init; }

    public bool ShowAttachments { get; init; }

    public bool ShowHitboxes { get; init; }

    /// <summary>是否显示全部骨骼控制器标记。</summary>
    public bool ShowBoneControllers { get; init; }

    // 以下四个选中项由 Structure 页的条目下拉框写入：null 表示未选，
    // 非 null 时 3D 视图只画该条目（Show All 关闭）或用高亮色额外描出它（Show All 打开）。
    public int? SelectedBone { get; init; }

    public int? SelectedBoneController { get; init; }

    public int? SelectedAttachment { get; init; }

    public int? SelectedHitbox { get; init; }

    public bool ShowBoundingBox { get; init; }

    public bool ShowClippingBox { get; init; }

    public bool ShowEyePosition { get; init; }

    public bool ShowNormals { get; init; }

    public bool ShowAxes { get; init; }

    public bool ShowGround { get; init; }

    public bool ShowPlayerHitbox { get; init; }

    public bool ShowCrosshair { get; init; }

    public bool ShowReferenceLines { get; init; }

    public bool ShowOutOfBounds { get; init; }

    public bool ShowShadows { get; init; }

    public bool MirrorX { get; init; }

    public bool MirrorY { get; init; }

    public bool MirrorZ { get; init; }

    /// <summary>参考线与越界区域使用的宽高比。</summary>
    public float ReferenceAspectRatio { get; init; }

    /// <summary>地面纹理每边的重复次数。</summary>
    public float GroundTiling { get; init; }

    /// <summary>投影阴影的不透明度。</summary>
    public float ShadowOpacity { get; init; }

    /// <summary>把阴影抬高以避免与地面 Z 冲突。</summary>
    public bool FixShadowZFighting { get; init; }

    public static RenderSettings CreateDefault() => new()
    {
        Mode = RenderMode.TextureShaded,
        Opacity = 1f,
        CullBackfaces = false,
        WireframeOverlay = false,
        Background = new Vector4(0.11f, 0.13f, 0.17f, 1f),
        // 光源位于模型前上方偏左，Z 分量为竖直方向。
        LightDirection = Vector3.Normalize(new Vector3(0.35f, 0.55f, 0.8f)),
        LightColor = new Vector3(0.85f, 0.85f, 0.85f),
        AmbientColor = new Vector3(0.45f, 0.45f, 0.45f),
        ShowGround = true,
        // 坐标轴默认关闭：打开模型时画面只保留模型与地面。
        ShowAxes = false,
        ReferenceAspectRatio = 4f / 3f,
        GroundTiling = 4f,
        ShadowOpacity = 0.5f,
        FixShadowZFighting = true,
    };
}

using System.Numerics;

namespace HalfLifeModelViewer.Rendering;

/// <summary>相机类型。</summary>
public enum CameraKind
{
    /// <summary>围绕轨道中心旋转。</summary>
    Orbit,

    /// <summary>自由飞行，位置直接给定。</summary>
    Free,

    /// <summary>第一人称，位置直接给定，视线随偏航/俯仰。</summary>
    FirstPerson,
}

/// <summary>投影方式。</summary>
public enum ProjectionKind
{
    Perspective,
    Orthographic,
}

/// <summary>
/// 相机状态。全程使用 GoldSrc 坐标系：X 向前、Y 向左、Z 向上，右手系；
/// 视图与投影矩阵为右手系，深度范围仍是 D3D 的 0–1。
/// 偏航角 0 对应 +X，按 GoldSrc 约定向 +Y 增大；俯仰角为正表示相机在轨道中心上方。
/// </summary>
public readonly record struct CameraState
{
    private const float MinPitch = -89f * (MathF.PI / 180f);
    private const float MaxPitch = 89f * (MathF.PI / 180f);

    private static readonly Vector3 DefaultOrbitCenter = Vector3.Zero;

    public CameraKind Kind { get; init; }

    public ProjectionKind Projection { get; init; }

    /// <summary>轨道中心。</summary>
    public Vector3 OrbitCenter { get; init; }

    /// <summary>相机到轨道中心的距离，同时作为正交投影的参考尺寸。</summary>
    public float Distance { get; init; }

    /// <summary>偏航角，弧度。</summary>
    public float Yaw { get; init; }

    /// <summary>俯仰角，弧度。</summary>
    public float Pitch { get; init; }

    /// <summary>自由相机与第一人称相机的位置。</summary>
    public Vector3 Position { get; init; }

    /// <summary>垂直视场角，弧度。</summary>
    public float FieldOfView { get; init; }

    public float NearPlane { get; init; }

    public float FarPlane { get; init; }

    public static CameraState CreateDefault() => new()
    {
        Kind = CameraKind.Orbit,
        Projection = ProjectionKind.Perspective,
        OrbitCenter = DefaultOrbitCenter,
        // GoldSrc 单位下玩家模型高约 72，默认距离取 160 可完整框住模型。
        Distance = 160f,
        Yaw = 35f * (MathF.PI / 180f),
        Pitch = 20f * (MathF.PI / 180f),
        Position = new Vector3(-160f, 0f, 0f),
        FieldOfView = 60f * (MathF.PI / 180f),
        NearPlane = 1f,
        FarPlane = 16384f,
    };

    /// <summary>眼睛位置：轨道相机由角度与距离推导，其余相机直接使用 <see cref="Position"/>。</summary>
    public Vector3 GetEyePosition()
    {
        if (Kind != CameraKind.Orbit)
        {
            return Position;
        }

        // 偏航 0 时相机位于模型的正前方（+X），面向模型正面。
        var horizontal = MathF.Cos(Pitch) * Distance;
        return OrbitCenter + new Vector3(
            horizontal * MathF.Cos(Yaw),
            horizontal * MathF.Sin(Yaw),
            MathF.Sin(Pitch) * Distance);
    }

    /// <summary>视线方向单位向量。</summary>
    public Vector3 GetForward()
    {
        if (Kind == CameraKind.Orbit)
        {
            return Vector3.Normalize(OrbitCenter - GetEyePosition());
        }

        var horizontal = MathF.Cos(Pitch);
        return new Vector3(
            horizontal * MathF.Cos(Yaw),
            horizontal * MathF.Sin(Yaw),
            MathF.Sin(Pitch));
    }

    public Matrix4x4 CreateViewMatrix()
    {
        var eye = GetEyePosition();
        var target = Kind == CameraKind.Orbit ? OrbitCenter : eye + GetForward();
        return Matrix4x4.CreateLookAt(eye, target, Vector3.UnitZ);
    }

    public Matrix4x4 CreateProjectionMatrix(float aspect)
    {
        if (!float.IsFinite(aspect) || aspect <= 0f)
        {
            aspect = 1f;
        }

        if (Projection == ProjectionKind.Orthographic)
        {
            var height = MathF.Max(1f, Distance * 0.6f);
            return Matrix4x4.CreateOrthographic(height * aspect, height, NearPlane, FarPlane);
        }

        var fov = float.IsFinite(FieldOfView) && FieldOfView > 0f ? FieldOfView : 60f * (MathF.PI / 180f);
        return Matrix4x4.CreatePerspectiveFieldOfView(fov, aspect, NearPlane, FarPlane);
    }

    /// <summary>轨道相机旋转，俯仰限制在 ±89 度以内以避免产生退化视图。</summary>
    public CameraState Orbit(float deltaYaw, float deltaPitch)
        => this with
        {
            Yaw = NormalizeAngle(Yaw + deltaYaw),
            Pitch = Math.Clamp(Pitch + deltaPitch, MinPitch, MaxPitch),
        };

    /// <summary>按倍率缩放距离；倍率大于 1 时拉远。</summary>
    public CameraState Zoom(float factor)
    {
        if (!float.IsFinite(factor) || factor <= 0f)
        {
            return this;
        }

        return this with { Distance = Math.Clamp(Distance * factor, 8f, 8192f) };
    }

    /// <summary>沿相机右向量与上向量平移轨道中心。</summary>
    public CameraState Pan(float deltaRight, float deltaUp)
    {
        var forward = GetForward();
        var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitZ));
        var up = Vector3.Normalize(Vector3.Cross(right, forward));
        return this with { OrbitCenter = OrbitCenter + (right * deltaRight) + (up * deltaUp) };
    }

    private static float NormalizeAngle(float radians)
    {
        const float twoPi = MathF.PI * 2f;
        radians %= twoPi;
        return radians < 0f ? radians + twoPi : radians;
    }
}

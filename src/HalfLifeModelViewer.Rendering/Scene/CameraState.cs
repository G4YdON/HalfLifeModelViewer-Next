using System.Numerics;

namespace HalfLifeModelViewer.Rendering;

/// <summary>相机类型。</summary>
public enum CameraKind
{
    /// <summary>围绕轨道中心旋转。</summary>
    Orbit,

    /// <summary>自由飞行，位置直接给定。</summary>
    Free,

    /// <summary>第一人称：固定在原点、面朝 +X，用于查看第一人称的 V 模型。</summary>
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
/// 轨道相机由中心、距离与角度决定位置；自由相机直接使用 <see cref="Position"/>，角度决定视线方向；
/// 第一人称相机固定在世界原点、面朝 +X，不能平移或旋转。
/// </summary>
public readonly record struct CameraState
{
    /// <summary>角度与弧度换算。</summary>
    public const float DegreesToRadians = MathF.PI / 180f;

    /// <summary>弧度与角度换算。</summary>
    public const float RadiansToDegrees = 180f / MathF.PI;

    /// <summary>俯仰限制，避免产生退化视图。</summary>
    public const float MinimumPitchDegrees = -89f;

    public const float MaximumPitchDegrees = 89f;

    /// <summary>垂直视场角范围。</summary>
    public const float MinimumFieldOfViewDegrees = 10f;

    public const float MaximumFieldOfViewDegrees = 150f;

    /// <summary>轨道距离范围，自由相机用它换算平移与缩放步长。</summary>
    public const float MinimumDistance = 8f;

    public const float MaximumDistance = 8192f;

    private const float DefaultFieldOfViewDegrees = 60f;

    private static readonly float MinPitch = MinimumPitchDegrees * DegreesToRadians;
    private static readonly float MaxPitch = MaximumPitchDegrees * DegreesToRadians;

    public CameraKind Kind { get; init; }

    public ProjectionKind Projection { get; init; }

    /// <summary>轨道中心；自由与第一人称相机的平移也以它作为参考。</summary>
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
        OrbitCenter = Vector3.Zero,
        // GoldSrc 单位下玩家模型高约 72，默认距离取 160 可完整框住模型。
        Distance = 160f,
        Yaw = 35f * DegreesToRadians,
        Pitch = 20f * DegreesToRadians,
        Position = new Vector3(-160f, 0f, 0f),
        FieldOfView = DefaultFieldOfViewDegrees * DegreesToRadians,
        NearPlane = 1f,
        FarPlane = 16384f,
    };

    /// <summary>把视场角截断到允许范围；非有限值回退默认 60 度。</summary>
    public static float ClampFieldOfView(float radians)
    {
        if (!float.IsFinite(radians))
        {
            return DefaultFieldOfViewDegrees * DegreesToRadians;
        }

        return Math.Clamp(
            radians,
            MinimumFieldOfViewDegrees * DegreesToRadians,
            MaximumFieldOfViewDegrees * DegreesToRadians);
    }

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
            var toCenter = OrbitCenter - GetEyePosition();
            return toCenter.LengthSquared() > 1e-8f ? Vector3.Normalize(toCenter) : Vector3.UnitX;
        }

        var horizontal = MathF.Cos(Pitch);
        return new Vector3(
            horizontal * MathF.Cos(Yaw),
            horizontal * MathF.Sin(Yaw),
            MathF.Sin(Pitch));
    }

    /// <summary>相机右向量；视线接近竖直时回退到 +Y，避免退化。</summary>
    public Vector3 GetRight()
    {
        var right = Vector3.Cross(GetForward(), Vector3.UnitZ);
        return right.LengthSquared() > 1e-8f ? Vector3.Normalize(right) : Vector3.UnitY;
    }

    /// <summary>相机上向量。</summary>
    public Vector3 GetUp() => Vector3.Normalize(Vector3.Cross(GetRight(), GetForward()));

    public Matrix4x4 CreateViewMatrix()
    {
        var eye = GetEyePosition();
        var forward = GetForward();
        // 目标与眼睛重合时 CreateLookAt 会退化，先沿视线推开一点。
        var target = Kind == CameraKind.Orbit ? OrbitCenter : eye + forward;
        if ((target - eye).LengthSquared() < 1e-8f)
        {
            target = eye + forward;
        }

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

        return Matrix4x4.CreatePerspectiveFieldOfView(
            ClampFieldOfView(FieldOfView), aspect, NearPlane, FarPlane);
    }

    /// <summary>
    /// 切换相机类型。轨道 ↔ 自由保持当前画面：位置与视线方向不变。
    /// 切到第一人称时固定到世界原点并面朝 +X（GoldSrc 的第一人称视角），用于查看 V 模型；
    /// 其余情况跨越轨道相机时偏航加 180 度、俯仰取反，切到轨道相机时把轨道中心放在前方
    /// <see cref="Distance"/> 处。
    /// </summary>
    public CameraState SetKind(CameraKind kind)
    {
        if (kind == Kind)
        {
            return this;
        }

        if (kind == CameraKind.FirstPerson)
        {
            return this with
            {
                Kind = kind,
                Position = Vector3.Zero,
                Yaw = 0f,
                Pitch = 0f,
            };
        }

        bool crossesOrbit = Kind == CameraKind.Orbit || kind == CameraKind.Orbit;
        float yaw = crossesOrbit ? NormalizeAngle(Yaw + MathF.PI) : Yaw;
        float pitch = crossesOrbit ? -Pitch : Pitch;

        if (kind == CameraKind.Orbit)
        {
            var eye = GetEyePosition();
            var distance = float.IsFinite(Distance)
                ? Math.Clamp(Distance, MinimumDistance, MaximumDistance)
                : MinimumDistance;
            return this with
            {
                Kind = kind,
                OrbitCenter = eye + (GetForward() * distance),
                Distance = distance,
                Yaw = yaw,
                Pitch = pitch,
            };
        }

        // 轨道 → 自由/第一人称：位置取当前眼睛位置；自由 ↔ 第一人称只换类型。
        return this with
        {
            Kind = kind,
            Position = Kind == CameraKind.Orbit ? GetEyePosition() : Position,
            Yaw = yaw,
            Pitch = pitch,
        };
    }

    /// <summary>旋转视角，俯仰限制在 ±89 度以内；第一人称固定视角，不做任何改变。</summary>
    public CameraState Look(float deltaYaw, float deltaPitch)
        => Kind == CameraKind.FirstPerson
            ? this
            : this with
            {
                Yaw = NormalizeAngle(Yaw + deltaYaw),
                Pitch = Math.Clamp(Pitch + deltaPitch, MinPitch, MaxPitch),
            };

    /// <summary>直接设定偏航与俯仰（弧度），用于对齐模型朝向；第一人称固定视角，不做任何改变。</summary>
    public CameraState LookTo(float yaw, float pitch)
        => Kind == CameraKind.FirstPerson
            ? this
            : this with
            {
                Yaw = NormalizeAngle(float.IsFinite(yaw) ? yaw : 0f),
                Pitch = Math.Clamp(float.IsFinite(pitch) ? pitch : 0f, MinPitch, MaxPitch),
            };

    /// <summary>
    /// 滚轮缩放。轨道相机与正交投影按倍率改变距离；透视下的自由相机沿视线前后移动，
    /// 因为透视没有“距离”可缩放。
    /// </summary>
    public CameraState Zoom(float factor)
    {
        if (!float.IsFinite(factor) || factor <= 0f || Kind == CameraKind.FirstPerson)
        {
            return this;
        }

        if (Kind == CameraKind.Orbit || Projection == ProjectionKind.Orthographic)
        {
            return this with
            {
                Distance = Math.Clamp(Distance * factor, MinimumDistance, MaximumDistance),
            };
        }

        // 自由相机：factor > 1 时后退，< 1 时前进；步长与轨道距离同量级。
        var step = Distance * (1f - factor);
        return this with { Position = Position + (GetForward() * step) };
    }

    /// <summary>沿相机右向量与上向量平移；轨道相机移动中心，自由相机移动位置。</summary>
    public CameraState Pan(float deltaRight, float deltaUp)
        => Move((GetRight() * deltaRight) + (GetUp() * deltaUp));

    /// <summary>按世界坐标偏移移动相机；轨道相机移动中心，自由相机移动位置，第一人称固定不动。</summary>
    public CameraState Move(Vector3 delta)
    {
        if (Kind == CameraKind.FirstPerson)
        {
            return this;
        }

        if (!float.IsFinite(delta.X) || !float.IsFinite(delta.Y) || !float.IsFinite(delta.Z))
        {
            return this;
        }

        return Kind == CameraKind.Orbit
            ? this with { OrbitCenter = OrbitCenter + delta }
            : this with { Position = Position + delta };
    }

    /// <summary>把相机放到指定世界坐标，保持当前朝向；第一人称固定不动。</summary>
    public CameraState MoveTo(Vector3 position)
        => float.IsFinite(position.X) && float.IsFinite(position.Y) && float.IsFinite(position.Z)
            ? Move(position - GetEyePosition())
            : this;

    private static float NormalizeAngle(float radians)
    {
        const float twoPi = MathF.PI * 2f;
        if (!float.IsFinite(radians))
        {
            return 0f;
        }

        radians %= twoPi;
        return radians < 0f ? radians + twoPi : radians;
    }
}

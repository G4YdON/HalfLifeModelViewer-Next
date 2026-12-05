using System.Numerics;
using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer.Rendering;

/// <summary>三维视图里可以被点选的条目类型。</summary>
public enum ScenePickKind
{
    /// <summary>骨骼关节与父骨骼之间的连线。</summary>
    Bone,

    /// <summary>骨骼控制器在它驱动的骨骼处画的标记。</summary>
    BoneController,

    /// <summary>附件的原点与三条方向向量。</summary>
    Attachment,

    /// <summary>碰撞盒的盒体。</summary>
    Hitbox,
}

/// <summary>一次点选的结果：条目类型与在文档列表里的下标。</summary>
public readonly record struct ScenePickHit(ScenePickKind Kind, int Index);

/// <summary>
/// 允许参与点选的条目集合。Structure 页每类条目各有一个开关，
/// 只有开启的类型才会被射线命中，关闭的类型不会挡住其它条目。
/// </summary>
[Flags]
public enum ScenePickKinds
{
    /// <summary>不点选任何条目。</summary>
    None = 0,

    /// <summary>骨骼关节与父骨骼之间的连线。</summary>
    Bone = 1,

    /// <summary>骨骼控制器在它驱动的骨骼处画的标记。</summary>
    BoneController = 2,

    /// <summary>附件的原点与三条方向向量。</summary>
    Attachment = 4,

    /// <summary>碰撞盒的盒体。</summary>
    Hitbox = 8,

    /// <summary>全部条目。</summary>
    All = Bone | BoneController | Attachment | Hitbox,
}

/// <summary>
/// 三维点选：把一条拾取射线与骨骼、控制器、附件、碰撞盒比较，取沿射线最先碰到的那一项。
/// 点状条目（关节、控制器、附件原点）要落在鼠标 6 像素以内，碰撞盒按射线与旋转盒求交；
/// 与 <see cref="SceneHelperRenderer"/> 的绘制规则保持一致：位置都是“模型空间 + 模型偏移”，
/// 镜像由调用方预先施加在射线上。
/// </summary>
public static class ScenePicker
{
    /// <summary>点状条目的点选半径（像素）。与辅助线的 2–4 像素十字相比略宽，便于点中。</summary>
    public const float PointRadiusPixels = 6f;

    private const float AxisEpsilon = 1e-8f;

    /// <summary>
    /// 在 <paramref name="document"/> 的骨骼、控制器、附件与碰撞盒中挑选一项。
    /// <paramref name="rayOrigin"/> 与 <paramref name="rayDirection"/> 位于模型空间（不含镜像与模型偏移）。
    /// <paramref name="kinds"/> 限定参与点选的条目类型；没有点中任何条目时返回 <see langword="null"/>。
    /// </summary>
    public static ScenePickHit? Pick(
        StudioModelDocument document,
        ReadOnlySpan<Matrix4x4> boneMatrices,
        Vector3 modelOffset,
        Vector3 rayOrigin,
        Vector3 rayDirection,
        Matrix4x4 viewProjection,
        Vector2 pixel,
        float viewportWidth,
        float viewportHeight,
        ScenePickKinds kinds = ScenePickKinds.All)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (kinds == ScenePickKinds.None
            || viewportWidth <= 0f || viewportHeight <= 0f
            || rayDirection.LengthSquared() < AxisEpsilon
            || !IsFinite(rayOrigin) || !IsFinite(rayDirection))
        {
            return null;
        }

        var direction = Vector3.Normalize(rayDirection);

        ScenePickHit? pointHit = null;
        float bestScreenDistance = PointRadiusPixels;
        float bestPointDepth = float.PositiveInfinity;

        void Consider(ScenePickKind kind, int index, float screenDistance, Vector3 position)
        {
            if (!float.IsFinite(screenDistance) || screenDistance > PointRadiusPixels)
            {
                return;
            }

            // 深度用沿射线的世界距离，正交投影下同样可比；相机背后的条目直接跳过。
            float depth = Vector3.Dot(position - rayOrigin, direction);
            if (depth < 0f)
            {
                return;
            }

            // 屏幕上更近的胜出；距离几乎相同时取离相机更近的一项（例如叠在一起的父子骨骼）。
            if (screenDistance < bestScreenDistance - 1e-4f
                || (MathF.Abs(screenDistance - bestScreenDistance) <= 1e-4f && depth < bestPointDepth))
            {
                bestScreenDistance = screenDistance;
                bestPointDepth = depth;
                pointHit = new ScenePickHit(kind, index);
            }
        }

        if ((kinds & ScenePickKinds.Bone) != 0)
        {
            for (int i = 0; i < document.Bones.Count && i < boneMatrices.Length; i++)
            {
                var position = boneMatrices[i].Translation + modelOffset;
                if (!TryProject(position, viewProjection, viewportWidth, viewportHeight, out var screen, out _))
                {
                    continue;
                }

                int parentIndex = document.Bones[i].ParentIndex;
                float distance;
                if ((uint)parentIndex < (uint)boneMatrices.Length
                    && TryProject(
                        boneMatrices[parentIndex].Translation + modelOffset,
                        viewProjection,
                        viewportWidth,
                        viewportHeight,
                        out var parentScreen,
                        out _))
                {
                    distance = DistanceToSegment(pixel, parentScreen, screen);
                }
                else
                {
                    distance = Vector2.Distance(pixel, screen);
                }

                Consider(ScenePickKind.Bone, i, distance, position);
            }
        }

        if ((kinds & ScenePickKinds.BoneController) != 0)
        {
            for (int i = 0; i < document.BoneControllers.Count; i++)
            {
                int boneIndex = document.BoneControllers[i].BoneIndex;
                if ((uint)boneIndex >= (uint)boneMatrices.Length)
                {
                    continue;
                }

                var position = boneMatrices[boneIndex].Translation + modelOffset;
                if (TryProject(position, viewProjection, viewportWidth, viewportHeight, out var screen, out _))
                {
                    Consider(ScenePickKind.BoneController, i, Vector2.Distance(pixel, screen), position);
                }
            }
        }

        if ((kinds & ScenePickKinds.Attachment) != 0)
        {
            for (int i = 0; i < document.Attachments.Count; i++)
            {
                var attachment = document.Attachments[i];
                if ((uint)attachment.BoneIndex >= (uint)boneMatrices.Length)
                {
                    continue;
                }

                var position = Vector3.Transform(attachment.Origin, boneMatrices[attachment.BoneIndex]) + modelOffset;
                if (TryProject(position, viewProjection, viewportWidth, viewportHeight, out var screen, out _))
                {
                    Consider(ScenePickKind.Attachment, i, Vector2.Distance(pixel, screen), position);
                }
            }
        }

        // 碰撞盒：取射线最先进入的那一个盒体。
        ScenePickHit? bestBox = null;
        float bestBoxDistance = float.PositiveInfinity;

        if ((kinds & ScenePickKinds.Hitbox) != 0)
        {
            for (int i = 0; i < document.Hitboxes.Count; i++)
            {
                var hitbox = document.Hitboxes[i];
                if ((uint)hitbox.BoneIndex >= (uint)boneMatrices.Length)
                {
                    continue;
                }

                var boneMatrix = boneMatrices[hitbox.BoneIndex];
                if (!Matrix4x4.Invert(boneMatrix, out var inverse))
                {
                    continue;
                }

                var localOrigin = Vector3.Transform(rayOrigin - modelOffset, inverse);
                var localDirection = Vector3.TransformNormal(direction, inverse);
                if (!TryIntersectBox(localOrigin, localDirection, hitbox.Min, hitbox.Max, out float localDistance))
                {
                    continue;
                }

                // 骨骼矩阵可能带缩放，局部参数不能直接当世界距离用；把命中点换回模型空间再测一次。
                var localPoint = localOrigin + (localDirection * localDistance);
                var modelPoint = Vector3.Transform(localPoint, boneMatrix);
                float distance = Vector3.Dot(modelPoint - rayOrigin, direction);
                if (distance < 0f || distance >= bestBoxDistance)
                {
                    continue;
                }

                bestBoxDistance = distance;
                bestBox = new ScenePickHit(ScenePickKind.Hitbox, i);
            }
        }

        // 点状条目与盒体按沿射线的距离比较：先被射线碰到的胜出。
        // 这样点在模型身体上时选中覆盖该处的碰撞盒，而露在身体外的附件/骨骼仍可点到。
        if (pointHit is { } point && (bestBox is null || bestPointDepth <= bestBoxDistance + 1e-3f))
        {
            return point;
        }

        return bestBox;
    }

    /// <summary>把模型空间中的点投影到像素坐标；返回裁剪空间的 w 作为深度比较依据。</summary>
    public static bool TryProject(
        Vector3 position,
        Matrix4x4 viewProjection,
        float viewportWidth,
        float viewportHeight,
        out Vector2 screen,
        out float depth)
    {
        screen = default;
        depth = 0f;

        Vector4 clip = Vector4.Transform(new Vector4(position, 1f), viewProjection);
        if (!float.IsFinite(clip.W) || clip.W <= 1e-5f)
        {
            return false;
        }

        float ndcX = clip.X / clip.W;
        float ndcY = clip.Y / clip.W;
        if (!float.IsFinite(ndcX) || !float.IsFinite(ndcY))
        {
            return false;
        }

        screen = new Vector2(
            (ndcX + 1f) * 0.5f * viewportWidth,
            (1f - ndcY) * 0.5f * viewportHeight);
        depth = clip.W;
        return true;
    }

    /// <summary>点到线段的距离；线段退化成一点时按点距计算。</summary>
    public static float DistanceToSegment(Vector2 point, Vector2 from, Vector2 to)
    {
        var segment = to - from;
        float lengthSquared = segment.LengthSquared();
        if (lengthSquared < 1e-8f)
        {
            return Vector2.Distance(point, from);
        }

        float t = Math.Clamp(Vector2.Dot(point - from, segment) / lengthSquared, 0f, 1f);
        return Vector2.Distance(point, from + (segment * t));
    }

    /// <summary>
    /// 射线与轴对齐盒求交（盒在输入坐标系里对齐）。射线起点在盒内时返回 0；
    /// 返回 <see langword="false"/> 表示不相交。
    /// </summary>
    public static bool TryIntersectBox(
        Vector3 origin,
        Vector3 direction,
        Vector3 min,
        Vector3 max,
        out float distance)
    {
        distance = 0f;

        if (!IsFinite(origin) || !IsFinite(direction))
        {
            return false;
        }

        float tMin = float.NegativeInfinity;
        float tMax = float.PositiveInfinity;

        if (!ClipAxis(origin.X, direction.X, min.X, max.X, ref tMin, ref tMax)
            || !ClipAxis(origin.Y, direction.Y, min.Y, max.Y, ref tMin, ref tMax)
            || !ClipAxis(origin.Z, direction.Z, min.Z, max.Z, ref tMin, ref tMax))
        {
            return false;
        }

        if (tMax < 0f)
        {
            return false;
        }

        distance = MathF.Max(tMin, 0f);
        return true;
    }

    private static bool ClipAxis(float origin, float direction, float min, float max, ref float tMin, ref float tMax)
    {
        if (MathF.Abs(direction) < AxisEpsilon)
        {
            return origin >= min && origin <= max;
        }

        float t1 = (min - origin) / direction;
        float t2 = (max - origin) / direction;
        if (t1 > t2)
        {
            (t1, t2) = (t2, t1);
        }

        tMin = MathF.Max(tMin, t1);
        tMax = MathF.Min(tMax, t2);
        return tMin <= tMax;
    }

    private static bool IsFinite(Vector3 value)
        => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}

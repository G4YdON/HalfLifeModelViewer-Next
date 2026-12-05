using System.Numerics;
using HalfLifeModelViewer.Core.Animation;
using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer.Core.Editing;

/// <summary>
/// 把绝对变换写到文档上。所有结果都从加载时的基线重新计算，因此同一个变换重复执行结果不变，
/// 而不是像参考项目那样在上一次结果上继续累加。
/// </summary>
public static class ModelTransformer
{
    /// <summary>按 <paramref name="transform"/> 重写文档中可变换的数据。</summary>
    public static void Apply(
        StudioModelDocument document,
        ModelGeometrySnapshot baseline,
        ModelTransform transform,
        TransformScaleFlags flags)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(baseline);

        Validate(transform);

        // 1. 骨骼：位置与位置缩放按缩放系数重算；旋转保持基线，随后统一应用绝对旋转。
        float boneScale = flags.HasFlag(TransformScaleFlags.Bones) ? transform.Scale : 1f;

        for (int i = 0; i < document.Bones.Count; i++)
        {
            StudioBone bone = document.Bones[i];
            SetVector(bone.Values, 0, baseline.BonePosition(i) * boneScale);
            SetVector(bone.Values, 3, baseline.BoneRotation(i));
            SetVector(bone.Scales, 0, baseline.BonePositionScale(i) * boneScale);
            SetVector(bone.Scales, 3, baseline.BoneRotationScale(i));
        }

        List<int> roots = FindRootBones(document.Bones);

        // 2. 绕所有根骨骼的中心旋转。根骨骼的旋转会经父子关系带动整棵骨骼。
        if (transform.HasRotation && roots.Count > 0)
        {
            Vector3 center = FindRotationCenter(document.Bones, roots);
            Matrix4x4 delta = StudioEuler.ToMatrix(transform.RotationDegrees * (MathF.PI / 180f));

            foreach (int index in roots)
            {
                StudioBone bone = document.Bones[index];

                Vector3 position = new(bone.Values[0], bone.Values[1], bone.Values[2]);
                Vector3 rotated = Rotate(position - center, delta) + center;
                SetVector(bone.Values, 0, rotated);

                Quaternion baselineRotation = StudioEuler.ToQuaternion(baseline.BoneRotation(index));
                Matrix4x4 total = Matrix4x4.Multiply(delta, StudioEuler.ToMatrix(baselineRotation));
                SetVector(bone.Values, 3, StudioEuler.ToEuler(total));
            }
        }

        // 3. 根骨骼平移；所有顶点与子骨骼都跟随根骨骼。
        if (transform.HasOffset)
        {
            foreach (int index in roots)
            {
                StudioBone bone = document.Bones[index];
                Vector3 position = new Vector3(bone.Values[0], bone.Values[1], bone.Values[2]) + transform.Offset;
                SetVector(bone.Values, 0, position);
            }
        }

        // 4. 顶点：顶点是骨骼局部坐标，缩放直接乘到位置上。
        float meshScale = flags.HasFlag(TransformScaleFlags.Meshes) ? transform.Scale : 1f;
        for (int part = 0; part < document.BodyParts.Count; part++)
        {
            IReadOnlyList<StudioSubModel> subModels = document.BodyParts[part].SubModels;

            for (int model = 0; model < subModels.Count; model++)
            {
                StudioSubModel subModel = subModels[model];
                Vector3[] source = baseline.VertexPositions(part, model);

                if (source.Length != subModel.Vertices.Count)
                {
                    throw new InvalidOperationException(
                        "The model geometry changed since the baseline was captured; the transform cannot be applied.");
                }

                var vertices = new StudioVertex[source.Length];
                for (int vertex = 0; vertex < vertices.Length; vertex++)
                {
                    vertices[vertex] = new StudioVertex(
                        source[vertex] * meshScale,
                        subModel.Vertices[vertex].Bone);
                }

                subModel.Vertices = vertices;
            }
        }

        // 5. 碰撞盒、序列包围盒、视点与附件原点按各自开关缩放。
        float hitboxScale = flags.HasFlag(TransformScaleFlags.Hitboxes) ? transform.Scale : 1f;
        for (int i = 0; i < document.Hitboxes.Count; i++)
        {
            (Vector3 min, Vector3 max) = baseline.Hitbox(i);
            document.Hitboxes[i].Min = min * hitboxScale;
            document.Hitboxes[i].Max = max * hitboxScale;
        }

        float sequenceScale = flags.HasFlag(TransformScaleFlags.SequenceBounds) ? transform.Scale : 1f;
        for (int i = 0; i < document.Sequences.Count; i++)
        {
            (Vector3 min, Vector3 max) = baseline.SequenceBounds(i);
            document.Sequences[i].BoundsMin = min * sequenceScale;
            document.Sequences[i].BoundsMax = max * sequenceScale;
        }

        if (flags.HasFlag(TransformScaleFlags.EyePosition))
        {
            document.Header.EyePosition = baseline.EyePosition * transform.Scale;
        }
        else
        {
            document.Header.EyePosition = baseline.EyePosition;
        }

        float attachmentScale = flags.HasFlag(TransformScaleFlags.Attachments) ? transform.Scale : 1f;
        for (int i = 0; i < document.Attachments.Count; i++)
        {
            document.Attachments[i].Origin = baseline.AttachmentOrigin(i) * attachmentScale;
        }
    }

    /// <summary>把所有根骨骼的索引按数组顺序列出。</summary>
    public static List<int> FindRootBones(IReadOnlyList<StudioBone> bones)
    {
        ArgumentNullException.ThrowIfNull(bones);

        var roots = new List<int>();
        for (int i = 0; i < bones.Count; i++)
        {
            if (bones[i].ParentIndex < 0)
            {
                roots.Add(i);
            }
        }

        return roots;
    }

    /// <summary>
    /// 旋转中心：先取所有根骨骼位置的平均值，再选离这个平均值最近的根骨骼位置。
    /// 与参考项目的 <c>FindAverageOfRootBones</c> / <c>FindNearestRootBone</c> 一致。
    /// </summary>
    public static Vector3 FindRotationCenter(IReadOnlyList<StudioBone> bones, IReadOnlyList<int> roots)
    {
        ArgumentNullException.ThrowIfNull(bones);
        ArgumentNullException.ThrowIfNull(roots);

        if (roots.Count == 0)
        {
            return Vector3.Zero;
        }

        var center = Vector3.Zero;
        foreach (int index in roots)
        {
            center += BonePosition(bones[index]);
        }

        center /= roots.Count;

        Vector3 nearest = center;
        float best = float.MaxValue;

        foreach (int index in roots)
        {
            Vector3 position = BonePosition(bones[index]);
            float distance = Vector3.DistanceSquared(position, center);

            if (distance < best)
            {
                best = distance;
                nearest = position;
            }
        }

        return nearest;
    }

    private static Vector3 BonePosition(StudioBone bone)
        => new(bone.Values[0], bone.Values[1], bone.Values[2]);

    /// <summary>列向量约定的矩阵乘向量；不使用 <see cref="Vector3.Transform"/> 的行向量约定。</summary>
    private static Vector3 Rotate(Vector3 value, Matrix4x4 matrix)
        => new(
            (value.X * matrix.M11) + (value.Y * matrix.M12) + (value.Z * matrix.M13),
            (value.X * matrix.M21) + (value.Y * matrix.M22) + (value.Z * matrix.M23),
            (value.X * matrix.M31) + (value.Y * matrix.M32) + (value.Z * matrix.M33));

    private static void SetVector(float[] target, int offset, Vector3 value)
    {
        target[offset] = value.X;
        target[offset + 1] = value.Y;
        target[offset + 2] = value.Z;
    }

    private static void Validate(in ModelTransform transform)
    {
        if (!float.IsFinite(transform.Scale) || transform.Scale <= 0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(transform), transform.Scale, "Scale must be a positive finite number.");
        }

        if (!IsFinite(transform.RotationDegrees))
        {
            throw new ArgumentOutOfRangeException(
                nameof(transform), transform.RotationDegrees, "Rotation must be finite.");
        }

        if (!IsFinite(transform.Offset))
        {
            throw new ArgumentOutOfRangeException(
                nameof(transform), transform.Offset, "Offset must be finite.");
        }
    }

    private static bool IsFinite(Vector3 value)
        => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}

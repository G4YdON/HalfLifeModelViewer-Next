using System.Numerics;
using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer.Core.Editing;

/// <summary>
/// 整体变换会改到的模型数据的完整快照：骨骼静止值与缩放、顶点、碰撞盒、序列包围盒、
/// 视点、附件原点。文档加载时保存一份作为“绝对变换”的基线，命令撤销时再恢复执行前的快照。
/// </summary>
public sealed class ModelGeometrySnapshot
{
    private readonly Vector3[] _bonePositions;
    private readonly Vector3[] _boneRotations;
    private readonly Vector3[] _bonePositionScales;
    private readonly Vector3[] _boneRotationScales;
    private readonly Vector3[][][] _vertices;
    private readonly (Vector3 Min, Vector3 Max)[] _hitboxes;
    private readonly (Vector3 Min, Vector3 Max)[] _sequences;
    private readonly Vector3[] _attachmentOrigins;
    private readonly Vector3 _eyePosition;

    private ModelGeometrySnapshot(
        Vector3[] bonePositions,
        Vector3[] boneRotations,
        Vector3[] bonePositionScales,
        Vector3[] boneRotationScales,
        Vector3[][][] vertices,
        (Vector3 Min, Vector3 Max)[] hitboxes,
        (Vector3 Min, Vector3 Max)[] sequences,
        Vector3[] attachmentOrigins,
        Vector3 eyePosition)
    {
        _bonePositions = bonePositions;
        _boneRotations = boneRotations;
        _bonePositionScales = bonePositionScales;
        _boneRotationScales = boneRotationScales;
        _vertices = vertices;
        _hitboxes = hitboxes;
        _sequences = sequences;
        _attachmentOrigins = attachmentOrigins;
        _eyePosition = eyePosition;
    }

    /// <summary>复制文档里全部可被整体变换修改的数据。</summary>
    public static ModelGeometrySnapshot Capture(StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        int boneCount = document.Bones.Count;
        var positions = new Vector3[boneCount];
        var rotations = new Vector3[boneCount];
        var positionScales = new Vector3[boneCount];
        var rotationScales = new Vector3[boneCount];

        for (int i = 0; i < boneCount; i++)
        {
            StudioBone bone = document.Bones[i];
            positions[i] = new Vector3(bone.Values[0], bone.Values[1], bone.Values[2]);
            rotations[i] = new Vector3(bone.Values[3], bone.Values[4], bone.Values[5]);
            positionScales[i] = new Vector3(bone.Scales[0], bone.Scales[1], bone.Scales[2]);
            rotationScales[i] = new Vector3(bone.Scales[3], bone.Scales[4], bone.Scales[5]);
        }

        var vertices = new Vector3[document.BodyParts.Count][][];
        for (int part = 0; part < document.BodyParts.Count; part++)
        {
            IReadOnlyList<StudioSubModel> subModels = document.BodyParts[part].SubModels;
            vertices[part] = new Vector3[subModels.Count][];

            for (int model = 0; model < subModels.Count; model++)
            {
                IReadOnlyList<StudioVertex> source = subModels[model].Vertices;
                var copy = new Vector3[source.Count];
                for (int vertex = 0; vertex < source.Count; vertex++)
                {
                    copy[vertex] = source[vertex].Position;
                }

                vertices[part][model] = copy;
            }
        }

        var hitboxes = new (Vector3 Min, Vector3 Max)[document.Hitboxes.Count];
        for (int i = 0; i < hitboxes.Length; i++)
        {
            hitboxes[i] = (document.Hitboxes[i].Min, document.Hitboxes[i].Max);
        }

        var sequences = new (Vector3 Min, Vector3 Max)[document.Sequences.Count];
        for (int i = 0; i < sequences.Length; i++)
        {
            sequences[i] = (document.Sequences[i].BoundsMin, document.Sequences[i].BoundsMax);
        }

        var attachments = new Vector3[document.Attachments.Count];
        for (int i = 0; i < attachments.Length; i++)
        {
            attachments[i] = document.Attachments[i].Origin;
        }

        return new ModelGeometrySnapshot(
            positions,
            rotations,
            positionScales,
            rotationScales,
            vertices,
            hitboxes,
            sequences,
            attachments,
            document.Header.EyePosition);
    }

    /// <summary>把快照写回文档；数组长度必须与文档一致。</summary>
    public void Restore(StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (_bonePositions.Length != document.Bones.Count
            || _hitboxes.Length != document.Hitboxes.Count
            || _sequences.Length != document.Sequences.Count
            || _attachmentOrigins.Length != document.Attachments.Count
            || _vertices.Length != document.BodyParts.Count)
        {
            throw new InvalidOperationException(
                "The model geometry changed since this snapshot was taken; the transform cannot be restored.");
        }

        for (int i = 0; i < document.Bones.Count; i++)
        {
            StudioBone bone = document.Bones[i];
            SetVector(bone.Values, 0, _bonePositions[i]);
            SetVector(bone.Values, 3, _boneRotations[i]);
            SetVector(bone.Scales, 0, _bonePositionScales[i]);
            SetVector(bone.Scales, 3, _boneRotationScales[i]);
        }

        for (int part = 0; part < document.BodyParts.Count; part++)
        {
            IReadOnlyList<StudioSubModel> subModels = document.BodyParts[part].SubModels;
            if (subModels.Count != _vertices[part].Length)
            {
                throw new InvalidOperationException(
                    "The model geometry changed since this snapshot was taken; the transform cannot be restored.");
            }

            for (int model = 0; model < subModels.Count; model++)
            {
                StudioSubModel subModel = subModels[model];
                Vector3[] source = _vertices[part][model];

                if (source.Length != subModel.Vertices.Count)
                {
                    throw new InvalidOperationException(
                        "The model geometry changed since this snapshot was taken; the transform cannot be restored.");
                }

                var restored = new StudioVertex[source.Length];
                for (int vertex = 0; vertex < restored.Length; vertex++)
                {
                    restored[vertex] = new StudioVertex(source[vertex], subModel.Vertices[vertex].Bone);
                }

                subModel.Vertices = restored;
            }
        }

        for (int i = 0; i < document.Hitboxes.Count; i++)
        {
            document.Hitboxes[i].Min = _hitboxes[i].Min;
            document.Hitboxes[i].Max = _hitboxes[i].Max;
        }

        for (int i = 0; i < document.Sequences.Count; i++)
        {
            document.Sequences[i].BoundsMin = _sequences[i].Min;
            document.Sequences[i].BoundsMax = _sequences[i].Max;
        }

        for (int i = 0; i < document.Attachments.Count; i++)
        {
            document.Attachments[i].Origin = _attachmentOrigins[i];
        }

        document.Header.EyePosition = _eyePosition;
    }

    internal Vector3 BonePosition(int index) => _bonePositions[index];

    internal Vector3 BoneRotation(int index) => _boneRotations[index];

    internal Vector3 BonePositionScale(int index) => _bonePositionScales[index];

    internal Vector3 BoneRotationScale(int index) => _boneRotationScales[index];

    internal Vector3[] VertexPositions(int part, int model) => _vertices[part][model];

    internal (Vector3 Min, Vector3 Max) Hitbox(int index) => _hitboxes[index];

    internal (Vector3 Min, Vector3 Max) SequenceBounds(int index) => _sequences[index];

    internal Vector3 AttachmentOrigin(int index) => _attachmentOrigins[index];

    internal Vector3 EyePosition => _eyePosition;

    private static void SetVector(float[] target, int offset, Vector3 value)
    {
        target[offset] = value.X;
        target[offset + 1] = value.Y;
        target[offset + 2] = value.Z;
    }
}

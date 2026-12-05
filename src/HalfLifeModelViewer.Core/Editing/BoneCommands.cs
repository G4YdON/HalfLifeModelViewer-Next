using System.Numerics;
using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer.Core.Editing;

/// <summary>
/// 一根骨骼的可编辑字段快照：名称、三个位移值与缩放、三个旋转值与缩放。
/// 与参考项目 Bones 面板的 Name / Position / PositionScale / Rotation / RotationScale 对应。
/// </summary>
public readonly record struct BoneState(
    string Name,
    Vector3 Position,
    Vector3 PositionScale,
    Vector3 Rotation,
    Vector3 RotationScale)
{
    public static BoneState From(StudioBone bone)
    {
        ArgumentNullException.ThrowIfNull(bone);

        return new BoneState(
            bone.Name,
            new Vector3(bone.Values[0], bone.Values[1], bone.Values[2]),
            new Vector3(bone.Scales[0], bone.Scales[1], bone.Scales[2]),
            new Vector3(bone.Values[3], bone.Values[4], bone.Values[5]),
            new Vector3(bone.Scales[3], bone.Scales[4], bone.Scales[5]));
    }
}

/// <summary>
/// 修改一根骨骼的名称与 12 个数值（6 个静止值 + 6 个缩放）。名称与数值都会影响姿态计算，
/// 保存时由 <see cref="StudioModelWriter"/> 就地改写 112 字节的骨骼表项。
/// </summary>
public sealed class SetBonePropertiesCommand(int boneIndex, BoneState state) : IModelCommand
{
    /// <summary>名称字段 32 字节，留一个结尾零。</summary>
    public const int MaxNameBytes = 31;

    private readonly int _boneIndex = boneIndex;
    private readonly BoneState _state = state;
    private BoneState _oldState;

    public string Title => "Change Bone";

    public ModelChangeKind ChangeKind => ModelChangeKind.Bones;

    public void Execute(StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        Validate(document);

        StudioBone bone = Get(document);
        _oldState = BoneState.From(bone);
        Apply(bone, _state);
    }

    public void Undo(StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        Apply(Get(document), _oldState);
    }

    /// <summary>
    /// 名称能否写进 <c>name[32]</c>：Windows-1252 可编码、不超过 31 字节、非空，
    /// 且（改名的前提下）不与其它骨骼重名。未改名的值直接视为合法。
    /// </summary>
    public static bool IsValidName(StudioModelDocument document, int boneIndex, string name)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(name);

        if (name.Length > MaxNameBytes || !NameCodec.TryEncode(name, MaxNameBytes, out _))
        {
            return false;
        }

        var bones = document.Bones;
        if ((uint)boneIndex >= (uint)bones.Count)
        {
            return false;
        }

        if (string.Equals(name, bones[boneIndex].Name, StringComparison.Ordinal))
        {
            return true;
        }

        if (name.Length == 0)
        {
            return false;
        }

        for (int i = 0; i < bones.Count; i++)
        {
            if (i != boneIndex && string.Equals(bones[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private void Validate(StudioModelDocument document)
    {
        if ((uint)_boneIndex >= (uint)document.Bones.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(_boneIndex));
        }

        if (!IsValidName(document, _boneIndex, _state.Name ?? string.Empty))
        {
            throw new ArgumentOutOfRangeException(nameof(_state), _state.Name, "Bone name is not valid.");
        }

        if (!IsFinite(_state.Position) || !IsFinite(_state.PositionScale)
            || !IsFinite(_state.Rotation) || !IsFinite(_state.RotationScale))
        {
            throw new ArgumentOutOfRangeException(nameof(_state), "Bone values and scales must be finite.");
        }
    }

    private static void Apply(StudioBone bone, BoneState state)
    {
        bone.Name = state.Name ?? string.Empty;
        bone.Values[0] = state.Position.X;
        bone.Values[1] = state.Position.Y;
        bone.Values[2] = state.Position.Z;
        bone.Values[3] = state.Rotation.X;
        bone.Values[4] = state.Rotation.Y;
        bone.Values[5] = state.Rotation.Z;
        bone.Scales[0] = state.PositionScale.X;
        bone.Scales[1] = state.PositionScale.Y;
        bone.Scales[2] = state.PositionScale.Z;
        bone.Scales[3] = state.RotationScale.X;
        bone.Scales[4] = state.RotationScale.Y;
        bone.Scales[5] = state.RotationScale.Z;
    }

    private static bool IsFinite(Vector3 value)
        => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private StudioBone Get(StudioModelDocument document)
    {
        var bones = document.Bones;
        return (uint)_boneIndex < (uint)bones.Count
            ? bones[_boneIndex]
            : throw new ArgumentOutOfRangeException(nameof(_boneIndex));
    }
}

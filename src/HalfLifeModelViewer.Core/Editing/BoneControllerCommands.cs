using System.Numerics;
using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer.Core.Editing;

/// <summary>
/// 骨骼控制器可编辑字段的快照：Start/End/Rest、用户控制器序号、类型位标志与所驱动的骨骼。
/// <see cref="Type"/> 为 0 表示未连接任何骨骼轴；连接时是 <c>1 &lt;&lt; axis</c>。
/// </summary>
public readonly record struct BoneControllerState(
    float Start,
    float End,
    int Rest,
    int UserIndex,
    int Type,
    int BoneIndex)
{
    public static BoneControllerState From(StudioBoneController controller)
        => new(controller.Start, controller.End, controller.Rest, controller.UserIndex, controller.Type, controller.BoneIndex);

    /// <summary>把控制器连接到指定骨骼轴（0–5）。</summary>
    public static BoneControllerState OnBoneAxis(
        float start,
        float end,
        int rest,
        int userIndex,
        int boneIndex,
        int axis)
        => new(start, end, rest, userIndex, 1 << axis, boneIndex);
}

/// <summary>
/// 修改一个骨骼控制器的数值与所驱动的骨骼轴，对应参考项目 Bone Controllers 页里的
/// Start / End / Rest / Index / Bone / Axis 条目。连接关系同时写在控制器表与骨骼轴表里，
/// 保存时由 <see cref="StudioModelWriter"/> 一并写回。
/// </summary>
public sealed class SetBoneControllerStateCommand : IModelCommand
{
    private const int AxisCount = StudioBone.AxisCount;
    private const int ControllerAxisMask = 0x3F;

    private readonly int _controllerIndex;
    private readonly BoneControllerState _state;
    private BoneControllerState[] _oldStates = [];
    private int[] _oldAxisRefs = [];

    public SetBoneControllerStateCommand(int controllerIndex, BoneControllerState state)
    {
        _controllerIndex = controllerIndex;
        _state = state;
    }

    public string Title => "Change bone controller";

    public ModelChangeKind ChangeKind => ModelChangeKind.BoneControllers;

    public void Execute(StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        Validate(document);

        StudioBoneController target = document.BoneControllers[_controllerIndex];

        // 先整份快照：新连接若占用了别的控制器所在的轴，撤销时要能把它一起还原。
        _oldStates = new BoneControllerState[document.BoneControllers.Count];
        for (int i = 0; i < _oldStates.Length; i++)
        {
            _oldStates[i] = BoneControllerState.From(document.BoneControllers[i]);
        }

        _oldAxisRefs = CaptureAxisRefs(document);

        Apply(document, target, _state);
    }

    public void Undo(StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        for (int i = 0; i < _oldStates.Length && i < document.BoneControllers.Count; i++)
        {
            RestoreFields(document.BoneControllers[i], _oldStates[i]);
        }

        // 再按快照重建骨骼轴的控制器引用，覆盖新连接造成的改动。
        for (int bone = 0; bone < document.Bones.Count; bone++)
        {
            for (int axis = 0; axis < AxisCount; axis++)
            {
                int controller = _oldAxisRefs[bone * AxisCount + axis];
                document.Bones[bone].Controllers[axis] =
                    (uint)controller < (uint)document.BoneControllers.Count
                        ? document.BoneControllers[controller]
                        : null;
            }
        }
    }

    private void Validate(StudioModelDocument document)
    {
        if ((uint)_controllerIndex >= (uint)document.BoneControllers.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(_controllerIndex));
        }

        if (!float.IsFinite(_state.Start) || !float.IsFinite(_state.End))
        {
            throw new ArgumentOutOfRangeException(nameof(_state), "Start and End must be finite.");
        }

        if (_state.UserIndex is < 0 or > 7)
        {
            throw new ArgumentOutOfRangeException(nameof(_state), _state.UserIndex, "Controller index must be 0–7.");
        }

        if (_state.BoneIndex < -1 || _state.BoneIndex >= document.Bones.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(_state), _state.BoneIndex, "Bone index is out of range.");
        }

        int axisBits = _state.Type & ControllerAxisMask;
        if (axisBits != 0 && !BitOperations.IsPow2(axisBits))
        {
            throw new ArgumentOutOfRangeException(nameof(_state), _state.Type, "Controller type must reference a single axis.");
        }

        if ((axisBits == 0) != (_state.BoneIndex == -1))
        {
            throw new ArgumentOutOfRangeException(
                nameof(_state), "A bone controller must reference a bone and exactly one axis, or neither.");
        }
    }

    private static void Apply(StudioModelDocument document, StudioBoneController target, BoneControllerState state)
    {
        // 先断开这个控制器在所有骨骼轴上的旧引用。
        foreach (StudioBone bone in document.Bones)
        {
            for (int axis = 0; axis < AxisCount; axis++)
            {
                if (ReferenceEquals(bone.Controllers[axis], target))
                {
                    bone.Controllers[axis] = null;
                }
            }
        }

        RestoreFields(target, state);

        int axisBits = state.Type & ControllerAxisMask;
        if (axisBits == 0 || (uint)state.BoneIndex >= (uint)document.Bones.Count)
        {
            return;
        }

        int axisIndex = BitOperations.TrailingZeroCount(axisBits);
        StudioBone targetBone = document.Bones[state.BoneIndex];
        StudioBoneController? displaced = targetBone.Controllers[axisIndex];

        // 一个轴只保留一个控制器；被顶掉的那个彻底断开，避免留下指向它的无效引用。
        if (displaced is not null && !ReferenceEquals(displaced, target))
        {
            foreach (StudioBone bone in document.Bones)
            {
                for (int axis = 0; axis < AxisCount; axis++)
                {
                    if (ReferenceEquals(bone.Controllers[axis], displaced))
                    {
                        bone.Controllers[axis] = null;
                    }
                }
            }

            displaced.BoneIndex = -1;
            displaced.Type = 0;
        }

        targetBone.Controllers[axisIndex] = target;
    }

    private static void RestoreFields(StudioBoneController controller, BoneControllerState state)
    {
        controller.Start = state.Start;
        controller.End = state.End;
        controller.Rest = state.Rest;
        controller.UserIndex = state.UserIndex;
        controller.Type = state.Type;
        controller.BoneIndex = state.BoneIndex;
    }

    private static int[] CaptureAxisRefs(StudioModelDocument document)
    {
        var indices = new Dictionary<StudioBoneController, int>(document.BoneControllers.Count);
        for (int i = 0; i < document.BoneControllers.Count; i++)
        {
            indices[document.BoneControllers[i]] = i;
        }

        var refs = new int[document.Bones.Count * AxisCount];
        for (int bone = 0; bone < document.Bones.Count; bone++)
        {
            for (int axis = 0; axis < AxisCount; axis++)
            {
                StudioBoneController? controller = document.Bones[bone].Controllers[axis];
                refs[(bone * AxisCount) + axis] =
                    controller is not null && indices.TryGetValue(controller, out int index) ? index : -1;
            }
        }

        return refs;
    }
}

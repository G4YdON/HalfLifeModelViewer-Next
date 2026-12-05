using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer.Core.Animation;

/// <summary>按序列、混合轴与控制器输入计算模型空间骨骼矩阵。</summary>
public static class BoneAnimator
{
    private const int AxisCount = StudioBone.AxisCount;

    /// <summary>mstudioanim_t 为 6 个 16 位偏移。</summary>
    private const int AnimationEntrySize = AxisCount * sizeof(ushort);

    /// <summary>
    /// mstudioanimvalue_t 为 2 字节：valid/total 与 16 位数值共用同一空间。
    /// 若按 4 字节推进，所有采样都会偏移到相邻记录，姿态完全错乱。
    /// </summary>
    private const int AnimationValueSize = sizeof(short);

    /// <summary>总状态数不超过该值时使用栈内存，避免每帧分配。</summary>
    private const int StackStateLimit = 512;

    /// <summary>
    /// 计算骨骼矩阵。矩阵为行向量约定，可直接用于渲染；
    /// 数量不足 <paramref name="boneMatrices"/> 长度时只写入前 <c>Bones.Count</c> 项。
    /// </summary>
    public static void Evaluate(
        StudioModelDocument document,
        in PoseInputs inputs,
        Span<Matrix4x4> boneMatrices)
    {
        ArgumentNullException.ThrowIfNull(document);

        int boneCount = document.Bones.Count;
        if (boneCount == 0)
        {
            return;
        }

        if (boneMatrices.Length < boneCount)
        {
            throw new ArgumentException(
                $"Bone matrix count {boneMatrices.Length} is less than bone count {boneCount}.",
                nameof(boneMatrices));
        }

        StudioSequence? sequence = ResolveSequence(document, inputs.SequenceIndex);
        AnimationTable table = default;
        bool hasTable = sequence is not null
            && sequence.BlendCount > 0
            && TryCreateTable(document, sequence, out table);

        int stateCount = 1;

        if (hasTable)
        {
            if (sequence!.BlendCount == 9 || sequence.BlendCount == 4)
            {
                stateCount = 4;
            }
            else if (sequence.BlendCount >= 2)
            {
                stateCount = 2;
            }
        }

        int totalStates = boneCount * stateCount;
        BoneState[]? rented = null;

        Span<BoneState> states = totalStates <= StackStateLimit
            ? stackalloc BoneState[totalStates]
            : (rented = ArrayPool<BoneState>.Shared.Rent(totalStates)).AsSpan(0, totalStates);

        try
        {
            Span<BoneState> primary = states[..boneCount];

            int controllerCount = document.BoneControllers.Count;
            Span<float> adjust = controllerCount <= 32
                ? stackalloc float[controllerCount]
                : new float[controllerCount];

            if (sequence is null)
            {
                // 静止姿态只应用用户显式设置的控制器输入，未设置时保持与模型静止值完全一致。
                CalculateBoneAdjust(document, inputs, adjust, explicitOnly: true);
                FillRestState(document.Bones, adjust, primary);
            }
            else
            {
                CalculateBoneAdjust(document, inputs, adjust);
                ResolveFrame(sequence, inputs.Frame, out int frame, out float fraction);

                if (!hasTable)
                {
                    CalculateState(
                        document, sequence, table, false, 0, frame, fraction, adjust, primary);
                }
                else if (sequence.BlendCount == 9)
                {
                    EvaluateNineWay(
                        document, sequence, table, frame, fraction, adjust, states, boneCount, inputs);
                }
                else if (sequence.BlendCount == 4)
                {
                    EvaluateFourWay(
                        document, sequence, table, frame, fraction, adjust, states, boneCount, inputs);
                }
                else if (sequence.BlendCount >= 2)
                {
                    Span<BoneState> secondary = states.Slice(boneCount, boneCount);

                    CalculateState(
                        document, sequence, table, true, 0, frame, fraction, adjust, primary);
                    CalculateState(
                        document, sequence, table, true, 1, frame, fraction, adjust, secondary);

                    SlerpBones(inputs.BlendX / 255f, secondary, primary);
                }
                else
                {
                    CalculateState(
                        document, sequence, table, true, 0, frame, fraction, adjust, primary);
                }
            }

            Vector3 scale = inputs.Scale == Vector3.Zero ? Vector3.One : inputs.Scale;
            BuildMatrices(document, scale, primary, boneMatrices);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<BoneState>.Shared.Return(rented);
            }
        }
    }

    private static StudioSequence? ResolveSequence(StudioModelDocument document, int index)
    {
        if (index < 0)
        {
            return null;
        }

        if (index < document.Sequences.Count)
        {
            return document.Sequences[index];
        }

        // 与参考实现一致：越界序号回落到序列 0。
        return document.Sequences.Count > 0 ? document.Sequences[0] : null;
    }

    private static bool TryCreateTable(
        StudioModelDocument document,
        StudioSequence sequence,
        out AnimationTable table)
    {
        table = default;

        int groupIndex = sequence.SequenceGroup;

        if ((uint)groupIndex >= (uint)document.SequenceGroups.Count)
        {
            return false;
        }

        StudioSequenceGroup group = document.SequenceGroups[groupIndex];

        if (!group.IsLoaded)
        {
            return false;
        }

        ReadOnlySpan<byte> data = group.Data.Span;

        // 组 0 的动画基址来自序列组条目的 unused2；外部组的偏移直接相对文件起点。
        int baseOffset = groupIndex == 0 ? group.AnimationBaseOffset : 0;
        long start = (long)baseOffset + sequence.AnimationIndex;
        long size = (long)sequence.BlendCount * document.Bones.Count * AnimationEntrySize;

        if (start < 0 || size < 0 || start + size > data.Length)
        {
            return false;
        }

        table = new AnimationTable(data, (int)start, document.Bones.Count, sequence.BlendCount);
        return true;
    }

    private static void ResolveFrame(
        StudioSequence sequence,
        float value,
        out int frame,
        out float fraction)
    {
        int last = Math.Max(sequence.FrameCount - 1, 0);

        if (!float.IsFinite(value) || value <= 0)
        {
            frame = 0;
            fraction = 0;
            return;
        }

        if (value >= last)
        {
            frame = last;
            fraction = 0;
            return;
        }

        frame = (int)value;
        fraction = value - frame;
    }

    /// <summary>
    /// 计算每路控制器的姿态修正量。序列播放时未设置的输入使用中性值；
    /// 静止姿态传入 <paramref name="explicitOnly"/>，只应用用户显式设置过的输入，
    /// 保证默认静止姿态与模型里的静止值完全一致。
    /// </summary>
    private static void CalculateBoneAdjust(
        StudioModelDocument document,
        in PoseInputs inputs,
        Span<float> adjust,
        bool explicitOnly = false)
    {
        adjust.Clear();

        for (int i = 0; i < document.BoneControllers.Count; i++)
        {
            StudioBoneController controller = document.BoneControllers[i];
            int userIndex = controller.UserIndex;
            float value;

            if (userIndex is >= 0 and <= 3)
            {
                byte? input = userIndex switch
                {
                    0 => inputs.Controller0,
                    1 => inputs.Controller1,
                    2 => inputs.Controller2,
                    _ => inputs.Controller3,
                };

                if (input is null && explicitOnly)
                {
                    continue;
                }

                byte raw = input ?? NeutralControllerValue(controller);

                if ((controller.Type & (int)StudioMotionFlags.Loop) != 0)
                {
                    value = (raw * (360f / 256f)) + controller.Start;
                }
                else
                {
                    float t = Math.Clamp(raw / 255f, 0f, 1f);
                    value = ((1f - t) * controller.Start) + (t * controller.End);
                }
            }
            else
            {
                if (explicitOnly && inputs.Mouth == 0)
                {
                    continue;
                }

                float t = Math.Min(1f, inputs.Mouth / 64f);
                value = ((1f - t) * controller.Start) + (t * controller.End);
            }

            StudioMotionFlags type = (StudioMotionFlags)(controller.Type & (int)StudioMotionFlags.Types);

            if (type is StudioMotionFlags.XRotation or StudioMotionFlags.YRotation or StudioMotionFlags.ZRotation)
            {
                value *= MathF.PI / 180f;
            }
            else if (type is not (StudioMotionFlags.X or StudioMotionFlags.Y or StudioMotionFlags.Z))
            {
                value = 0f;
            }

            if ((uint)controller.Index < (uint)adjust.Length)
            {
                adjust[controller.Index] = value;
            }
        }
    }

    /// <summary>
    /// 控制器输入的中性值：把角度 0 换算成 0–255 的字节。
    /// 与参考实现的 <c>SetController(i, 0)</c> 一致，即
    /// <c>255 * (0 - Start) / (End - Start)</c> 后截断并收敛到 0–255。
    /// </summary>
    private static byte NeutralControllerValue(StudioBoneController controller)
    {
        float span = controller.End - controller.Start;

        if (!float.IsFinite(span) || MathF.Abs(span) < 1e-4f)
        {
            return 0;
        }

        double setting = 255.0 * (0.0 - controller.Start) / span;
        return (byte)Math.Clamp(setting, 0.0, 255.0);
    }

    private static void FillRestState(IReadOnlyList<StudioBone> bones, ReadOnlySpan<float> adjust, Span<BoneState> state)
    {
        AnimationTable none = default;

        for (int i = 0; i < bones.Count; i++)
        {
            StudioBone bone = bones[i];

            state[i] = new BoneState(
                CalculatePosition(bone, i, none, false, 0, 0, 0, adjust),
                CalculateRotation(bone, i, none, false, 0, 0, 0, adjust));
        }
    }

    private static void CalculateState(
        StudioModelDocument document,
        StudioSequence sequence,
        in AnimationTable table,
        bool hasTable,
        int blendIndex,
        int frame,
        float fraction,
        ReadOnlySpan<float> adjust,
        Span<BoneState> state)
    {
        IReadOnlyList<StudioBone> bones = document.Bones;

        for (int i = 0; i < bones.Count; i++)
        {
            StudioBone bone = bones[i];

            Quaternion rotation = CalculateRotation(
                bone, i, table, hasTable, blendIndex, frame, fraction, adjust);
            Vector3 position = CalculatePosition(
                bone, i, table, hasTable, blendIndex, frame, fraction, adjust);

            state[i] = new BoneState(position, rotation);
        }

        int motionBone = sequence.MotionBone;

        if ((uint)motionBone < (uint)state.Length)
        {
            Vector3 position = state[motionBone].Position;
            int motionType = sequence.MotionType;

            if ((motionType & (int)StudioMotionFlags.X) != 0)
            {
                position.X = 0f;
            }

            if ((motionType & (int)StudioMotionFlags.Y) != 0)
            {
                position.Y = 0f;
            }

            if ((motionType & (int)StudioMotionFlags.Z) != 0)
            {
                position.Z = 0f;
            }

            state[motionBone] = new BoneState(position, state[motionBone].Rotation);
        }
    }

    private static Quaternion CalculateRotation(
        StudioBone bone,
        int boneIndex,
        in AnimationTable table,
        bool hasTable,
        int blendIndex,
        int frame,
        float fraction,
        ReadOnlySpan<float> adjust)
    {
        SampleRotationAxis(
            bone, boneIndex, 3, table, hasTable, blendIndex, frame, fraction, adjust,
            out float x1, out float x2);
        SampleRotationAxis(
            bone, boneIndex, 4, table, hasTable, blendIndex, frame, fraction, adjust,
            out float y1, out float y2);
        SampleRotationAxis(
            bone, boneIndex, 5, table, hasTable, blendIndex, frame, fraction, adjust,
            out float z1, out float z2);

        if (x1 == x2 && y1 == y2 && z1 == z2)
        {
            return CreateQuaternionFromEuler(x1, y1, z1);
        }

        Quaternion first = CreateQuaternionFromEuler(x1, y1, z1);
        Quaternion second = CreateQuaternionFromEuler(x2, y2, z2);

        return Quaternion.Slerp(first, second, fraction);
    }

    private static void SampleRotationAxis(
        StudioBone bone,
        int boneIndex,
        int axis,
        in AnimationTable table,
        bool hasTable,
        int blendIndex,
        int frame,
        float fraction,
        ReadOnlySpan<float> adjust,
        out float first,
        out float second)
    {
        float rest = bone.Values[axis];
        float scale = bone.Scales[axis];

        first = rest;
        second = rest;

        if (hasTable
            && table.TryGetAxisDataOffset(blendIndex, boneIndex, axis, out int dataOffset)
            && TrySampleRotation(table.Data, dataOffset, frame, out short v1, out short v2))
        {
            first = rest + (v1 * scale);
            second = rest + (v2 * scale);
        }

        StudioBoneController? controller = bone.Controllers[axis];

        if (controller is not null && (uint)controller.Index < (uint)adjust.Length)
        {
            float delta = adjust[controller.Index];
            first += delta;
            second += delta;
        }
    }

    private static Vector3 CalculatePosition(
        StudioBone bone,
        int boneIndex,
        in AnimationTable table,
        bool hasTable,
        int blendIndex,
        int frame,
        float fraction,
        ReadOnlySpan<float> adjust)
    {
        var position = new Vector3(bone.Values[0], bone.Values[1], bone.Values[2]);

        for (int axis = 0; axis < 3; axis++)
        {
            if (hasTable
                && table.TryGetAxisDataOffset(blendIndex, boneIndex, axis, out int dataOffset)
                && TrySamplePosition(table.Data, dataOffset, frame, fraction, out float value))
            {
                position[axis] += value * bone.Scales[axis];
            }

            StudioBoneController? controller = bone.Controllers[axis];

            if (controller is not null && (uint)controller.Index < (uint)adjust.Length)
            {
                position[axis] += adjust[controller.Index];
            }
        }

        return position;
    }

    private static void EvaluateNineWay(
        StudioModelDocument document,
        StudioSequence sequence,
        in AnimationTable table,
        int frame,
        float fraction,
        ReadOnlySpan<float> adjust,
        Span<BoneState> states,
        int boneCount,
        in PoseInputs inputs)
    {
        Span<BoneState> s0 = states[..boneCount];
        Span<BoneState> s1 = states.Slice(boneCount, boneCount);
        Span<BoneState> s2 = states.Slice(boneCount * 2, boneCount);
        Span<BoneState> s3 = states.Slice(boneCount * 3, boneCount);

        double blendX = inputs.BlendX;
        double blendY = inputs.BlendY;
        double interpolantX;
        double interpolantY;

        if (blendX > 127.0)
        {
            interpolantX = (blendX - 127.0) * 2;

            if (blendY > 127.0)
            {
                interpolantY = (blendY - 127.0) * 2;
                CalculateState(document, sequence, table, true, 4, frame, fraction, adjust, s0);
                CalculateState(document, sequence, table, true, 5, frame, fraction, adjust, s1);
                CalculateState(document, sequence, table, true, 7, frame, fraction, adjust, s2);
                CalculateState(document, sequence, table, true, 8, frame, fraction, adjust, s3);
            }
            else
            {
                interpolantY = blendY * 2;
                CalculateState(document, sequence, table, true, 1, frame, fraction, adjust, s0);
                CalculateState(document, sequence, table, true, 2, frame, fraction, adjust, s1);
                CalculateState(document, sequence, table, true, 4, frame, fraction, adjust, s2);
                CalculateState(document, sequence, table, true, 5, frame, fraction, adjust, s3);
            }
        }
        else
        {
            interpolantX = blendX * 2;

            if (blendY <= 127.0)
            {
                interpolantY = blendY * 2;
                CalculateState(document, sequence, table, true, 0, frame, fraction, adjust, s0);
                CalculateState(document, sequence, table, true, 1, frame, fraction, adjust, s1);
                CalculateState(document, sequence, table, true, 3, frame, fraction, adjust, s2);
                CalculateState(document, sequence, table, true, 4, frame, fraction, adjust, s3);
            }
            else
            {
                interpolantY = (blendY - 127.0) * 2;
                CalculateState(document, sequence, table, true, 3, frame, fraction, adjust, s0);
                CalculateState(document, sequence, table, true, 4, frame, fraction, adjust, s1);
                CalculateState(document, sequence, table, true, 6, frame, fraction, adjust, s2);
                CalculateState(document, sequence, table, true, 7, frame, fraction, adjust, s3);
            }
        }

        float sx = (float)(interpolantX / 255.0);
        SlerpBones(sx, s1, s0);
        SlerpBones(sx, s3, s2);
        SlerpBones((float)(interpolantY / 255.0), s2, s0);
    }

    private static void EvaluateFourWay(
        StudioModelDocument document,
        StudioSequence sequence,
        in AnimationTable table,
        int frame,
        float fraction,
        ReadOnlySpan<float> adjust,
        Span<BoneState> states,
        int boneCount,
        in PoseInputs inputs)
    {
        Span<BoneState> s0 = states[..boneCount];
        Span<BoneState> s1 = states.Slice(boneCount, boneCount);
        Span<BoneState> s2 = states.Slice(boneCount * 2, boneCount);
        Span<BoneState> s3 = states.Slice(boneCount * 3, boneCount);

        CalculateState(document, sequence, table, true, 0, frame, fraction, adjust, s0);
        CalculateState(document, sequence, table, true, 1, frame, fraction, adjust, s1);
        CalculateState(document, sequence, table, true, 2, frame, fraction, adjust, s2);
        CalculateState(document, sequence, table, true, 3, frame, fraction, adjust, s3);

        float sx = inputs.BlendX / 255f;
        SlerpBones(sx, s1, s0);
        SlerpBones(sx, s3, s2);
        SlerpBones(inputs.BlendY / 255f, s2, s0);
    }

    private static void SlerpBones(float s, ReadOnlySpan<BoneState> from, Span<BoneState> to)
    {
        s = Math.Clamp(s, 0f, 1f);
        float inverse = 1f - s;

        for (int i = 0; i < to.Length; i++)
        {
            to[i] = new BoneState(
                (to[i].Position * inverse) + (from[i].Position * s),
                Quaternion.Slerp(to[i].Rotation, from[i].Rotation, s));
        }
    }

    private static void BuildMatrices(
        StudioModelDocument document,
        Vector3 scale,
        ReadOnlySpan<BoneState> state,
        Span<Matrix4x4> boneMatrices)
    {
        Matrix4x4 scaleMatrix = Matrix4x4.CreateScale(scale);
        IReadOnlyList<StudioBone> bones = document.Bones;

        for (int i = 0; i < bones.Count; i++)
        {
            BoneState boneState = state[i];
            Quaternion rotation = boneState.Rotation;

            float lengthSquared = rotation.LengthSquared();
            rotation = lengthSquared > 1e-12f
                ? Quaternion.Normalize(rotation)
                : Quaternion.Identity;

            // 行向量约定：先旋转再平移，子骨骼再乘父骨骼矩阵。
            Matrix4x4 local = Matrix4x4.CreateFromQuaternion(rotation)
                * Matrix4x4.CreateTranslation(boneState.Position);

            int parent = bones[i].ParentIndex;

            boneMatrices[i] = parent >= 0 && parent < i
                ? local * boneMatrices[parent]
                : local * scaleMatrix;
        }
    }

    /// <summary>与 GoldSrc 的 AngleQuaternion 一致：先 X、再 Y、后 Z 的弧度旋转。</summary>
    private static Quaternion CreateQuaternionFromEuler(float x, float y, float z)
    {
        float sx = MathF.Sin(x * 0.5f);
        float cx = MathF.Cos(x * 0.5f);
        float sy = MathF.Sin(y * 0.5f);
        float cy = MathF.Cos(y * 0.5f);
        float sz = MathF.Sin(z * 0.5f);
        float cz = MathF.Cos(z * 0.5f);

        return new Quaternion(
            (sx * cy * cz) - (cx * sy * sz),
            (cx * sy * cz) + (sx * cy * sz),
            (cx * cy * sz) - (sx * sy * cz),
            (cx * cy * cz) + (sx * sy * sz));
    }

    private static bool TrySampleRotation(
        ReadOnlySpan<byte> data,
        int dataOffset,
        int frame,
        out short first,
        out short second)
    {
        first = 0;
        second = 0;

        if (!FindSpan(data, dataOffset, frame, out int cursor, out int valid, out int total, out int offsetInSpan))
        {
            return false;
        }

        if (valid > offsetInSpan)
        {
            if (!TryReadValue(data, cursor + ((offsetInSpan + 1) * AnimationValueSize), out first))
            {
                return false;
            }

            if (valid > offsetInSpan + 1)
            {
                return TryReadValue(
                    data, cursor + ((offsetInSpan + 2) * AnimationValueSize), out second);
            }

            if (total > offsetInSpan + 1)
            {
                second = first;
                return true;
            }

            return TryReadValue(
                data, cursor + ((valid + 2) * AnimationValueSize), out second);
        }

        if (!TryReadValue(data, cursor + (valid * AnimationValueSize), out first))
        {
            return false;
        }

        if (total > offsetInSpan + 1)
        {
            second = first;
            return true;
        }

        return TryReadValue(data, cursor + ((valid + 2) * AnimationValueSize), out second);
    }

    private static bool TrySamplePosition(
        ReadOnlySpan<byte> data,
        int dataOffset,
        int frame,
        float fraction,
        out float value)
    {
        value = 0;

        if (!FindSpan(data, dataOffset, frame, out int cursor, out int valid, out int total, out int offsetInSpan))
        {
            return false;
        }

        if (valid > offsetInSpan)
        {
            if (!TryReadValue(data, cursor + ((offsetInSpan + 1) * AnimationValueSize), out short first))
            {
                return false;
            }

            if (valid > offsetInSpan + 1)
            {
                if (!TryReadValue(
                    data, cursor + ((offsetInSpan + 2) * AnimationValueSize), out short second))
                {
                    return false;
                }

                value = (first * (1f - fraction)) + (second * fraction);
                return true;
            }

            value = first;
            return true;
        }

        if (!TryReadValue(data, cursor + (valid * AnimationValueSize), out short start))
        {
            return false;
        }

        if (total <= offsetInSpan + 1)
        {
            if (!TryReadValue(data, cursor + ((valid + 2) * AnimationValueSize), out short end))
            {
                return false;
            }

            value = (start * (1f - fraction)) + (end * fraction);
            return true;
        }

        value = start;
        return true;
    }

    private static bool FindSpan(
        ReadOnlySpan<byte> data,
        int dataOffset,
        int frame,
        out int cursor,
        out int valid,
        out int total,
        out int offsetInSpan)
    {
        cursor = dataOffset;
        valid = 0;
        total = 0;
        offsetInSpan = 0;
        int offset = frame;
        int guard = 0;

        while (true)
        {
            if (!TryReadHeader(data, cursor, out valid, out total))
            {
                return false;
            }

            if (total > offset)
            {
                break;
            }

            if (total == 0)
            {
                return false;
            }

            offset -= total;

            long next = (long)cursor + ((valid + 1) * AnimationValueSize);

            if (next < 0 || next + AnimationValueSize > data.Length)
            {
                return false;
            }

            cursor = (int)next;

            if (++guard > data.Length)
            {
                return false;
            }
        }

        offsetInSpan = offset;
        return true;
    }

    private static bool TryReadHeader(
        ReadOnlySpan<byte> data,
        int offset,
        out int valid,
        out int total)
    {
        valid = 0;
        total = 0;

        if (offset < 0 || offset + 2 > data.Length)
        {
            return false;
        }

        int raw = data[offset] | (data[offset + 1] << 8);
        valid = raw & 0xFF;
        total = (raw >> 8) & 0xFF;
        return true;
    }

    private static bool TryReadValue(ReadOnlySpan<byte> data, int offset, out short value)
    {
        value = 0;

        if (offset < 0 || offset + sizeof(short) > data.Length)
        {
            return false;
        }

        value = BinaryPrimitives.ReadInt16LittleEndian(data[offset..]);
        return true;
    }

    private struct BoneState
    {
        public BoneState(Vector3 position, Quaternion rotation)
        {
            Position = position;
            Rotation = rotation;
        }

        public Vector3 Position;

        public Quaternion Rotation;
    }

    /// <summary>某个序列组内的动画表视图。</summary>
    private readonly ref struct AnimationTable
    {
        public AnimationTable(ReadOnlySpan<byte> data, int baseOffset, int boneCount, int blendCount)
        {
            Data = data;
            BaseOffset = baseOffset;
            BoneCount = boneCount;
            BlendCount = blendCount;
        }

        public ReadOnlySpan<byte> Data { get; }

        public int BaseOffset { get; }

        private int BoneCount { get; }

        private int BlendCount { get; }

        public bool TryGetAxisDataOffset(int blend, int bone, int axis, out int dataOffset)
        {
            dataOffset = 0;

            if ((uint)blend >= (uint)BlendCount || (uint)bone >= (uint)BoneCount)
            {
                return false;
            }

            long entry = (long)BaseOffset
                + ((((long)blend * BoneCount) + bone) * AnimationEntrySize);

            if (entry < 0 || entry + AnimationEntrySize > Data.Length)
            {
                return false;
            }

            ushort relative = BinaryPrimitives.ReadUInt16LittleEndian(
                Data[((int)entry + (axis * sizeof(ushort)))..]);

            if (relative == 0)
            {
                return false;
            }

            long offset = entry + relative;

            if (offset < 0 || offset >= Data.Length)
            {
                return false;
            }

            dataOffset = (int)offset;
            return true;
        }
    }
}

using System.Numerics;
using HalfLifeModelViewer.Core.Animation;
using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

public sealed class AnimationTests
{
    [Fact]
    public void PlayerModel_EverySequenceAndFrame_ProducesFiniteOrthonormalMatrices()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        var matrices = new Matrix4x4[document.Bones.Count];

        foreach (StudioSequence sequence in document.Sequences)
        {
            for (int frame = 0; frame < sequence.FrameCount; frame++)
            {
                Evaluate(document, sequence.Index, frame, blendX: 128, matrices);
                AssertPose(matrices, sequence, frame);

                Evaluate(document, sequence.Index, frame + 0.5f, blendX: 128, matrices);
                AssertPose(matrices, sequence, frame + 0.5f);
            }
        }
    }

    [Fact]
    public void BindPose_UsesRestValuesAndScale()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        var matrices = new Matrix4x4[document.Bones.Count];

        BoneAnimator.Evaluate(
            document,
            new PoseInputs { SequenceIndex = -1, Scale = Vector3.One },
            matrices);

        StudioBone root = document.Bones[0];
        Assert.Equal(-1, root.ParentIndex);
        Assert.Equal(root.Values[0], matrices[0].M41, 3);
        Assert.Equal(root.Values[1], matrices[0].M42, 3);
        Assert.Equal(root.Values[2], matrices[0].M43, 3);
    }

    [Fact]
    public void BindPose_AppliesExplicitControllerInputs()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        var baseline = new Matrix4x4[document.Bones.Count];
        var driven = new Matrix4x4[document.Bones.Count];

        BoneAnimator.Evaluate(
            document,
            new PoseInputs { SequenceIndex = -1, Scale = Vector3.One },
            baseline);

        BoneAnimator.Evaluate(
            document,
            new PoseInputs
            {
                SequenceIndex = -1,
                Scale = Vector3.One,
                Controller0 = 255,
                Controller1 = 255,
                Controller2 = 255,
                Controller3 = 255,
                Mouth = 64,
            },
            driven);

        // Value 滑条需要实时影响静止姿态；未显式设置的输入（上一组）仍保持模型静止值。
        Assert.True(HasDifference(baseline, driven));
    }

    [Fact]
    public void ZeroScale_IsTreatedAsOne()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        var explicitOne = new Matrix4x4[document.Bones.Count];
        var implicitOne = new Matrix4x4[document.Bones.Count];

        BoneAnimator.Evaluate(
            document,
            new PoseInputs { SequenceIndex = -1, Scale = Vector3.One },
            explicitOne);

        BoneAnimator.Evaluate(
            document,
            new PoseInputs { SequenceIndex = -1 },
            implicitOne);

        AssertPoseEqual(explicitOne, implicitOne);
    }

    [Fact]
    public void SequenceAnimation_DiffersFromBindPose()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        var bindPose = new Matrix4x4[document.Bones.Count];
        var animated = new Matrix4x4[document.Bones.Count];

        BoneAnimator.Evaluate(
            document,
            new PoseInputs { SequenceIndex = -1, Scale = Vector3.One },
            bindPose);

        BoneAnimator.Evaluate(
            document,
            new PoseInputs { SequenceIndex = 0, Frame = 0, Scale = Vector3.One },
            animated);

        Assert.True(HasDifference(bindPose, animated), "Sequence 0 frame 0 is identical to bone pose.");
    }

    [Fact]
    public void SequenceFrames_ProduceDifferentPoses()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        StudioSequence sequence = document.Sequences[0];
        var first = new Matrix4x4[document.Bones.Count];
        var middle = new Matrix4x4[document.Bones.Count];

        Evaluate(document, sequence.Index, 0, blendX: 0, first);
        // 循环动画的末帧与首帧相同，因此取中间帧比较。
        Evaluate(document, sequence.Index, sequence.FrameCount / 2, blendX: 0, middle);

        Assert.True(HasDifference(first, middle), $"Sequence \"{sequence.Name}\" first and middle frames have identical poses.");
    }

    /// <summary>
    /// 固定姿态基准：数值来自参考实现（GoldSrc 动画采样）对同一文件的计算结果。
    /// 采样步长一旦出错（例如把 mstudioanimvalue_t 当成 4 字节），这里会立即失败。
    /// 这里显式传入原始字节 0，使基准只校验采样与矩阵构造，不受控制器默认值影响。
    /// </summary>
    [Fact]
    public void LookIdle_FirstFrame_MatchesReferencePose()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        StudioSequence sequence = document.Sequences.First(item => item.Name == "look_idle");
        var matrices = new Matrix4x4[document.Bones.Count];

        BoneAnimator.Evaluate(
            document,
            new PoseInputs
            {
                SequenceIndex = sequence.Index,
                Frame = 0,
                Scale = Vector3.One,
                Controller0 = 0,
                Controller1 = 0,
                Controller2 = 0,
                Controller3 = 0,
            },
            matrices);

        AssertTranslation(matrices, document, "Bip01", new Vector3(-3.297f, 0.356f, 1.541f));
        AssertTranslation(matrices, document, "Bip01 L Hand", new Vector3(3.189f, -6.914f, 0.525f));
        AssertTranslation(matrices, document, "Bip01 Head", new Vector3(-3.095f, -1.229f, 27.131f));
        AssertTranslation(matrices, document, "Bip01 R Foot", new Vector3(-9.777f, -3.331f, -32.069f));
    }

    /// <summary>
    /// 未指定控制器输入时必须取“角度 0”，而不是原始字节 0。
    /// 参考查看器以 <c>SetController(i, 0)</c> 初始化，对 ±30° 的脊柱控制器即字节 127；
    /// 若取 0，每个脊柱骨骼都会额外旋转 −30°，模型整体扭转。
    /// </summary>
    [Fact]
    public void DefaultControllerInput_UsesNeutralAngle()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        Assert.NotEmpty(document.BoneControllers);

        foreach (StudioBoneController controller in document.BoneControllers)
        {
            Assert.Equal(-30f, controller.Start);
            Assert.Equal(30f, controller.End);
        }

        var defaults = new Matrix4x4[document.Bones.Count];
        var neutral = new Matrix4x4[document.Bones.Count];
        var rawZero = new Matrix4x4[document.Bones.Count];

        BoneAnimator.Evaluate(
            document,
            new PoseInputs { SequenceIndex = 0, Frame = 0, Scale = Vector3.One },
            defaults);

        BoneAnimator.Evaluate(
            document,
            new PoseInputs
            {
                SequenceIndex = 0,
                Frame = 0,
                Scale = Vector3.One,
                Controller0 = 127,
                Controller1 = 127,
                Controller2 = 127,
                Controller3 = 127,
            },
            neutral);

        BoneAnimator.Evaluate(
            document,
            new PoseInputs
            {
                SequenceIndex = 0,
                Frame = 0,
                Scale = Vector3.One,
                Controller0 = 0,
                Controller1 = 0,
                Controller2 = 0,
                Controller3 = 0,
            },
            rawZero);

        AssertPoseEqual(neutral, defaults);
        Assert.True(HasDifference(neutral, rawZero), "Raw byte 0 must not be the neutral default.");
    }

    private static void AssertTranslation(
        Matrix4x4[] matrices,
        StudioModelDocument document,
        string boneName,
        Vector3 expected)
    {
        int index = document.Bones.First(bone => bone.Name == boneName).Index;
        Vector3 actual = matrices[index].Translation;

        Assert.True(
            Vector3.Distance(expected, actual) < 0.01f,
            $"Bone \"{boneName}\" translation is {actual}, expected {expected}.");
    }

    [Fact]
    public void ControllerInput_ChangesAnimatedPose()    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        var neutral = new Matrix4x4[document.Bones.Count];
        var turned = new Matrix4x4[document.Bones.Count];

        BoneAnimator.Evaluate(
            document,
            new PoseInputs
            {
                SequenceIndex = 0,
                Frame = 0,
                Scale = Vector3.One,
                Controller0 = 0,
            },
            neutral);

        BoneAnimator.Evaluate(
            document,
            new PoseInputs
            {
                SequenceIndex = 0,
                Frame = 0,
                Scale = Vector3.One,
                Controller0 = 255,
            },
            turned);

        Assert.True(HasDifference(neutral, turned), "Controller 0 did not change the sequence pose.");
    }

    [Fact]
    public void BlendInput_SelectsSecondAnimation()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        StudioSequence sequence = document.Sequences.First(item => item.BlendCount >= 2);
        var first = new Matrix4x4[document.Bones.Count];
        var second = new Matrix4x4[document.Bones.Count];

        BoneAnimator.Evaluate(
            document,
            new PoseInputs
            {
                SequenceIndex = sequence.Index,
                Frame = 0,
                Scale = Vector3.One,
                BlendX = 0,
            },
            first);

        BoneAnimator.Evaluate(
            document,
            new PoseInputs
            {
                SequenceIndex = sequence.Index,
                Frame = 0,
                Scale = Vector3.One,
                BlendX = 255,
            },
            second);

        Assert.True(HasDifference(first, second), $"The two blend directions of sequence \"{sequence.Name}\" have identical poses.");
    }

    [Fact]
    public void Scale_AppliesToAllBonePositions()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        var single = new Matrix4x4[document.Bones.Count];
        var doubled = new Matrix4x4[document.Bones.Count];

        BoneAnimator.Evaluate(
            document,
            new PoseInputs { SequenceIndex = 0, Frame = 0, Scale = Vector3.One },
            single);

        BoneAnimator.Evaluate(
            document,
            new PoseInputs { SequenceIndex = 0, Frame = 0, Scale = new Vector3(2f) },
            doubled);

        for (int i = 0; i < single.Length; i++)
        {
            Vector3 expected = single[i].Translation * 2f;
            Assert.Equal(expected.X, doubled[i].M41, 3);
            Assert.Equal(expected.Y, doubled[i].M42, 3);
            Assert.Equal(expected.Z, doubled[i].M43, 3);
        }
    }

    [Fact]
    public void FramePastEnd_ClampsToLastFrame()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        StudioSequence sequence = document.Sequences[0];
        int last = sequence.FrameCount - 1;
        var atEnd = new Matrix4x4[document.Bones.Count];
        var pastEnd = new Matrix4x4[document.Bones.Count];

        BoneAnimator.Evaluate(
            document,
            new PoseInputs { SequenceIndex = sequence.Index, Frame = last, Scale = Vector3.One },
            atEnd);

        BoneAnimator.Evaluate(
            document,
            new PoseInputs { SequenceIndex = sequence.Index, Frame = 100_000f, Scale = Vector3.One },
            pastEnd);

        AssertPoseEqual(atEnd, pastEnd);
    }

    [Fact]
    public void TooSmallMatrixBuffer_Throws()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        var matrices = new Matrix4x4[document.Bones.Count - 1];

        Assert.Throws<ArgumentException>(() => BoneAnimator.Evaluate(
            document,
            new PoseInputs { SequenceIndex = 0, Scale = Vector3.One },
            matrices));
    }

    private static void Evaluate(
        StudioModelDocument document,
        int sequenceIndex,
        float frame,
        byte blendX,
        Matrix4x4[] matrices)
    {
        BoneAnimator.Evaluate(
            document,
            new PoseInputs
            {
                SequenceIndex = sequenceIndex,
                Frame = frame,
                BlendX = blendX,
                Scale = Vector3.One,
            },
            matrices);
    }

    private static void AssertPose(Matrix4x4[] matrices, StudioSequence sequence, float frame)
    {
        for (int i = 0; i < matrices.Length; i++)
        {
            if (!IsFinite(matrices[i]) || !IsOrthonormal(matrices[i]))
            {
                Assert.Fail(
                    $"Sequence \"{sequence.Name}\" ({sequence.Index}) frame {frame} bone {i} matrix is invalid: {matrices[i]}.");
            }
        }
    }

    private static void AssertPoseEqual(Matrix4x4[] expected, Matrix4x4[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);

        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i]);
        }
    }

    private static bool HasDifference(Matrix4x4[] left, Matrix4x4[] right)
    {
        for (int i = 0; i < left.Length; i++)
        {
            if (left[i] != right[i])
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsFinite(in Matrix4x4 matrix)
    {
        return float.IsFinite(matrix.M11) && float.IsFinite(matrix.M12)
            && float.IsFinite(matrix.M13) && float.IsFinite(matrix.M14)
            && float.IsFinite(matrix.M21) && float.IsFinite(matrix.M22)
            && float.IsFinite(matrix.M23) && float.IsFinite(matrix.M24)
            && float.IsFinite(matrix.M31) && float.IsFinite(matrix.M32)
            && float.IsFinite(matrix.M33) && float.IsFinite(matrix.M34)
            && float.IsFinite(matrix.M41) && float.IsFinite(matrix.M42)
            && float.IsFinite(matrix.M43) && float.IsFinite(matrix.M44);
    }

    private static bool IsOrthonormal(in Matrix4x4 matrix)
    {
        var x = new Vector3(matrix.M11, matrix.M12, matrix.M13);
        var y = new Vector3(matrix.M21, matrix.M22, matrix.M23);
        var z = new Vector3(matrix.M31, matrix.M32, matrix.M33);

        const float tolerance = 1e-3f;

        return MathF.Abs(x.LengthSquared() - 1f) < tolerance
            && MathF.Abs(y.LengthSquared() - 1f) < tolerance
            && MathF.Abs(z.LengthSquared() - 1f) < tolerance
            && MathF.Abs(Vector3.Dot(x, y)) < tolerance
            && MathF.Abs(Vector3.Dot(x, z)) < tolerance
            && MathF.Abs(Vector3.Dot(y, z)) < tolerance
            && Vector3.Dot(Vector3.Cross(x, y), z) > 0.999f;
    }
}

using System.Numerics;
using HalfLifeModelViewer.Core.Animation;
using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

public sealed class ModelTransformTests
{
    private const float Tolerance = 1e-4f;

    [Fact]
    public void Apply_Identity_RestoresLoadedData()
    {
        StudioModelDocument document = Load();
        ModelGeometrySnapshot baseline = document.TransformBaseline;
        Vector3 vertexBefore = baseline.VertexPositions(0, 0)[0];
        StudioBone root = document.Bones[ModelTransformer.FindRootBones(document.Bones)[0]];
        var boneBefore = new Vector3(root.Values[0], root.Values[1], root.Values[2]);

        ModelTransformer.Apply(
            document,
            baseline,
            new ModelTransform(new Vector3(15f, -30f, 45f), 2.5f, new Vector3(3f, 4f, 5f)),
            TransformScaleFlags.All);
        ModelTransformer.Apply(document, baseline, ModelTransform.Identity, TransformScaleFlags.All);

        AssertClose(vertexBefore, document.BodyParts[0].SubModels[0].Vertices[0].Position);
        AssertClose(boneBefore, new Vector3(root.Values[0], root.Values[1], root.Values[2]));
        Assert.Equal(ModelTransform.Identity, document.Transform);
    }

    [Fact]
    public void Apply_Scale_IsAbsoluteAndIdempotent()
    {
        StudioModelDocument document = Load();
        ModelGeometrySnapshot baseline = document.TransformBaseline;
        var transform = new ModelTransform(Vector3.Zero, 2f, Vector3.Zero);

        ModelTransformer.Apply(document, baseline, transform, TransformScaleFlags.All);
        Vector3 first = document.BodyParts[0].SubModels[0].Vertices[0].Position;
        float boneScale = document.Bones[0].Scales[0];

        // 重复执行同一个目标：不是在上一次结果上再乘一次。
        ModelTransformer.Apply(document, baseline, transform, TransformScaleFlags.All);

        AssertClose(first, document.BodyParts[0].SubModels[0].Vertices[0].Position);
        AssertClose(baseline.VertexPositions(0, 0)[0] * 2f, first);
        Assert.Equal(boneScale, document.Bones[0].Scales[0], 4);
    }

    [Fact]
    public void Apply_Move_OffsetsEveryRootBoneAbsolutely()
    {
        StudioModelDocument document = Load();
        ModelGeometrySnapshot baseline = document.TransformBaseline;
        List<int> roots = ModelTransformer.FindRootBones(document.Bones);
        var offset = new Vector3(10f, -5f, 3f);

        ModelTransformer.Apply(
            document,
            baseline,
            new ModelTransform(Vector3.Zero, 1f, offset),
            TransformScaleFlags.All);

        foreach (int index in roots)
        {
            Vector3 before = baseline.BonePosition(index);
            Vector3 after = new(document.Bones[index].Values[0], document.Bones[index].Values[1], document.Bones[index].Values[2]);
            AssertClose(before + offset, after);
        }

        // 第二次应用同一绝对位移，结果不变。
        ModelTransformer.Apply(
            document,
            baseline,
            new ModelTransform(Vector3.Zero, 1f, offset),
            TransformScaleFlags.All);

        foreach (int index in roots)
        {
            Vector3 after = new(document.Bones[index].Values[0], document.Bones[index].Values[1], document.Bones[index].Values[2]);
            AssertClose(baseline.BonePosition(index) + offset, after);
        }
    }

    [Fact]
    public void Apply_Rotation_RotatesRootBonesAroundTheirCenter()
    {
        StudioModelDocument document = Load();
        ModelGeometrySnapshot baseline = document.TransformBaseline;
        List<int> roots = ModelTransformer.FindRootBones(document.Bones);
        Vector3 center = ModelTransformer.FindRotationCenter(document.Bones, roots);

        ModelTransformer.Apply(
            document,
            baseline,
            new ModelTransform(new Vector3(0f, 0f, 90f), 1f, Vector3.Zero),
            TransformScaleFlags.All);

        Matrix4x4 rotation = StudioEuler.ToMatrix(new Vector3(0f, 0f, MathF.PI / 2f));

        foreach (int index in roots)
        {
            Vector3 before = baseline.BonePosition(index) - center;
            Vector3 expected = Rotate(before, rotation) + center;
            Vector3 after = new(document.Bones[index].Values[0], document.Bones[index].Values[1], document.Bones[index].Values[2]);
            AssertClose(expected, after, 1e-3f);
        }

        // 再次应用同样的绝对旋转不会继续转 90°。
        ModelTransformer.Apply(
            document,
            baseline,
            new ModelTransform(new Vector3(0f, 0f, 90f), 1f, Vector3.Zero),
            TransformScaleFlags.All);

        foreach (int index in roots)
        {
            Vector3 expected = Rotate(baseline.BonePosition(index) - center, rotation) + center;
            Vector3 after = new(document.Bones[index].Values[0], document.Bones[index].Values[1], document.Bones[index].Values[2]);
            AssertClose(expected, after, 1e-3f);
        }
    }

    [Fact]
    public void Apply_ScaleFlags_LeaveUnselectedPartsAlone()
    {
        StudioModelDocument document = Load();
        ModelGeometrySnapshot baseline = document.TransformBaseline;
        Vector3 vertex = baseline.VertexPositions(0, 0)[0];
        Vector3 bone = baseline.BonePosition(0);
        Vector3 hitboxMin = baseline.Hitbox(0).Min;

        ModelTransformer.Apply(
            document,
            baseline,
            new ModelTransform(Vector3.Zero, 2f, Vector3.Zero),
            TransformScaleFlags.Meshes);

        AssertClose(vertex * 2f, document.BodyParts[0].SubModels[0].Vertices[0].Position);
        AssertClose(bone, new Vector3(
            document.Bones[0].Values[0], document.Bones[0].Values[1], document.Bones[0].Values[2]));
        AssertClose(hitboxMin, document.Hitboxes[0].Min);
    }

    [Fact]
    public void Command_UpdatesTransformState_AndUndoRedoRestoreGeometry()
    {
        StudioModelDocument document = Load();
        var stack = new UndoStack(document);
        Vector3 vertexBefore = document.BodyParts[0].SubModels[0].Vertices[0].Position;
        ModelTransform target = new(new Vector3(0f, 0f, 45f), 1.5f, new Vector3(1f, 2f, 3f));

        stack.Execute(new TransformModelCommand(document, target, TransformScaleFlags.All));

        Assert.Equal(target, document.Transform);
        Assert.NotEqual(vertexBefore, document.BodyParts[0].SubModels[0].Vertices[0].Position);
        Assert.True(document.IsModified);

        stack.Undo();
        Assert.Equal(ModelTransform.Identity, document.Transform);
        AssertClose(vertexBefore, document.BodyParts[0].SubModels[0].Vertices[0].Position);

        stack.Redo();
        Assert.Equal(target, document.Transform);
        Assert.NotEqual(vertexBefore, document.BodyParts[0].SubModels[0].Vertices[0].Position);
    }

    [Fact]
    public void StudioEuler_RoundTripsRegularAngles()
    {
        var cases = new[]
        {
            new Vector3(0.3f, -0.7f, 1.1f),
            new Vector3(0f, 0f, 0f),
            new Vector3(-1.2f, 0.4f, -2.0f),
        };

        foreach (Vector3 radians in cases)
        {
            Quaternion quaternion = StudioEuler.ToQuaternion(radians);
            Vector3 roundTrip = StudioEuler.ToEuler(StudioEuler.ToMatrix(quaternion));

            AssertClose(StudioEuler.ToMatrix(radians), StudioEuler.ToMatrix(roundTrip), 1e-4f);
        }
    }

    private static StudioModelDocument Load()
        => StudioModelLoader.Load(TestPaths.PlayerModel).Document;

    private static Vector3 Rotate(Vector3 value, Matrix4x4 matrix)
        => new(
            (value.X * matrix.M11) + (value.Y * matrix.M12) + (value.Z * matrix.M13),
            (value.X * matrix.M21) + (value.Y * matrix.M22) + (value.Z * matrix.M23),
            (value.X * matrix.M31) + (value.Y * matrix.M32) + (value.Z * matrix.M33));

    private static void AssertClose(Vector3 expected, Vector3 actual, float tolerance = Tolerance)
        => Assert.True(
            Vector3.Distance(expected, actual) <= tolerance,
            $"expected {expected}, actual {actual}");

    private static void AssertClose(Matrix4x4 expected, Matrix4x4 actual, float tolerance)
        => Assert.True(
            MathF.Abs(expected.M11 - actual.M11) <= tolerance
            && MathF.Abs(expected.M12 - actual.M12) <= tolerance
            && MathF.Abs(expected.M13 - actual.M13) <= tolerance
            && MathF.Abs(expected.M21 - actual.M21) <= tolerance
            && MathF.Abs(expected.M22 - actual.M22) <= tolerance
            && MathF.Abs(expected.M23 - actual.M23) <= tolerance
            && MathF.Abs(expected.M31 - actual.M31) <= tolerance
            && MathF.Abs(expected.M32 - actual.M32) <= tolerance
            && MathF.Abs(expected.M33 - actual.M33) <= tolerance,
            $"expected {expected}, actual {actual}");
}

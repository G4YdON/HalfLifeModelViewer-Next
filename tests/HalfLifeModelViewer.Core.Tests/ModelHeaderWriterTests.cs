using System.Numerics;
using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

public sealed class ModelHeaderWriterTests
{
    [Fact]
    public void Save_WritesEyePositionBoundsAndFlagsInPlace()
    {
        string path = CopyPlayerModel("header-fields.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        long lengthBefore = new FileInfo(path).Length;

        var state = new ModelHeaderState(
            new Vector3(12.5f, -8f, 64f),
            new Vector3(-10f, -20f, -30f),
            new Vector3(10f, 20f, 30f),
            new Vector3(-40f, -50f, -60f),
            new Vector3(40f, 50f, 60f),
            StudioModelFlags.Rocket | StudioModelFlags.HitboxCollisions | StudioModelFlags.ForceSkyLight);

        var stack = new UndoStack(document);
        stack.Execute(new SetModelHeaderCommand(state));

        Assert.Equal(state, ModelHeaderState.From(document.Header));

        byte[] before = File.ReadAllBytes(path);
        StudioModelWriter.Save(document);
        byte[] after = File.ReadAllBytes(path);

        Assert.Equal(lengthBefore, after.Length);

        // 只允许改文件头里的这几段：视点 76–87、包围盒 88–111、裁剪盒 112–135、flags 136–139。
        for (int i = 0; i < before.Length; i++)
        {
            if (before[i] != after[i])
            {
                Assert.InRange(i, 76, 139);
            }
        }

        StudioModelDocument reloaded = StudioModelLoader.Load(path).Document;
        Assert.Equal(state, ModelHeaderState.From(reloaded.Header));
    }

    [Fact]
    public void Undo_RestoresHeaderFields()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        ModelHeaderState original = ModelHeaderState.From(document.Header);

        var stack = new UndoStack(document);
        stack.Execute(new SetModelHeaderCommand(original with
        {
            EyePosition = new Vector3(1f, 2f, 3f),
            Min = new Vector3(-1f, -2f, -3f),
            Flags = original.Flags | StudioModelFlags.Rocket,
        }));

        Assert.NotEqual(original, ModelHeaderState.From(document.Header));

        stack.Undo();

        Assert.Equal(original, ModelHeaderState.From(document.Header));
    }

    [Fact]
    public void Command_PreservesUnknownFlagBitsWhenCallerKeepsThem()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        StudioHeader header = document.Header;
        header.Flags = (StudioModelFlags)0xFFFF;

        StudioModelFlags flags = header.Flags & ~StudioModelFlags.Rocket;
        var stack = new UndoStack(document);
        stack.Execute(new SetModelHeaderCommand(ModelHeaderState.From(header) with { Flags = flags }));

        Assert.Equal((StudioModelFlags)0xFFFE, header.Flags);
    }

    [Fact]
    public void Command_RejectsNonFiniteValues()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        ModelHeaderState valid = ModelHeaderState.From(document.Header);
        var stack = new UndoStack(document);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => stack.Execute(new SetModelHeaderCommand(
                valid with { EyePosition = new Vector3(float.NaN, 0f, 0f) })));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => stack.Execute(new SetModelHeaderCommand(
                valid with { ClipMax = new Vector3(0f, float.PositiveInfinity, 0f) })));

        Assert.False(stack.CanUndo);
        Assert.Equal(valid, ModelHeaderState.From(document.Header));
    }

    private static string CopyPlayerModel(string fileName)
    {
        string directory = TestPaths.CreateTempDirectory();
        string path = Path.Combine(directory, fileName);
        File.Copy(TestPaths.PlayerModel, path);
        return path;
    }
}

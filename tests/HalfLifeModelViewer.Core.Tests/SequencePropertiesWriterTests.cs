using System.Numerics;
using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

public sealed class SequencePropertiesWriterTests
{
    [Fact]
    public void Save_WritesSequencePropertiesInPlace_WithoutChangingFileLength()
    {
        string path = CopyPlayerModel("sequence-properties.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        int index = SequenceWithTwoBlends(document);
        StudioSequence sequence = document.Sequences[index];

        byte[] before = File.ReadAllBytes(path);
        int tableOffset = SequenceTableOffset(before);
        StudioSequence untouched = document.Sequences[0];
        StudioSequenceState untouchedBefore = StudioSequenceState.From(untouched);

        var state = new SequenceState(
            "renamed_sequence",
            Fps: 12.5f,
            IsLooping: true,
            Activity: 2,
            ActivityWeight: 7,
            LinearMovement: new Vector3(1f, -2f, 3.5f),
            Blend0: new StudioSequenceBlend((int)StudioMotionFlags.XRotation, -60f, 60f),
            Blend1: new StudioSequenceBlend((int)StudioMotionFlags.YRotation, -20f, 20f));

        var stack = new UndoStack(document);
        stack.Execute(new SetSequencePropertiesCommand(index, state));

        Assert.Equal(state, SequenceState.From(sequence));
        Assert.True(document.IsModified);

        IReadOnlyList<string> written = StudioModelWriter.Save(document);

        Assert.Single(written);
        Assert.Equal(path, written[0]);
        Assert.False(document.IsModified);

        byte[] after = File.ReadAllBytes(path);
        Assert.Equal(before.Length, after.Length);

        // 只允许改该序列的 176 字节表项。
        int entry = tableOffset + index * 176;
        for (int i = 0; i < before.Length; i++)
        {
            if (before[i] != after[i])
            {
                Assert.InRange(i, entry, entry + 176 - 1);
            }
        }

        StudioModelDocument reloaded = StudioModelLoader.Load(path).Document;
        Assert.Equal(state, SequenceState.From(reloaded.Sequences[index]));

        // 其它序列原样保留。
        Assert.Equal(untouchedBefore, StudioSequenceState.From(reloaded.Sequences[0]));
    }

    [Fact]
    public void Save_KeepsSecondBlendSlotUntouched_WhenSequenceHasOneBlend()
    {
        string path = CopyPlayerModel("sequence-one-blend.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        int index = SequenceWithOneBlend(document);
        StudioSequence sequence = document.Sequences[index];
        byte[] before = File.ReadAllBytes(path);
        int entry = SequenceTableOffset(before) + index * 176;
        byte[] secondBlendBefore = before.AsSpan(entry + 132, 20).ToArray();

        var stack = new UndoStack(document);
        stack.Execute(new SetSequencePropertiesCommand(index, SequenceState.From(sequence) with { Fps = 33f }));
        StudioModelWriter.Save(document);

        byte[] after = File.ReadAllBytes(path);
        Assert.Equal(secondBlendBefore, after.AsSpan(entry + 132, 20).ToArray());
        Assert.Equal(33f, StudioModelLoader.Load(path).Document.Sequences[index].Fps);
    }

    [Fact]
    public void Undo_RestoresSequenceProperties()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        int index = SequenceWithTwoBlends(document);
        StudioSequence sequence = document.Sequences[index];
        SequenceState original = SequenceState.From(sequence);

        var stack = new UndoStack(document);
        stack.Execute(new SetSequencePropertiesCommand(
            index,
            original with { Name = "temp", Fps = 99f, IsLooping = !original.IsLooping, ActivityWeight = 42 }));

        Assert.NotEqual(original, SequenceState.From(sequence));

        stack.Undo();

        Assert.Equal(original, SequenceState.From(sequence));

        stack.Redo();

        Assert.Equal("temp", sequence.Name);
    }

    [Fact]
    public void Command_RejectsInvalidFpsOrLinearMovement()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        int index = SequenceWithTwoBlends(document);
        SequenceState valid = SequenceState.From(document.Sequences[index]);

        var stack = new UndoStack(document);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => stack.Execute(new SetSequencePropertiesCommand(index, valid with { Fps = -1f })));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => stack.Execute(new SetSequencePropertiesCommand(index, valid with { Fps = float.NaN })));

        var invalidMovement = valid with { LinearMovement = new Vector3(float.PositiveInfinity, 0f, 0f) };
        Assert.Throws<ArgumentOutOfRangeException>(
            () => stack.Execute(new SetSequencePropertiesCommand(index, invalidMovement)));

        // 失败的执行不入栈，文档保持原样。
        Assert.False(stack.CanUndo);
        Assert.Equal(valid, SequenceState.From(document.Sequences[index]));
    }

    [Fact]
    public void IsValidName_RequiresUniqueNonEmptyNameButAllowsUnchangedValue()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        int index = SequenceWithTwoBlends(document);
        string current = document.Sequences[index].Name;

        Assert.True(SetSequencePropertiesCommand.IsValidName(document, index, current));
        Assert.True(SetSequencePropertiesCommand.IsValidName(document, index, "brand_new_name"));

        // 与另一条序列重名（大小写不敏感）时拒绝。
        Assert.False(SetSequencePropertiesCommand.IsValidName(document, index, "IDLE"));
        Assert.False(SetSequencePropertiesCommand.IsValidName(document, index, "idle"));

        // 序列名不能为空，也不能超出 32 字节名称字段。
        Assert.False(SetSequencePropertiesCommand.IsValidName(document, index, string.Empty));
        Assert.False(SetSequencePropertiesCommand.IsValidName(
            document, index, new string('a', SetSequencePropertiesCommand.MaxNameBytes + 1)));

        // 无法用 Windows-1252 写进字段的字符。
        Assert.False(SetSequencePropertiesCommand.IsValidName(document, index, "序列"));
    }

    [Fact]
    public void Save_RejectsUnencodableSequenceName_AndLeavesFileUntouched()
    {
        string path = CopyPlayerModel("sequence-bad-name.mdl");
        byte[] before = File.ReadAllBytes(path);
        StudioModelDocument document = StudioModelLoader.Load(path).Document;

        // 绕过命令校验，模拟非法内存状态。
        document.Sequences[0].Name = "序列";

        MdlSaveException error = Assert.Throws<MdlSaveException>(() => StudioModelWriter.Save(document));

        Assert.Contains("cannot be written", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public void Command_PreservesFlagBitsOtherThanLooping()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        StudioSequence sequence = document.Sequences[0];
        sequence.Flags = (StudioSequenceFlags)0xBEEF;

        var stack = new UndoStack(document);
        stack.Execute(new SetSequencePropertiesCommand(0, SequenceState.From(sequence) with { IsLooping = false }));

        // 只清 Looping 位，其余位原样保留。
        Assert.Equal((StudioSequenceFlags)0xBEEE, sequence.Flags);

        stack.Undo();

        Assert.Equal((StudioSequenceFlags)0xBEEF, sequence.Flags);
    }

    /// <summary>用于比较“没有编辑过的序列”在保存前后的完整属性。</summary>
    private readonly record struct StudioSequenceState(
        string Name,
        float Fps,
        StudioSequenceFlags Flags,
        int Activity,
        int ActivityWeight,
        Vector3 LinearMovement,
        StudioSequenceBlend Blend0,
        StudioSequenceBlend Blend1)
    {
        public static StudioSequenceState From(StudioSequence sequence)
            => new(
                sequence.Name,
                sequence.Fps,
                sequence.Flags,
                sequence.Activity,
                sequence.ActivityWeight,
                sequence.LinearMovement,
                sequence.Blends.ElementAtOrDefault(0),
                sequence.Blends.ElementAtOrDefault(1));
    }

    private static int SequenceTableOffset(byte[] bytes) => BitConverter.ToInt32(bytes, 168);

    private static int SequenceWithTwoBlends(StudioModelDocument document)
    {
        for (int i = 0; i < document.Sequences.Count; i++)
        {
            if (document.Sequences[i].BlendCount == 2)
            {
                return i;
            }
        }

        throw new InvalidOperationException("player.mdl has no sequence with two blend axes.");
    }

    private static int SequenceWithOneBlend(StudioModelDocument document)
    {
        for (int i = 0; i < document.Sequences.Count; i++)
        {
            if (document.Sequences[i].BlendCount == 1)
            {
                return i;
            }
        }

        throw new InvalidOperationException("player.mdl has no sequence with one blend axis.");
    }

    private static string CopyPlayerModel(string fileName)
    {
        string directory = TestPaths.CreateTempDirectory();
        string path = Path.Combine(directory, fileName);
        File.Copy(TestPaths.PlayerModel, path);
        return path;
    }
}

using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

public sealed class SequenceEventWriterTests
{
    [Fact]
    public void Save_ChangesEventFieldsInPlace_WithoutChangingFileLength()
    {
        string path = CopyPlayerModel("events-inplace.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        (int sequenceIndex, int eventIndex) = FirstEvent(document);
        int count = document.Sequences[sequenceIndex].Events.Count;

        byte[] before = File.ReadAllBytes(path);
        int tableOffset = EventTableOffset(before, sequenceIndex);

        var stack = new UndoStack(document);
        stack.Execute(new ChangeSequenceEventCommand(sequenceIndex, eventIndex, 4, 1004, "items/clipinsert1.wav"));

        IReadOnlyList<string> written = StudioModelWriter.Save(document);

        Assert.Single(written);
        Assert.Equal(path, written[0]);
        Assert.False(document.IsModified);

        byte[] after = File.ReadAllBytes(path);
        Assert.Equal(before.Length, after.Length);

        // 只有该事件表项里的字节允许变化。
        for (int i = 0; i < before.Length; i++)
        {
            if (before[i] != after[i])
            {
                Assert.InRange(i, tableOffset, tableOffset + 76 - 1);
            }
        }

        StudioSequence reloaded = StudioModelLoader.Load(path).Document.Sequences[sequenceIndex];
        Assert.Equal(count, reloaded.Events.Count);
        Assert.Equal(4, reloaded.Events[eventIndex].Frame);
        Assert.Equal(1004, reloaded.Events[eventIndex].Event);
        Assert.Equal("items/clipinsert1.wav", reloaded.Events[eventIndex].Options);
    }

    [Fact]
    public void Save_AddsEvent_ByAppendingTableAndUpdatingHeader()
    {
        string path = CopyPlayerModel("events-add.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        int sequenceIndex = SequenceWithoutEvents(document);
        (int otherSequence, int otherEventIndex) = FirstEvent(document);
        StudioSequenceEvent otherBefore = document.Sequences[otherSequence].Events[otherEventIndex];

        int oldLength = (int)new FileInfo(path).Length;
        int oldDeclared = DeclaredLength(File.ReadAllBytes(path));
        Assert.Equal(oldLength, oldDeclared);

        var stack = new UndoStack(document);
        stack.Execute(new AddSequenceEventCommand(
            sequenceIndex,
            0,
            new StudioSequenceEvent { Frame = 5, Event = 1004, Type = 0, Options = "items/cliprelease1.wav" }));

        StudioModelWriter.Save(document);

        byte[] bytes = File.ReadAllBytes(path);
        Assert.Equal(Align4((int)oldLength) + 76L, bytes.Length);
        Assert.Equal(bytes.Length, DeclaredLength(bytes));

        var reloaded = StudioModelLoader.Load(path).Document;
        StudioSequence sequence = reloaded.Sequences[sequenceIndex];
        Assert.Single(sequence.Events);
        Assert.Equal(5, sequence.Events[0].Frame);
        Assert.Equal(1004, sequence.Events[0].Event);
        Assert.Equal("items/cliprelease1.wav", sequence.Events[0].Options);

        // 其它序列的事件不受影响。
        StudioSequenceEvent otherAfter = reloaded.Sequences[otherSequence].Events[otherEventIndex];
        Assert.Equal(otherBefore.Frame, otherAfter.Frame);
        Assert.Equal(otherBefore.Event, otherAfter.Event);
        Assert.Equal(otherBefore.Options, otherAfter.Options);
    }

    [Fact]
    public void Save_RemovesLastEvent_WithoutGrowingFile()
    {
        string path = CopyPlayerModel("events-remove.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        (int sequenceIndex, int eventIndex) = SingleEventSequence(document);
        byte[] before = File.ReadAllBytes(path);
        int oldDeclared = DeclaredLength(before);

        var stack = new UndoStack(document);
        stack.Execute(new RemoveSequenceEventCommand(sequenceIndex, eventIndex));
        StudioModelWriter.Save(document);

        byte[] after = File.ReadAllBytes(path);
        Assert.Equal(before.Length, after.Length);
        Assert.Equal(oldDeclared, DeclaredLength(after));

        Assert.Empty(StudioModelLoader.Load(path).Document.Sequences[sequenceIndex].Events);
    }

    [Fact]
    public void Save_KeepsEventOrderAsEdited()
    {
        string path = CopyPlayerModel("events-order.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        (int sequenceIndex, _) = FirstEvent(document);
        StudioSequence sequence = document.Sequences[sequenceIndex];
        int originalCount = sequence.Events.Count;

        var stack = new UndoStack(document);
        stack.Execute(new AddSequenceEventCommand(sequenceIndex, 0, new StudioSequenceEvent { Frame = 0, Event = 1000 }));

        StudioModelWriter.Save(document);

        StudioSequence reloaded = StudioModelLoader.Load(path).Document.Sequences[sequenceIndex];
        Assert.Equal(originalCount + 1, reloaded.Events.Count);
        Assert.Equal(0, reloaded.Events[0].Frame);
        Assert.Equal(1000, reloaded.Events[0].Event);
    }

    [Fact]
    public void Save_RejectsUnencodableOptions_AndLeavesFileUntouched()
    {
        string path = CopyPlayerModel("events-bad-options.mdl");
        byte[] before = File.ReadAllBytes(path);
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        (int sequenceIndex, int eventIndex) = FirstEvent(document);

        // 绕过编辑命令的校验，模拟非法内存状态。
        document.Sequences[sequenceIndex].Events[eventIndex].Options = "items/\u4E2D\u6587.wav";

        MdlSaveException error = Assert.Throws<MdlSaveException>(() => StudioModelWriter.Save(document));

        Assert.Contains("cannot be written", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public void Save_RejectsSequenceCountChange()
    {
        string path = CopyPlayerModel("events-changed-file.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        byte[] bytes = File.ReadAllBytes(path);

        // 加载之后文件被别的程序改过：序列数量对不上时必须拒绝保存。
        BitConverter.GetBytes(document.Sequences.Count - 1).CopyTo(bytes, 164);
        File.WriteAllBytes(path, bytes);

        Assert.Throws<MdlSaveException>(() => StudioModelWriter.Save(document));
    }

    [Fact]
    public void Save_TwiceAfterReload_KeepsAppendedEventsValid()
    {
        string path = CopyPlayerModel("events-twice.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        int sequenceIndex = SequenceWithoutEvents(document);

        var stack = new UndoStack(document);
        stack.Execute(new AddSequenceEventCommand(sequenceIndex, 0, new StudioSequenceEvent { Frame = 1, Event = 10 }));
        StudioModelWriter.Save(document);

        StudioModelDocument reloaded = StudioModelLoader.Load(path).Document;
        var second = new UndoStack(reloaded);
        second.Execute(new AddSequenceEventCommand(sequenceIndex, 1, new StudioSequenceEvent { Frame = 2, Event = 20 }));
        StudioModelWriter.Save(reloaded);

        StudioSequence sequence = StudioModelLoader.Load(path).Document.Sequences[sequenceIndex];
        Assert.Equal(new[] { 10, 20 }, sequence.Events.Select(item => item.Event));
        Assert.Equal(bytesLength(path), DeclaredLength(File.ReadAllBytes(path)));
    }

    [Fact]
    public void Save_WithoutTextures_StillWritesEvents()
    {
        string path = CopyPlayerModel("events-no-textures.mdl");
        byte[] bytes = File.ReadAllBytes(path);

        // 纹理表挪到外部 <name>T.mdl（该文件不存在）：加载结果是 0 张纹理，但序列事件仍可保存。
        BitConverter.GetBytes(0).CopyTo(bytes, 184);
        File.WriteAllBytes(path, bytes);

        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        Assert.Empty(document.Textures);

        int sequenceIndex = SequenceWithoutEvents(document);
        var stack = new UndoStack(document);
        stack.Execute(new AddSequenceEventCommand(sequenceIndex, 0, new StudioSequenceEvent { Frame = 0, Event = 4242 }));

        IReadOnlyList<string> written = StudioModelWriter.Save(document);

        Assert.Single(written);
        Assert.Equal(path, written[0]);
        Assert.Single(StudioModelLoader.Load(path).Document.Sequences[sequenceIndex].Events);
    }

    private static long bytesLength(string path) => new FileInfo(path).Length;

    private static int Align4(int value) => (value + 3) & ~3;

    private static int DeclaredLength(byte[] bytes) => BitConverter.ToInt32(bytes, 72);

    private static int EventTableOffset(byte[] bytes, int sequenceIndex)
    {
        int table = BitConverter.ToInt32(bytes, 168);
        return BitConverter.ToInt32(bytes, table + sequenceIndex * 176 + 52);
    }

    private static string CopyPlayerModel(string fileName)
    {
        string directory = TestPaths.CreateTempDirectory();
        string path = Path.Combine(directory, fileName);
        File.Copy(TestPaths.PlayerModel, path);
        return path;
    }

    private static (int SequenceIndex, int EventIndex) FirstEvent(StudioModelDocument document)
    {
        for (int i = 0; i < document.Sequences.Count; i++)
        {
            if (document.Sequences[i].Events.Count > 0)
            {
                return (i, 0);
            }
        }

        throw new InvalidOperationException("player.mdl has no sequence events.");
    }

    private static (int SequenceIndex, int EventIndex) SingleEventSequence(StudioModelDocument document)
    {
        for (int i = 0; i < document.Sequences.Count; i++)
        {
            if (document.Sequences[i].Events.Count == 1)
            {
                return (i, 0);
            }
        }

        throw new InvalidOperationException("player.mdl has no sequence with exactly one event.");
    }

    private static int SequenceWithoutEvents(StudioModelDocument document)
    {
        for (int i = 0; i < document.Sequences.Count; i++)
        {
            if (document.Sequences[i].Events.Count == 0 && document.Sequences[i].FrameCount > 1)
            {
                return i;
            }
        }

        throw new InvalidOperationException("player.mdl has no sequence without events.");
    }
}

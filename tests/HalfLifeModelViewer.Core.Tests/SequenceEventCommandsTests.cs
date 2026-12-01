using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

public sealed class SequenceEventCommandsTests
{
    [Fact]
    public void ChangeCommand_WritesFrameEventAndOptions_AndUndoRestoresThem()
    {
        StudioModelDocument document = LoadPlayer();
        (int sequenceIndex, int eventIndex) = FirstEvent(document);
        StudioSequenceEvent item = document.Sequences[sequenceIndex].Events[eventIndex];

        int oldFrame = item.Frame;
        int oldEvent = item.Event;
        int oldType = item.Type;
        string oldOptions = item.Options;

        var stack = new UndoStack(document);
        stack.Execute(new ChangeSequenceEventCommand(sequenceIndex, eventIndex, 3, 5001, "15"));

        Assert.Equal(3, item.Frame);
        Assert.Equal(5001, item.Event);
        Assert.Equal("15", item.Options);
        Assert.Equal(oldType, item.Type);
        Assert.True(document.IsModified);

        stack.Undo();
        Assert.Equal(oldFrame, item.Frame);
        Assert.Equal(oldEvent, item.Event);
        Assert.Equal(oldOptions, item.Options);

        stack.Redo();
        Assert.Equal(3, item.Frame);
        Assert.Equal(5001, item.Event);
        Assert.Equal("15", item.Options);
    }

    [Fact]
    public void AddCommand_InsertsCopy_AndUndoRemovesIt()
    {
        StudioModelDocument document = LoadPlayer();
        int sequenceIndex = SequenceWithoutEvents(document);
        StudioSequence sequence = document.Sequences[sequenceIndex];

        var stack = new UndoStack(document);
        stack.Execute(new AddSequenceEventCommand(
            sequenceIndex,
            0,
            new StudioSequenceEvent { Frame = 2, Event = 1004, Type = 0, Options = "sound.wav" }));

        Assert.Single(sequence.Events);
        Assert.Equal(2, sequence.Events[0].Frame);
        Assert.Equal("sound.wav", sequence.Events[0].Options);

        stack.Undo();
        Assert.Empty(sequence.Events);

        stack.Redo();
        Assert.Single(sequence.Events);
        Assert.Equal(1004, sequence.Events[0].Event);
    }

    [Fact]
    public void AddCommand_AppendsAtRequestedIndex()
    {
        StudioModelDocument document = LoadPlayer();
        int sequenceIndex = SequenceWithoutEvents(document);
        StudioSequence sequence = document.Sequences[sequenceIndex];

        var stack = new UndoStack(document);
        var first = new AddSequenceEventCommand(sequenceIndex, 0, new StudioSequenceEvent { Frame = 1, Event = 10 });
        stack.Execute(first);
        stack.Execute(new AddSequenceEventCommand(sequenceIndex, 1, new StudioSequenceEvent { Frame = 2, Event = 20 }));

        Assert.Equal(new[] { 10, 20 }, sequence.Events.Select(item => item.Event));
        Assert.Equal("Add Sequence Event", first.Title);
        Assert.Equal(ModelChangeKind.Sequences, first.ChangeKind);
    }

    [Fact]
    public void RemoveCommand_DropsEvent_AndUndoRestoresWholeList()
    {
        StudioModelDocument document = LoadPlayer();
        (int sequenceIndex, int eventIndex) = FirstEvent(document);
        StudioSequence sequence = document.Sequences[sequenceIndex];
        int count = sequence.Events.Count;
        StudioSequenceEvent original = sequence.Events[eventIndex];

        var stack = new UndoStack(document);
        stack.Execute(new RemoveSequenceEventCommand(sequenceIndex, eventIndex));

        Assert.Equal(count - 1, sequence.Events.Count);

        stack.Undo();
        Assert.Equal(count, sequence.Events.Count);
        Assert.Same(original, sequence.Events[eventIndex]);
    }

    [Fact]
    public void Commands_RejectIndexesOutsideTheLists()
    {
        StudioModelDocument document = LoadPlayer();
        (int sequenceIndex, int eventIndex) = FirstEvent(document);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => new RemoveSequenceEventCommand(sequenceIndex, 999).Execute(document));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new ChangeSequenceEventCommand(sequenceIndex, 999, 0, 0, string.Empty).Execute(document));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new AddSequenceEventCommand(document.Sequences.Count, 0, new StudioSequenceEvent()).Execute(document));
    }

    [Fact]
    public void IsValidOptions_AcceptsWindows1252UpTo63Bytes()
    {
        Assert.True(SequenceEventEdit.IsValidOptions(string.Empty));
        Assert.True(SequenceEventEdit.IsValidOptions("muzzle_hgrunt_m16.txt"));
        Assert.True(SequenceEventEdit.IsValidOptions(new string('a', 63)));
        Assert.True(SequenceEventEdit.IsValidOptions("caf\u00E9.wav"));

        Assert.False(SequenceEventEdit.IsValidOptions(new string('a', 64)));
        Assert.False(SequenceEventEdit.IsValidOptions("items/\u4E2D\u6587.wav"));
        Assert.False(SequenceEventEdit.IsValidOptions("a\0b"));
        Assert.False(SequenceEventEdit.IsValidOptions(null!));
    }

    [Fact]
    public void IsValidFrame_FollowsSequenceFrameCount()
    {
        var sequence = new StudioSequence { FrameCount = 31 };
        Assert.True(SequenceEventEdit.IsValidFrame(sequence, 0));
        Assert.True(SequenceEventEdit.IsValidFrame(sequence, 30));
        Assert.False(SequenceEventEdit.IsValidFrame(sequence, 31));
        Assert.False(SequenceEventEdit.IsValidFrame(sequence, -1));

        var empty = new StudioSequence { FrameCount = 0 };
        Assert.True(SequenceEventEdit.IsValidFrame(empty, 0));
        Assert.False(SequenceEventEdit.IsValidFrame(empty, 1));
    }

    private static StudioModelDocument LoadPlayer()
        => StudioModelLoader.Load(TestPaths.PlayerModel).Document;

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

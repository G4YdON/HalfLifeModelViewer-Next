using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

public sealed class UndoStackTests
{
    [Fact]
    public void Execute_AppliesValue_RaisesDocumentChanged_SetsModified()
    {
        StudioModelDocument document = Load();
        var stack = new UndoStack(document);
        var kinds = new List<ModelChangeKind>();
        int stackChanges = 0;
        document.Changed += (_, e) => kinds.Add(e.Kind);
        stack.Changed += (_, _) => stackChanges++;

        stack.Execute(new SetNameCommand("edited"));

        Assert.Equal("edited", document.Header.Name);
        Assert.True(document.IsModified);
        Assert.True(stack.CanUndo);
        Assert.False(stack.CanRedo);
        Assert.Equal([ModelChangeKind.Metadata], kinds);
        Assert.Equal(1, stackChanges);
    }

    [Fact]
    public void Undo_RestoresOldValue_RaisesChanged_RedoReapplies()
    {
        StudioModelDocument document = Load();
        string original = document.Header.Name;
        var stack = new UndoStack(document);
        var kinds = new List<ModelChangeKind>();
        document.Changed += (_, e) => kinds.Add(e.Kind);
        stack.Execute(new SetNameCommand("edited"));

        Assert.True(stack.Undo());

        Assert.Equal(original, document.Header.Name);
        Assert.False(stack.CanUndo);
        Assert.True(stack.CanRedo);
        Assert.Equal([ModelChangeKind.Metadata, ModelChangeKind.Metadata], kinds);

        Assert.True(stack.Redo());

        Assert.Equal("edited", document.Header.Name);
        Assert.True(stack.CanUndo);
        Assert.False(stack.CanRedo);
        Assert.Equal(3, kinds.Count);
    }

    [Fact]
    public void Execute_AfterUndo_ClearsRedo()
    {
        StudioModelDocument document = Load();
        string original = document.Header.Name;
        var stack = new UndoStack(document);
        stack.Execute(new SetNameCommand("first"));
        stack.Undo();

        stack.Execute(new SetNameCommand("second"));

        Assert.False(stack.CanRedo);
        Assert.Equal("second", document.Header.Name);
        Assert.True(stack.Undo());
        Assert.Equal(original, document.Header.Name);
    }

    [Fact]
    public void Capacity_Exceeded_DropsOldestCommand()
    {
        StudioModelDocument document = Load();
        var stack = new UndoStack(document, capacity: 2);

        stack.Execute(new SetNameCommand("a"));
        stack.Execute(new SetNameCommand("b"));
        stack.Execute(new SetNameCommand("c"));

        Assert.True(stack.Undo());
        Assert.Equal("b", document.Header.Name);
        Assert.True(stack.Undo());
        Assert.Equal("a", document.Header.Name);
        Assert.False(stack.CanUndo);
    }

    [Fact]
    public void EmptyStack_UndoAndRedo_ReturnFalse_RaiseNothing()
    {
        StudioModelDocument document = Load();
        var stack = new UndoStack(document);
        int documentChanges = 0;
        int stackChanges = 0;
        document.Changed += (_, _) => documentChanges++;
        stack.Changed += (_, _) => stackChanges++;

        Assert.False(stack.Undo());
        Assert.False(stack.Redo());

        Assert.Equal(0, documentChanges);
        Assert.Equal(0, stackChanges);
        Assert.False(document.IsModified);
    }

    [Fact]
    public void Clear_RemovesHistory_KeepsModifiedFlag()
    {
        StudioModelDocument document = Load();
        var stack = new UndoStack(document);
        stack.Execute(new SetNameCommand("a"));
        stack.Undo();

        stack.Clear();

        Assert.False(stack.CanUndo);
        Assert.False(stack.CanRedo);
        Assert.True(document.IsModified);
    }

    [Fact]
    public void Execute_CommandThrows_LeavesStackAndDocumentUnchanged()
    {
        StudioModelDocument document = Load();
        string original = document.Header.Name;
        var stack = new UndoStack(document);
        int stackChanges = 0;
        stack.Changed += (_, _) => stackChanges++;

        Assert.Throws<InvalidOperationException>(() => stack.Execute(new ThrowingCommand()));

        Assert.Equal(original, document.Header.Name);
        Assert.False(stack.CanUndo);
        Assert.False(document.IsModified);
        Assert.Equal(0, stackChanges);
    }

    private static StudioModelDocument Load() => StudioModelLoader.Load(TestPaths.PlayerModel).Document;

    private sealed class SetNameCommand(string name) : IModelCommand
    {
        private string? _oldName;

        public string Title => "Set Name";

        public ModelChangeKind ChangeKind => ModelChangeKind.Metadata;

        public void Execute(StudioModelDocument document)
        {
            if (_oldName is null)
            {
                _oldName = document.Header.Name;
            }

            document.Header.Name = name;
        }

        public void Undo(StudioModelDocument document) => document.Header.Name = _oldName!;
    }

    private sealed class ThrowingCommand : IModelCommand
    {
        public string Title => "Throw";

        public ModelChangeKind ChangeKind => ModelChangeKind.Metadata;

        public void Execute(StudioModelDocument document) => throw new InvalidOperationException();

        public void Undo(StudioModelDocument document)
        {
        }
    }
}

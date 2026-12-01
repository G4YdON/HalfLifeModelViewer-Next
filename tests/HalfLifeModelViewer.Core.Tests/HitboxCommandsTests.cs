using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

public sealed class HitboxCommandsTests
{
    [Fact]
    public void SetGroupCommand_WritesGroup_AndUndoRedoRestoreIt()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        StudioHitbox hitbox = document.Hitboxes[0];
        int oldGroup = hitbox.Group;

        var stack = new UndoStack(document);
        var command = new SetHitboxGroupCommand(0, 2);
        stack.Execute(command);

        Assert.Equal(2, hitbox.Group);
        Assert.True(document.IsModified);
        Assert.Equal("Set Hitgroup", command.Title);
        Assert.Equal(ModelChangeKind.Metadata, command.ChangeKind);

        stack.Undo();
        Assert.Equal(oldGroup, hitbox.Group);

        stack.Redo();
        Assert.Equal(2, hitbox.Group);
    }

    [Fact]
    public void SetGroupCommand_RejectsNegativeGroupAndOutOfRangeIndex()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        var stack = new UndoStack(document);
        int group = document.Hitboxes[0].Group;

        Assert.Throws<ArgumentOutOfRangeException>(
            () => stack.Execute(new SetHitboxGroupCommand(0, -1)));
        Assert.Equal(group, document.Hitboxes[0].Group);
        Assert.False(stack.CanUndo);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => new SetHitboxGroupCommand(document.Hitboxes.Count, 1).Execute(document));
    }

    [Fact]
    public void IsValidGroup_AcceptsNonNegativeValues()
    {
        Assert.True(SetHitboxGroupCommand.IsValidGroup(0));
        Assert.True(SetHitboxGroupCommand.IsValidGroup(7));
        Assert.True(SetHitboxGroupCommand.IsValidGroup(int.MaxValue));
        Assert.False(SetHitboxGroupCommand.IsValidGroup(-1));
    }
}

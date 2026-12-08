using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

/// <summary>
/// 撤销栈的代数律：对任意命令序列，
///   Execute* 后 Undo* 必须回到初始状态；
///   Redo* 必须回到撤销前的状态。
/// 用可比较的文档快照做全量断言，而不是只检查被改的那一个字段。
/// </summary>
public sealed class UndoRedoLawTests
{
    [Fact]
    public void UndoingEveryCommand_RestoresTheExactInitialSnapshot()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        var stack = new UndoStack(document);
        string initial = Snapshot(document);

        IReadOnlyList<IModelCommand> commands = BuildCommands(document);
        foreach (IModelCommand command in commands)
        {
            stack.Execute(command);
        }

        Assert.NotEqual(initial, Snapshot(document));
        Assert.True(document.IsModified);

        while (stack.CanUndo)
        {
            Assert.True(stack.Undo());
        }

        Assert.Equal(initial, Snapshot(document));
    }

    [Fact]
    public void RedoReplaysTheSameCommands_ProducingTheSameSnapshot()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        var stack = new UndoStack(document);

        foreach (IModelCommand command in BuildCommands(document))
        {
            stack.Execute(command);
        }

        string afterExecute = Snapshot(document);

        while (stack.CanUndo)
        {
            stack.Undo();
        }

        while (stack.CanRedo)
        {
            stack.Redo();
        }

        Assert.Equal(afterExecute, Snapshot(document));
    }

    [Fact]
    public void ExecuteAfterUndo_ClearsRedoAndKeepsUndoAlternating()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        var stack = new UndoStack(document);
        StudioTextureFlags original = document.Textures[0].Flags;

        stack.Execute(new SetTextureFlagsCommand(0, StudioTextureFlags.Chrome));
        stack.Undo();
        Assert.True(stack.CanRedo);

        stack.Execute(new SetTextureFlagsCommand(0, StudioTextureFlags.Masked));

        Assert.False(stack.CanRedo);
        Assert.True(stack.CanUndo);
        Assert.Equal(StudioTextureFlags.Masked, document.Textures[0].Flags);
        Assert.NotEqual(StudioTextureFlags.Masked, original);
    }

    [Fact]
    public void CapacityBound_NeverLosesTheMostRecentCommands()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        var stack = new UndoStack(document, capacity: 5);

        for (int i = 0; i < 9; i++)
        {
            stack.Execute(new SetHitboxGroupCommand(0, i));
        }

        int undone = 0;
        while (stack.CanUndo)
        {
            stack.Undo();
            undone++;
        }

        // 容量 5 → 最多只能回退 5 步，且退完后停在更早的合法状态。
        Assert.Equal(5, undone);
        Assert.InRange(document.Hitboxes[0].Group, 0, 8);
    }

    private static IReadOnlyList<IModelCommand> BuildCommands(StudioModelDocument document)
    {
        int textureIndex = 0;
        int hitboxIndex = 0;
        int sequenceIndex = document.Sequences.Count > 0 ? 0 : -1;

        var commands = new List<IModelCommand>
        {
            new SetTextureFlagsCommand(textureIndex, StudioTextureFlags.Chrome),
            new SetTextureFlagsCommand(textureIndex, StudioTextureFlags.Masked),
            new SetHitboxGroupCommand(hitboxIndex, 7),
            new SetHitboxGroupCommand(hitboxIndex, 2),
        };

        if (sequenceIndex >= 0 && document.Sequences[sequenceIndex].Events.Count > 0)
        {
            commands.Add(new AddSequenceEventCommand(
                sequenceIndex,
                document.Sequences[sequenceIndex].Events.Count,
                new StudioSequenceEvent { Frame = 0, Event = 5001, Type = 0, Options = "law" }));
            commands.Add(new RemoveSequenceEventCommand(sequenceIndex, 0));
        }

        return commands;
    }

    /// <summary>把所有可被编辑命令改到的字段折叠成一串，用于全等比较。</summary>
    private static string Snapshot(StudioModelDocument document)
    {
        var parts = new List<string>();

        foreach (StudioTexture texture in document.Textures)
        {
            parts.Add($"t|{texture.Name}|{(int)texture.Flags}");
        }

        foreach (StudioHitbox hitbox in document.Hitboxes)
        {
            parts.Add($"h|{hitbox.Group}|{hitbox.Min}|{hitbox.Max}");
        }

        foreach (StudioSequence sequence in document.Sequences)
        {
            parts.Add($"s|{sequence.Name}|{sequence.Fps}|{(int)sequence.Flags}|{sequence.Activity}");
            foreach (StudioSequenceEvent evt in sequence.Events)
            {
                parts.Add($"e|{evt.Frame}|{evt.Event}|{evt.Type}|{evt.Options}");
            }
        }

        foreach (StudioBoneController controller in document.BoneControllers)
        {
            parts.Add($"c|{controller.Start}|{controller.End}|{controller.Rest}|{controller.UserIndex}");
        }

        return string.Join("\n", parts);
    }
}

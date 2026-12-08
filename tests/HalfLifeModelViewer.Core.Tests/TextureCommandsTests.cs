using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

public sealed class TextureCommandsTests
{
    [Fact]
    public void SetFlags_Execute_Undo_Redo_RestoresFlags_AndRaisesTextures()
    {
        StudioModelDocument document = Load();
        StudioTexture texture = document.Textures[0];
        StudioTextureFlags original = texture.Flags;
        var stack = new UndoStack(document);
        var kinds = new List<ModelChangeKind>();
        document.Changed += (_, e) => kinds.Add(e.Kind);

        stack.Execute(new SetTextureFlagsCommand(0, StudioTextureFlags.Chrome | StudioTextureFlags.Masked));

        Assert.Equal(StudioTextureFlags.Chrome | StudioTextureFlags.Masked, texture.Flags);
        Assert.True(stack.Undo());
        Assert.Equal(original, texture.Flags);
        Assert.True(stack.Redo());
        Assert.Equal(StudioTextureFlags.Chrome | StudioTextureFlags.Masked, texture.Flags);
        Assert.Equal([ModelChangeKind.Textures, ModelChangeKind.Textures, ModelChangeKind.Textures], kinds);
    }

    [Fact]
    public void Rename_Execute_Undo_RestoresName_AndRaisesMetadata()
    {
        StudioModelDocument document = Load();
        StudioTexture texture = document.Textures[0];
        string original = texture.Name;
        var stack = new UndoStack(document);
        ModelChangeKind? kind = null;
        document.Changed += (_, e) => kind = e.Kind;

        stack.Execute(new RenameTextureCommand(0, "renamed.bmp"));

        Assert.Equal("renamed.bmp", texture.Name);
        Assert.Equal(ModelChangeKind.Metadata, kind);
        Assert.True(stack.Undo());
        Assert.Equal(original, texture.Name);
    }

    [Fact]
    public void IsValidName_AcceptsUniqueName()
    {
        StudioModelDocument document = Load();

        Assert.True(RenameTextureCommand.IsValidName(document, 0, "unique.bmp"));
        Assert.True(RenameTextureCommand.IsValidName(document, 0, document.Textures[0].Name));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" leading.bmp")]
    [InlineData("trailing.bmp ")]
    public void IsValidName_RejectsEmptyOrPadded(string name)
    {
        StudioModelDocument document = Load();

        Assert.False(RenameTextureCommand.IsValidName(document, 0, name));
    }

    [Fact]
    public void IsValidName_RejectsDuplicateAndTooLong()
    {
        StudioModelDocument document = Load();

        Assert.False(RenameTextureCommand.IsValidName(
            document, 0, new string('a', RenameTextureCommand.MaxNameBytes + 1)));

        if (document.Textures.Count > 1)
        {
            string other = document.Textures[1].Name;
            Assert.False(RenameTextureCommand.IsValidName(document, 0, other.ToUpperInvariant()));
        }
    }

    [Fact]
    public void SetFlags_DeclaresExactlyTheAffectedTextureIndex()
    {
        IModelCommand command = new SetTextureFlagsCommand(3, StudioTextureFlags.Chrome);

        Assert.NotNull(command.AffectedTextures);
        Assert.Equal([3], command.AffectedTextures);
    }

    [Fact]
    public void Rename_DoesNotDeclareTextureRange_BecauseItChangesNoPixels()
    {
        IModelCommand command = new RenameTextureCommand(3, "x.bmp");

        Assert.Null(command.AffectedTextures);
    }

    [Fact]
    public void Changed_Notification_CarriesAffectedTextureRange_ForEveryUndoRedo()
    {
        StudioModelDocument document = Load();
        var stack = new UndoStack(document);
        var reported = new List<IReadOnlyCollection<int>?>();
        document.Changed += (_, e) => reported.Add(e.AffectedTextures);

        stack.Execute(new SetTextureFlagsCommand(2, StudioTextureFlags.Additive));
        stack.Undo();
        stack.Redo();

        Assert.Equal(3, reported.Count);
        Assert.All(reported, range => Assert.Equal([2], range));
    }

    [Fact]
    public void Changed_Notification_ReportsNullRange_ForCommandsThatTouchNoTexture()
    {
        StudioModelDocument document = Load();
        var stack = new UndoStack(document);
        ModelChangedEventArgs? received = null;
        document.Changed += (_, e) => received = e;

        stack.Execute(new SetHitboxGroupCommand(0, 4));

        Assert.NotNull(received);
        Assert.True(received.AffectsAllTextures);
    }

    private static StudioModelDocument Load() => StudioModelLoader.Load(TestPaths.PlayerModel).Document;
}
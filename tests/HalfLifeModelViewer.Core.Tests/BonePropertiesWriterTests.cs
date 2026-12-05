using System.Numerics;
using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

public sealed class BonePropertiesWriterTests
{
    [Fact]
    public void Save_WritesBoneNameValuesAndScalesInPlace()
    {
        string path = CopyPlayerModel("bones-properties.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        StudioBone bone = document.Bones[1];
        long lengthBefore = new FileInfo(path).Length;
        BoneState otherBefore = BoneState.From(document.Bones[2]);

        var state = new BoneState(
            "renamed_bone",
            new Vector3(1f, 2f, 3f),
            new Vector3(1.5f, 2.5f, 3.5f),
            new Vector3(-4f, -5f, -6f),
            new Vector3(0.5f, 0.25f, 0.125f));

        var stack = new UndoStack(document);
        stack.Execute(new SetBonePropertiesCommand(1, state));

        Assert.Equal(state, BoneState.From(bone));

        byte[] before = File.ReadAllBytes(path);
        StudioModelWriter.Save(document);
        byte[] after = File.ReadAllBytes(path);

        Assert.Equal(lengthBefore, after.Length);

        int table = BitConverter.ToInt32(before, 144);
        int entry = table + 112;
        for (int i = 0; i < before.Length; i++)
        {
            if (before[i] != after[i])
            {
                Assert.InRange(i, entry, entry + 112 - 1);
            }
        }

        StudioModelDocument reloaded = StudioModelLoader.Load(path).Document;
        Assert.Equal(state, BoneState.From(reloaded.Bones[1]));
        Assert.Equal(otherBefore, BoneState.From(reloaded.Bones[2]));
    }

    [Fact]
    public void Undo_RestoresBoneProperties()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        BoneState original = BoneState.From(document.Bones[3]);

        var stack = new UndoStack(document);
        stack.Execute(new SetBonePropertiesCommand(
            3, original with { Name = "temp_bone", Position = new Vector3(9f, 8f, 7f) }));

        Assert.NotEqual(original, BoneState.From(document.Bones[3]));

        stack.Undo();

        Assert.Equal(original, BoneState.From(document.Bones[3]));
    }

    [Fact]
    public void IsValidName_RequiresUniqueNonEmptyNameButAllowsUnchangedValue()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        string current = document.Bones[6].Name;
        string other = document.Bones[7].Name;

        Assert.True(SetBonePropertiesCommand.IsValidName(document, 6, current));
        Assert.True(SetBonePropertiesCommand.IsValidName(document, 6, "new_bone_name"));

        Assert.False(SetBonePropertiesCommand.IsValidName(document, 6, other));
        Assert.False(SetBonePropertiesCommand.IsValidName(document, 6, other.ToUpperInvariant()));
        Assert.False(SetBonePropertiesCommand.IsValidName(document, 6, string.Empty));
        Assert.False(SetBonePropertiesCommand.IsValidName(
            document, 6, new string('a', SetBonePropertiesCommand.MaxNameBytes + 1)));
        Assert.False(SetBonePropertiesCommand.IsValidName(document, 6, "骨骼"));
    }

    [Fact]
    public void Command_RejectsNonFiniteValuesOrInvalidName()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        BoneState valid = BoneState.From(document.Bones[4]);
        var stack = new UndoStack(document);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => stack.Execute(new SetBonePropertiesCommand(4, valid with { Position = new Vector3(float.NaN, 0f, 0f) })));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => stack.Execute(new SetBonePropertiesCommand(4, valid with { Name = string.Empty })));

        Assert.False(stack.CanUndo);
        Assert.Equal(valid, BoneState.From(document.Bones[4]));
    }

    [Fact]
    public void Save_RejectsUnencodableBoneName_AndLeavesFileUntouched()
    {
        string path = CopyPlayerModel("bones-bad-name.mdl");
        byte[] before = File.ReadAllBytes(path);
        StudioModelDocument document = StudioModelLoader.Load(path).Document;

        document.Bones[0].Name = "骨骼";

        MdlSaveException error = Assert.Throws<MdlSaveException>(() => StudioModelWriter.Save(document));

        Assert.Contains("cannot be written", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public void Save_RejectsBoneCountChange()
    {
        string path = CopyPlayerModel("bones-changed-file.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        byte[] bytes = File.ReadAllBytes(path);

        BitConverter.GetBytes(document.Bones.Count - 1).CopyTo(bytes, 140);
        File.WriteAllBytes(path, bytes);

        Assert.Throws<MdlSaveException>(() => StudioModelWriter.Save(document));
    }

    private static string CopyPlayerModel(string fileName)
    {
        string directory = TestPaths.CreateTempDirectory();
        string path = Path.Combine(directory, fileName);
        File.Copy(TestPaths.PlayerModel, path);
        return path;
    }
}

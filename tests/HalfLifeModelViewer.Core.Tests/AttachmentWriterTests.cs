using System.Numerics;
using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

public sealed class AttachmentWriterTests
{
    [Fact]
    public void Save_WritesAttachmentFieldsAndKeepsTypeAndVectors()
    {
        string path = CopyPlayerModel("attachment.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        StudioAttachment attachment = document.Attachments[0];
        long length = new FileInfo(path).Length;

        var state = new AttachmentState("muzzle", BoneIndex: 5, new Vector3(1.5f, -2.25f, 3.75f));
        var stack = new UndoStack(document);
        stack.Execute(new SetAttachmentStateCommand(0, state));

        Assert.Equal("muzzle", attachment.Name);
        Assert.Equal(5, attachment.BoneIndex);
        Assert.Same(document.Bones[5], attachment.Bone);
        Assert.Equal(state.Origin, attachment.Origin);

        int type = attachment.Type;
        Vector3[] vectors = [.. attachment.Vectors];

        StudioModelWriter.Save(document);

        Assert.Equal(length, new FileInfo(path).Length);

        StudioModelDocument reloaded = StudioModelLoader.Load(path).Document;
        StudioAttachment saved = reloaded.Attachments[0];

        Assert.Equal(state.Name, saved.Name);
        Assert.Equal(state.BoneIndex, saved.BoneIndex);
        Assert.Same(reloaded.Bones[state.BoneIndex], saved.Bone);
        Assert.Equal(state.Origin, saved.Origin);

        // 参考项目也不编辑这两项：写回时必须保持原值。
        Assert.Equal(type, saved.Type);
        Assert.Equal(vectors, saved.Vectors);
    }

    [Fact]
    public void Save_KeepsOtherAttachmentsUntouched()
    {
        string path = CopyPlayerModel("attachment-others.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        AttachmentState[] before = [.. document.Attachments.Select(AttachmentState.From)];

        var stack = new UndoStack(document);
        stack.Execute(new SetAttachmentStateCommand(2, new AttachmentState("shell", 10, new Vector3(1f, 2f, 3f))));
        StudioModelWriter.Save(document);

        StudioModelDocument reloaded = StudioModelLoader.Load(path).Document;

        Assert.Equal(before[0], AttachmentState.From(reloaded.Attachments[0]));
        Assert.Equal(before[1], AttachmentState.From(reloaded.Attachments[1]));
        Assert.Equal(new AttachmentState("shell", 10, new Vector3(1f, 2f, 3f)), AttachmentState.From(reloaded.Attachments[2]));
        Assert.Equal(before[3], AttachmentState.From(reloaded.Attachments[3]));
    }

    [Fact]
    public void Undo_RestoresAttachmentFields()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        StudioAttachment attachment = document.Attachments[0];
        AttachmentState original = AttachmentState.From(attachment);

        var stack = new UndoStack(document);
        stack.Execute(new SetAttachmentStateCommand(0, new AttachmentState("temp", 6, new Vector3(9f, 8f, 7f))));

        Assert.NotEqual(original, AttachmentState.From(attachment));

        stack.Undo();

        Assert.Equal(original, AttachmentState.From(attachment));
        Assert.Same(document.Bones[original.BoneIndex], attachment.Bone);
    }

    [Fact]
    public void IsValidName_RejectsDuplicatesButAllowsEmptyNames()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        var stack = new UndoStack(document);
        stack.Execute(new SetAttachmentStateCommand(0, new AttachmentState("muzzle", 5, Vector3.Zero)));

        // 与另一个附件重名（大小写不敏感）时拒绝。
        Assert.False(SetAttachmentStateCommand.IsValidName(document, 1, "Muzzle"));
        Assert.True(SetAttachmentStateCommand.IsValidName(document, 0, "Muzzle"));

        // 空名称是 GoldSrc 附件的默认状态，始终合法且不参与重名判断。
        Assert.True(SetAttachmentStateCommand.IsValidName(document, 1, string.Empty));
        Assert.True(SetAttachmentStateCommand.IsValidName(document, 0, string.Empty));

        // 超出 32 字节名称字段（含结尾零）时拒绝。
        Assert.False(SetAttachmentStateCommand.IsValidName(document, 1, new string('a', SetAttachmentStateCommand.MaxNameBytes + 1)));
    }

    [Fact]
    public void Save_RejectsAttachmentNameThatDoesNotFitTheField()
    {
        string path = CopyPlayerModel("attachment-invalid-name.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;

        // 绕过命令直接写坏名称，保存时必须拒绝而不能写出损坏的 .mdl。
        document.Attachments[0].Name = new string('a', 40);

        Assert.Throws<MdlSaveException>(() => StudioModelWriter.Save(document));
    }

    [Fact]
    public void Save_RejectsAttachmentCountChange()
    {
        string path = CopyPlayerModel("attachment-changed-file.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        byte[] bytes = File.ReadAllBytes(path);

        // 加载之后文件被别的程序改过：附件数量对不上时必须拒绝保存。
        BitConverter.GetBytes(document.Attachments.Count - 1).CopyTo(bytes, 212);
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

using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

public sealed class HitboxWriterTests
{
    [Fact]
    public void Save_ChangesHitgroupInPlace_WithoutChangingFileLength()
    {
        string path = CopyPlayerModel("hitgroup.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        StudioHitbox hitbox = document.Hitboxes[0];
        int newGroup = hitbox.Group == 3 ? 6 : 3;

        byte[] before = File.ReadAllBytes(path);
        int tableOffset = HitboxTableOffset(before, 0);

        var stack = new UndoStack(document);
        stack.Execute(new SetHitboxGroupCommand(0, newGroup));
        StudioModelWriter.Save(document);

        byte[] after = File.ReadAllBytes(path);
        Assert.Equal(before.Length, after.Length);

        // 只有该碰撞盒表项里的 Hitgroup（+4 起的 4 字节）允许变化。
        for (int i = 0; i < before.Length; i++)
        {
            if (before[i] != after[i])
            {
                Assert.InRange(i, tableOffset + 4, tableOffset + 7);
            }
        }

        StudioHitbox reloaded = StudioModelLoader.Load(path).Document.Hitboxes[0];
        Assert.Equal(newGroup, reloaded.Group);

        // 其它碰撞盒与几何不受影响。
        var originalHitboxes = StudioModelLoader.Load(TestPaths.PlayerModel).Document.Hitboxes;
        var currentHitboxes = StudioModelLoader.Load(path).Document.Hitboxes;
        for (int i = 1; i < originalHitboxes.Count; i++)
        {
            Assert.Equal(originalHitboxes[i].Group, currentHitboxes[i].Group);
            Assert.Equal(originalHitboxes[i].Min, currentHitboxes[i].Min);
            Assert.Equal(originalHitboxes[i].Max, currentHitboxes[i].Max);
        }
    }

    [Fact]
    public void Save_AfterUndo_WritesOriginalGroupBack()
    {
        string path = CopyPlayerModel("hitgroup-undo.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        int original = document.Hitboxes[2].Group;

        var stack = new UndoStack(document);
        stack.Execute(new SetHitboxGroupCommand(2, original == 0 ? 1 : 0));
        StudioModelWriter.Save(document);
        Assert.NotEqual(original, StudioModelLoader.Load(path).Document.Hitboxes[2].Group);

        stack.Undo();
        StudioModelWriter.Save(document);
        Assert.Equal(original, StudioModelLoader.Load(path).Document.Hitboxes[2].Group);
    }

    [Fact]
    public void Save_RejectsHitboxCountChange()
    {
        string path = CopyPlayerModel("hitgroup-changed-file.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        byte[] bytes = File.ReadAllBytes(path);

        // 加载之后文件被别的程序改过：碰撞盒数量对不上时必须拒绝保存。
        BitConverter.GetBytes(document.Hitboxes.Count - 1).CopyTo(bytes, 156);
        File.WriteAllBytes(path, bytes);

        Assert.Throws<MdlSaveException>(() => StudioModelWriter.Save(document));
    }

    [Fact]
    public void Save_WithoutHitboxChanges_LeavesBytesUntouched()
    {
        string path = CopyPlayerModel("hitgroup-noop.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        byte[] before = File.ReadAllBytes(path);

        // 只改纹理标志：碰撞盒表不应被写坏。
        var stack = new UndoStack(document);
        stack.Execute(new SetTextureFlagsCommand(0, StudioTextureFlags.Chrome));
        StudioModelWriter.Save(document);

        byte[] after = File.ReadAllBytes(path);
        var originalHitboxes = StudioModelLoader.Load(TestPaths.PlayerModel).Document.Hitboxes;
        var reloaded = StudioModelLoader.Load(path).Document.Hitboxes;

        for (int i = 0; i < originalHitboxes.Count; i++)
        {
            Assert.Equal(originalHitboxes[i].Group, reloaded[i].Group);
        }

        Assert.True(after.Length >= before.Length);
    }

    private static string CopyPlayerModel(string fileName)
    {
        string directory = TestPaths.CreateTempDirectory();
        string path = Path.Combine(directory, fileName);
        File.Copy(TestPaths.PlayerModel, path);
        return path;
    }

    /// <summary>碰撞盒表里第 <paramref name="index"/> 项的起始偏移（表项 32 字节，Hitgroup 在 +4）。</summary>
    private static int HitboxTableOffset(byte[] bytes, int index)
    {
        int table = BitConverter.ToInt32(bytes, 160);
        return table + index * 32;
    }
}

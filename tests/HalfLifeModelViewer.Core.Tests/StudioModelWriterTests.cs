using System.Numerics;
using HalfLifeModelViewer.Core.Animation;
using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

public sealed class StudioModelWriterTests
{
    [Fact]
    public void Save_WritesTextureNameAndFlags_ThatReloadFromDisk()
    {
        string path = CopyModel("flags.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        var stack = new UndoStack(document);

        stack.Execute(new SetTextureFlagsCommand(0, StudioTextureFlags.Chrome | StudioTextureFlags.Masked));
        stack.Execute(new RenameTextureCommand(0, "saved_by_test.bmp"));

        IReadOnlyList<string> written = StudioModelWriter.Save(document);

        Assert.Single(written);
        Assert.Equal(path, written[0]);
        Assert.False(document.IsModified);

        StudioTexture reloaded = StudioModelLoader.Load(path).Document.Textures[0];
        Assert.Equal("saved_by_test.bmp", reloaded.Name);
        Assert.Equal(StudioTextureFlags.Chrome | StudioTextureFlags.Masked, reloaded.Flags);
    }

    [Fact]
    public void Save_KeepsEveryOtherByteIdentical()
    {
        string path = CopyModel("keep.mdl");
        byte[] before = File.ReadAllBytes(path);
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        var stack = new UndoStack(document);

        stack.Execute(new SetTextureFlagsCommand(1, StudioTextureFlags.Additive));

        StudioModelWriter.Save(document);
        byte[] after = File.ReadAllBytes(path);

        Assert.Equal(before.Length, after.Length);

        int changed = 0;
        for (int i = 0; i < before.Length; i++)
        {
            if (before[i] != after[i])
            {
                changed++;
                // 只有纹理 1 的标志字段（表项 +64 起的 4 字节）允许变。
                int tableOffset = document.Header.TextureIndex + 1 * 80 + 64;
                Assert.InRange(i, tableOffset, tableOffset + 3);
            }
        }

        Assert.True(changed > 0, "expected the flags field to change");
    }

    [Fact]
    public void Save_ShorterName_ClearsOldTailBytes()
    {
        string path = CopyModel("short.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        string original = document.Textures[0].Name;
        Assert.True(original.Length > 3);

        var stack = new UndoStack(document);
        stack.Execute(new RenameTextureCommand(0, "ab.bmp"));
        StudioModelWriter.Save(document);

        // 名称字段里原来的长名字不能留下尾巴。
        byte[] bytes = File.ReadAllBytes(path);
        string field = NameCodecProbe(bytes, document.Header.TextureIndex, 64);
        Assert.Equal("ab.bmp", field);
    }

    [Fact]
    public void Save_WithoutTextures_DoesNotTouchFile()
    {
        string path = CopyModel("notex.mdl");
        byte[] before = File.ReadAllBytes(path);

        // 纹理表偏移置 0 表示纹理在外部 T.mdl 里；没有 T.mdl 时加载结果是 0 张纹理。
        byte[] patched = (byte[])before.Clone();
        BitConverter.GetBytes(0).CopyTo(patched, 184);
        File.WriteAllBytes(path, patched);

        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        Assert.Empty(document.Textures);

        IReadOnlyList<string> written = StudioModelWriter.Save(document);

        Assert.Empty(written);
        Assert.Equal(patched, File.ReadAllBytes(path));
    }

    [Fact]
    public void Save_ExternalTextures_WritesTextureFileOnly()
    {
        string path = CopyModel("ext.mdl");
        byte[] mainBefore = File.ReadAllBytes(path);

        // 主文件的纹理表挪到外部 <name>T.mdl，与加载器的外部纹理约定一致。
        byte[] patched = (byte[])mainBefore.Clone();
        BitConverter.GetBytes(0).CopyTo(patched, 184);
        File.WriteAllBytes(path, patched);

        string texturePath = Path.Combine(Path.GetDirectoryName(path)!, "extT.mdl");
        File.WriteAllBytes(texturePath, mainBefore);

        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        Assert.All(document.Textures, texture => Assert.True(texture.IsExternal));

        var stack = new UndoStack(document);
        stack.Execute(new SetTextureFlagsCommand(2, StudioTextureFlags.FullBright));

        IReadOnlyList<string> written = StudioModelWriter.Save(document);

        Assert.Single(written);
        Assert.Equal(texturePath, written[0]);
        Assert.Equal(patched, File.ReadAllBytes(path));
        Assert.Equal(
            StudioTextureFlags.FullBright,
            StudioModelLoader.Load(path).Document.Textures[2].Flags);
    }

    [Fact]
    public void Save_GroupedBodyPartModel_ReloadsEverySubModel()
    {
        string directory = TestPaths.CreateTempDirectory();
        string path = Path.Combine(directory, "grouped.mdl");
        byte[] bytes = File.ReadAllBytes(TestPaths.PlayerModel);
        int partTable = BitConverter.ToInt32(bytes, 208);
        BitConverter.GetBytes(2).CopyTo(bytes, partTable + 64);
        BitConverter.GetBytes(3).CopyTo(bytes, partTable + 68);
        File.WriteAllBytes(path, bytes);

        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        Assert.Equal(3, document.BodyParts[0].Base);
        Assert.Equal(2, document.BodyParts[0].SubModels.Count);

        // 改动第一个网格的 UV，强制写回走三角形命令与顶点校验路径。
        StudioMesh mesh = document.BodyParts[0].SubModels[0].Meshes[0];
        short[] commands = mesh.TriangleCommands.ToArray();
        commands[3]++;
        mesh.TriangleCommands = commands;

        IReadOnlyList<string> written = StudioModelWriter.Save(document);

        Assert.Equal(new[] { path }, written);
        StudioModelDocument reloaded = StudioModelLoader.Load(path).Document;
        Assert.Equal(3, reloaded.BodyParts[0].Base);
        Assert.Equal(2, reloaded.BodyParts[0].SubModels.Count);
        Assert.Equal(commands, reloaded.BodyParts[0].SubModels[0].Meshes[0].TriangleCommands.ToArray());
    }

    [Fact]
    public void Save_ExternalTextureFileMissing_Throws()
    {
        string path = CopyModel("missing.mdl");
        byte[] patched = File.ReadAllBytes(path);
        BitConverter.GetBytes(0).CopyTo(patched, 184);
        File.WriteAllBytes(path, patched);

        string texturePath = Path.Combine(Path.GetDirectoryName(path)!, "missingT.mdl");
        File.WriteAllBytes(texturePath, File.ReadAllBytes(TestPaths.PlayerModel));

        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        Assert.NotEmpty(document.Textures);

        // 加载之后外部纹理文件被移走：保存必须报错，而不是写出半套文件。
        File.Delete(texturePath);

        Assert.Throws<MdlSaveException>(() => StudioModelWriter.Save(document));
    }

    [Fact]
    public void Save_ModelWithoutTextureTable_WritesTextureFileOnly()
    {
        // 主文件 numtextures == 0：贴图在 <name>T.mdl 里，保存必须只动那个文件。
        string path = CopyModel("tableless.mdl");
        byte[] mainBefore = File.ReadAllBytes(path);
        byte[] patched = (byte[])mainBefore.Clone();
        foreach (int offset in new[] { 180, 184, 188, 192, 196, 200 })
        {
            BitConverter.GetBytes(0).CopyTo(patched, offset);
        }

        File.WriteAllBytes(path, patched);

        string texturePath = Path.Combine(Path.GetDirectoryName(path)!, "tablelessT.mdl");
        File.WriteAllBytes(texturePath, mainBefore);

        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        Assert.Equal(11, document.Textures.Count);
        Assert.All(document.Textures, texture => Assert.True(texture.IsExternal));

        var stack = new UndoStack(document);
        stack.Execute(new SetTextureFlagsCommand(2, StudioTextureFlags.FullBright));

        IReadOnlyList<string> written = StudioModelWriter.Save(document);

        Assert.Single(written);
        Assert.Equal(texturePath, written[0]);
        Assert.Equal(patched, File.ReadAllBytes(path));
        Assert.Equal(
            StudioTextureFlags.FullBright,
            StudioModelLoader.Load(path).Document.Textures[2].Flags);
    }

    [Fact]
    public void Save_ModelWithoutTextureTable_TextureFileMissing_Throws()
    {
        string path = CopyModel("tablelessmissing.mdl");
        byte[] patched = File.ReadAllBytes(path);
        foreach (int offset in new[] { 180, 184, 188, 192, 196, 200 })
        {
            BitConverter.GetBytes(0).CopyTo(patched, offset);
        }

        File.WriteAllBytes(path, patched);

        string texturePath = Path.Combine(Path.GetDirectoryName(path)!, "tablelessmissingT.mdl");
        File.WriteAllBytes(texturePath, File.ReadAllBytes(TestPaths.PlayerModel));

        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        Assert.Equal(11, document.Textures.Count);
        Assert.All(document.Textures, texture => Assert.True(texture.IsExternal));

        // 加载之后外部纹理文件被移走：保存必须报错，不能把纹理写进本来就没有纹理表的主文件。
        File.Delete(texturePath);

        Assert.Throws<MdlSaveException>(() => StudioModelWriter.Save(document));
    }

    [Fact]
    public void Save_RejectsUnencodableName()
    {
        string path = CopyModel("badname.mdl");
        byte[] original = File.ReadAllBytes(path);
        StudioModelDocument document = StudioModelLoader.Load(path).Document;

        // 直接改内存中的名称，绕过编辑命令的校验，模拟非法状态。
        document.Textures[0].Name = "中文名.bmp";

        MdlSaveException error = Assert.Throws<MdlSaveException>(() => StudioModelWriter.Save(document));

        Assert.Contains("cannot be written", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(original, File.ReadAllBytes(path));
    }

    [Fact]
    public void Save_AfterUndo_WritesOriginalValuesBack()
    {
        string path = CopyModel("undo.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        StudioTexture texture = document.Textures[0];
        StudioTextureFlags originalFlags = texture.Flags;
        string originalName = texture.Name;

        var stack = new UndoStack(document);
        stack.Execute(new RenameTextureCommand(0, "temp.bmp"));
        stack.Execute(new SetTextureFlagsCommand(0, StudioTextureFlags.Masked));
        StudioModelWriter.Save(document);

        Assert.Equal("temp.bmp", StudioModelLoader.Load(path).Document.Textures[0].Name);

        stack.Undo();
        stack.Undo();
        StudioModelWriter.Save(document);

        StudioTexture reloaded = StudioModelLoader.Load(path).Document.Textures[0];
        Assert.Equal(originalName, reloaded.Name);
        Assert.Equal(originalFlags, reloaded.Flags);
    }

    [Fact]
    public void TryEncode_RoundTripsWindows1252AndRejectsOthers()
    {
        Assert.True(NameCodec.TryEncode("hello_01.bmp", 63, out byte[] ascii));
        Assert.Equal("hello_01.bmp", NameCodec.Decode(ascii));

        Assert.True(NameCodec.TryEncode("caf\u00E9.bmp", 63, out byte[] latin1));
        Assert.Equal("caf\u00E9.bmp", NameCodec.Decode(latin1));

        Assert.True(NameCodec.TryEncode("\u20AC.bmp", 63, out byte[] euro));
        Assert.Equal(0x80, euro[0]);

        Assert.False(NameCodec.TryEncode("\u4E2D.bmp", 63, out _));
        Assert.False(NameCodec.TryEncode("a\0b.bmp", 63, out _));
        Assert.False(NameCodec.TryEncode(new string('a', 64), 63, out _));
    }

    [Fact]
    public void RenameCommand_RejectsUnencodableName()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;

        Assert.False(RenameTextureCommand.IsValidName(document, 0, "\u4E2D\u6587.bmp"));
        Assert.True(RenameTextureCommand.IsValidName(document, 0, "caf\u00E9.bmp"));
    }

    [Fact]
    public void Save_WritesTransform_ThatReloadsFromDisk()
    {
        string path = CopyModel("transform.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        var stack = new UndoStack(document);

        var target = new ModelTransform(new Vector3(0f, 0f, 45f), 1.5f, new Vector3(4f, -3f, 2f));
        stack.Execute(new TransformModelCommand(document, target, TransformScaleFlags.All));

        Vector3 vertex = document.BodyParts[0].SubModels[0].Vertices[0].Position;
        Vector3 bone = new(
            document.Bones[0].Values[0], document.Bones[0].Values[1], document.Bones[0].Values[2]);
        Matrix4x4 rotation = BoneRotation(document, 0);
        Vector3 hitboxMin = document.Hitboxes[0].Min;
        Vector3 sequenceMin = document.Sequences[0].BoundsMin;
        Vector3 eye = document.Header.EyePosition;
        Vector3 attachment = document.Attachments.Count > 0
            ? document.Attachments[0].Origin
            : Vector3.Zero;

        StudioModelWriter.Save(document);
        StudioModelDocument reloaded = StudioModelLoader.Load(path).Document;

        AssertClose(vertex, reloaded.BodyParts[0].SubModels[0].Vertices[0].Position);
        AssertClose(bone, new Vector3(
            reloaded.Bones[0].Values[0], reloaded.Bones[0].Values[1], reloaded.Bones[0].Values[2]));
        AssertClose(rotation, BoneRotation(reloaded, 0));
        AssertClose(hitboxMin, reloaded.Hitboxes[0].Min);
        AssertClose(sequenceMin, reloaded.Sequences[0].BoundsMin);
        AssertClose(eye, reloaded.Header.EyePosition);

        if (reloaded.Attachments.Count > 0)
        {
            AssertClose(attachment, reloaded.Attachments[0].Origin);
        }
    }

    private static void AssertClose(Vector3 expected, Vector3 actual)
        => Assert.True(
            Vector3.Distance(expected, actual) <= 1e-4f,
            $"expected {expected}, actual {actual}");

    private static Matrix4x4 BoneRotation(StudioModelDocument document, int index)
    {
        StudioBone bone = document.Bones[index];
        return StudioEuler.ToMatrix(
            StudioEuler.ToQuaternion(new Vector3(bone.Values[3], bone.Values[4], bone.Values[5])));
    }

    private static void AssertClose(Matrix4x4 expected, Matrix4x4 actual)
        => Assert.True(
            MathF.Abs(expected.M11 - actual.M11) <= 1e-4f
            && MathF.Abs(expected.M12 - actual.M12) <= 1e-4f
            && MathF.Abs(expected.M13 - actual.M13) <= 1e-4f
            && MathF.Abs(expected.M21 - actual.M21) <= 1e-4f
            && MathF.Abs(expected.M22 - actual.M22) <= 1e-4f
            && MathF.Abs(expected.M23 - actual.M23) <= 1e-4f
            && MathF.Abs(expected.M31 - actual.M31) <= 1e-4f
            && MathF.Abs(expected.M32 - actual.M32) <= 1e-4f
            && MathF.Abs(expected.M33 - actual.M33) <= 1e-4f,
            $"expected {expected}, actual {actual}");

    private static StudioTexture NewTexture(StudioModelDocument document)
        => new()
        {
            Index = document.Textures.Count,
            Name = "extra.bmp",
            Flags = StudioTextureFlags.None,
            Width = 1,
            Height = 1,
        };

    private static string CopyModel(string fileName)
    {
        string directory = TestPaths.CreateTempDirectory();
        string path = Path.Combine(directory, fileName);
        File.Copy(TestPaths.PlayerModel, path);
        return path;
    }

    /// <summary>原始字节的副本，用于确认失败时目标文件没有被改动。</summary>
    private static string CopyProbe(string path)
    {
        string probe = path + ".probe";
        if (!File.Exists(probe))
        {
            File.Copy(path, probe);
        }

        return probe;
    }

    /// <summary>按加载器的规则读名称字段，避免测试里再写一遍解码逻辑。</summary>
    private static string NameCodecProbe(byte[] bytes, int tableOffset, int nameBytes)
    {
        var buffer = new MdlBuffer(bytes, "probe");
        return buffer.ReadName(tableOffset, nameBytes, "Texture name");
    }
}

using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

public sealed class MdlLoaderTests
{
    [Fact]
    public void PlayerModel_HasBaselineCounts()
    {
        LoadResult result = StudioModelLoader.Load(TestPaths.PlayerModel);
        StudioModelDocument document = result.Document;

        Assert.Equal("player.mdl", document.Header.Name);
        Assert.Equal(10, document.Header.Version);
        Assert.Equal(1_504_160, document.Header.Length);

        Assert.Equal(34, document.Bones.Count);
        Assert.Equal(4, document.BoneControllers.Count);
        Assert.Equal(20, document.Hitboxes.Count);
        Assert.Equal(191, document.Sequences.Count);
        Assert.Single(document.SequenceGroups);
        Assert.Equal(11, document.Textures.Count);
        Assert.Single(document.SkinFamilies);
        Assert.Equal(11, document.SkinFamilies[0].TextureIndices.Count);
        Assert.Equal(2, document.BodyParts.Count);
        Assert.Equal(4, document.Attachments.Count);
        Assert.Empty(document.Transitions);

        Assert.Empty(result.Diagnostics);
        Assert.False(document.IsModified);
        Assert.Equal(new FileInfo(TestPaths.PlayerModel).Length, document.RawData.Length);
    }

    [Fact]
    public void PlayerModel_HeaderCountsMatchCollections()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;

        Assert.Equal(document.Header.NumBones, document.Bones.Count);
        Assert.Equal(document.Header.NumBoneControllers, document.BoneControllers.Count);
        Assert.Equal(document.Header.NumHitboxes, document.Hitboxes.Count);
        Assert.Equal(document.Header.NumSequences, document.Sequences.Count);
        Assert.Equal(document.Header.NumSequenceGroups, document.SequenceGroups.Count);
        Assert.Equal(document.Header.NumTextures, document.Textures.Count);
        Assert.Equal(document.Header.NumSkinFamilies, document.SkinFamilies.Count);
        Assert.Equal(document.Header.NumBodyParts, document.BodyParts.Count);
        Assert.Equal(document.Header.NumAttachments, document.Attachments.Count);
        Assert.Equal(document.Header.NumTransitions, document.Transitions.Count);
    }

    [Fact]
    public void GroupedBodyPart_ReadsNumModelsBeforeBase()
    {
        // mstudiobodyparts_t 的 +64 是 nummodels、+68 是 base。把玩家模型的第一个部件改写成
        // 两个子模型、base=3，验证加载器按结构顺序读取，而不是把 base 当数量。
        string directory = TestPaths.CreateTempDirectory();
        string path = Path.Combine(directory, "grouped.mdl");
        byte[] bytes = File.ReadAllBytes(TestPaths.PlayerModel);
        int partTable = BitConverter.ToInt32(bytes, 208);
        BitConverter.GetBytes(2).CopyTo(bytes, partTable + 64);
        BitConverter.GetBytes(3).CopyTo(bytes, partTable + 68);
        File.WriteAllBytes(path, bytes);

        StudioModelDocument document = StudioModelLoader.Load(path).Document;

        StudioBodyPart first = document.BodyParts[0];
        Assert.Equal(3, first.Base);
        Assert.Equal(2, first.SubModels.Count);
        Assert.Equal(0, first.SubModels[0].Index);
        Assert.Equal(1, first.SubModels[1].Index);
        Assert.Equal(document.BodyParts[1].SubModels[0].Name, first.SubModels[1].Name);
        Assert.Single(document.BodyParts[1].SubModels);
        Assert.Equal(2, document.BodyParts[1].SubModels[0].Index);
        Assert.All(
            first.SubModels,
            subModel =>
            {
                Assert.NotEmpty(subModel.Vertices);
                Assert.NotEmpty(subModel.Meshes);
            });
    }

    [Fact]
    public void PlayerModel_BonesAndAttachments_ReferenceValidBones()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;

        Assert.All(document.Bones, bone =>
        {
            Assert.NotEmpty(bone.Name);
            Assert.InRange(bone.ParentIndex, -1, document.Bones.Count - 1);
            Assert.Equal(bone.ParentIndex == -1, bone.Parent is null);
        });

        Assert.All(document.Hitboxes, hitbox => Assert.Same(document.Bones[hitbox.BoneIndex], hitbox.Bone));
        Assert.All(document.Attachments, attachment => Assert.Same(
            document.Bones[attachment.BoneIndex], attachment.Bone));
    }

    [Fact]
    public void PlayerModel_Meshes_HaveValidTriangleCommandStreams()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;

        int meshCount = 0;
        int commandCount = 0;

        foreach (StudioBodyPart bodyPart in document.BodyParts)
        {
            foreach (StudioSubModel subModel in bodyPart.SubModels)
            {
                Assert.NotEmpty(subModel.Vertices);
                Assert.NotEmpty(subModel.Normals);

                foreach (StudioMesh mesh in subModel.Meshes)
                {
                    meshCount++;
                    ReadOnlySpan<short> commands = mesh.TriangleCommands.Span;
                    Assert.False(commands.IsEmpty);
                    Assert.Equal(0, commands[^1]);

                    int cursor = 0;
                    while (cursor < commands.Length)
                    {
                        int count = commands[cursor++];

                        if (count == 0)
                        {
                            break;
                        }

                        int vertices = Math.Abs(count);
                        Assert.True(cursor + vertices * 4 <= commands.Length);
                        commandCount++;

                        for (int v = 0; v < vertices; v++)
                        {
                            int vertexIndex = commands[cursor + v * 4];
                            int normalIndex = commands[cursor + v * 4 + 1];

                            Assert.InRange(vertexIndex, 0, subModel.Vertices.Count - 1);
                            Assert.InRange(normalIndex, 0, subModel.Normals.Count - 1);
                        }

                        cursor += vertices * 4;
                    }
                }
            }
        }

        Assert.True(meshCount > 0);
        Assert.True(commandCount > 0);
    }

    [Fact]
    public void PlayerModel_Textures_HavePixelsAndPalette()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;

        Assert.All(document.Textures, texture =>
        {
            Assert.NotEmpty(texture.Name);
            Assert.True(texture.Width > 0);
            Assert.True(texture.Height > 0);
            Assert.Equal(texture.Width * texture.Height, texture.Pixels.Length);
            Assert.Equal(768, texture.Palette.Length);
            Assert.False(texture.IsExternal);
        });
    }

    [Fact]
    public void PlayerModel_Sequences_HaveEventsAndAnimationData()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;

        Assert.All(document.Sequences, sequence =>
        {
            Assert.NotEmpty(sequence.Name);
            Assert.True(sequence.FrameCount > 0);
            Assert.InRange(sequence.SequenceGroup, 0, document.SequenceGroups.Count - 1);
            Assert.All(sequence.Events, sequenceEvent =>
                Assert.InRange(sequenceEvent.Frame, 0, sequence.FrameCount));
            Assert.Equal(2, sequence.Blends.Count);
        });

        StudioSequenceGroup group = document.SequenceGroups[0];
        Assert.True(group.IsLoaded);
        Assert.Equal(TestPaths.PlayerModel, group.FilePath, ignoreCase: true);
    }

    [Fact]
    public void TruncatedFile_Throws()
    {
        byte[] bytes = File.ReadAllBytes(TestPaths.PlayerModel);
        string directory = TestPaths.CreateTempDirectory();
        string path = Path.Combine(directory, "truncated.mdl");
        File.WriteAllBytes(path, bytes.AsSpan(0, 1024).ToArray());

        var exception = Assert.Throws<MdlFormatException>(() => StudioModelLoader.Load(path));
        Assert.Contains("truncated", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void WrongId_Throws()
    {
        string directory = TestPaths.CreateTempDirectory();
        string path = CreatePatchedModel(directory, "badid.mdl", (0, "JUNK"u8.ToArray()));

        var exception = Assert.Throws<MdlFormatException>(() => StudioModelLoader.Load(path));
        Assert.Contains("JUNK", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SequenceGroupFile_RedirectsToSiblingMainModel()
    {
        string directory = TestPaths.CreateTempDirectory();
        string mainPath = Path.Combine(directory, "hero.mdl");
        File.Copy(TestPaths.PlayerModel, mainPath);
        string groupPath = Path.Combine(directory, "hero01.mdl");
        WriteSequenceGroupStub(groupPath);

        LoadResult result = StudioModelLoader.Load(groupPath);

        Assert.Equal(mainPath, result.Document.FilePath, ignoreCase: true);
        Assert.Equal(2, result.Document.BodyParts.Count);
        Assert.Equal(11, result.Document.Textures.Count);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void SequenceGroupFile_WithoutSiblingMain_StillThrows()
    {
        string directory = TestPaths.CreateTempDirectory();
        string path = Path.Combine(directory, "orphan01.mdl");
        WriteSequenceGroupStub(path);

        var exception = Assert.Throws<MdlFormatException>(() => StudioModelLoader.Load(path));
        Assert.Contains("IDSQ", exception.Message, StringComparison.Ordinal);
        Assert.Contains("sequence group", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void WrongVersion_Throws()
    {
        string directory = TestPaths.CreateTempDirectory();
        string path = CreatePatchedModel(directory, "badversion.mdl", (4, BitConverter.GetBytes(11)));

        var exception = Assert.Throws<MdlFormatException>(() => StudioModelLoader.Load(path));
        Assert.Contains("11", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingExternalTexture_ProducesWarning()
    {
        string directory = TestPaths.CreateTempDirectory();
        string path = CreatePatchedModel(directory, "notexture.mdl", (184, BitConverter.GetBytes(0)));

        LoadResult result = StudioModelLoader.Load(path);

        Assert.Empty(result.Document.Textures);
        Assert.Empty(result.Document.SkinFamilies);
        Assert.Contains(result.Diagnostics, diagnostic =>
            diagnostic.Severity == DiagnosticSeverity.Warning
            && diagnostic.Message.Contains("notextureT.mdl", StringComparison.Ordinal));
    }

    [Fact]
    public void ExternalTexture_IsLoadedFromCaseInsensitiveFileName()
    {
        string directory = TestPaths.CreateTempDirectory();
        string path = CreatePatchedModel(directory, "exttex.mdl", (184, BitConverter.GetBytes(0)));

        string texturePath = Path.Combine(directory, "exttext.mdl");
        File.WriteAllBytes(texturePath, File.ReadAllBytes(TestPaths.PlayerModel));

        LoadResult result = StudioModelLoader.Load(path);

        Assert.Equal(11, result.Document.Textures.Count);
        Assert.All(result.Document.Textures, texture => Assert.True(texture.IsExternal));
        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Warning);
    }

    [Fact]
    public void ModelWithoutTextureTable_LoadsTexturesFromSiblingTFile()
    {
        string directory = TestPaths.CreateTempDirectory();
        string path = CreateTextureTablelessModel(directory, "outside.mdl");
        File.WriteAllBytes(Path.Combine(directory, "outsideT.mdl"), File.ReadAllBytes(TestPaths.PlayerModel));

        LoadResult result = StudioModelLoader.Load(path);

        // 主文件 numtextures == 0：纹理表与皮肤表都来自同目录的 <name>T.mdl。
        Assert.Equal(11, result.Document.Textures.Count);
        Assert.All(result.Document.Textures, texture =>
        {
            Assert.NotEmpty(texture.Name);
            Assert.True(texture.IsExternal);
            Assert.Equal(texture.Width * texture.Height, texture.Pixels.Length);
            Assert.Equal(768, texture.Palette.Length);
        });

        StudioSkinFamily family = Assert.Single(result.Document.SkinFamilies);
        Assert.Equal(11, family.TextureIndices.Count);
        Assert.All(family.TextureIndices, index => Assert.InRange(index, 0, result.Document.Textures.Count - 1));
        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Warning);
    }

    [Fact]
    public void ModelWithoutTextureTable_MissingTFile_FallsBackToWhiteModel()
    {
        string directory = TestPaths.CreateTempDirectory();
        string path = CreateTextureTablelessModel(directory, "nooutside.mdl");

        LoadResult result = StudioModelLoader.Load(path);

        Assert.Empty(result.Document.Textures);
        Assert.Empty(result.Document.SkinFamilies);
        Assert.Contains(result.Diagnostics, diagnostic =>
            diagnostic.Severity == DiagnosticSeverity.Warning
            && diagnostic.Message.Contains("nooutsideT.mdl", StringComparison.Ordinal)
            && diagnostic.Message.Contains("white", StringComparison.Ordinal));
    }

    [Fact]
    public void ModelWithoutTextureTable_CorruptTFile_FallsBackToWhiteModel()
    {
        string directory = TestPaths.CreateTempDirectory();
        string path = CreateTextureTablelessModel(directory, "badoutside.mdl");
        File.WriteAllBytes(Path.Combine(directory, "badoutsideT.mdl"), "IDST"u8.ToArray());

        LoadResult result = StudioModelLoader.Load(path);

        Assert.Empty(result.Document.Textures);
        Assert.Contains(result.Diagnostics, diagnostic =>
            diagnostic.Severity == DiagnosticSeverity.Warning
            && diagnostic.Message.Contains("Cannot use external texture file", StringComparison.Ordinal));
    }

    [Fact]
    public void MissingSequenceGroup_ProducesWarning()
    {
        string directory = TestPaths.CreateTempDirectory();
        string path = CreatePatchedModel(directory, "nogroup.mdl", (172, BitConverter.GetBytes(2)));

        LoadResult result = StudioModelLoader.Load(path);

        Assert.Equal(2, result.Document.SequenceGroups.Count);
        Assert.False(result.Document.SequenceGroups[1].IsLoaded);
        Assert.Contains(result.Diagnostics, diagnostic =>
            diagnostic.Severity == DiagnosticSeverity.Warning
            && diagnostic.Message.Contains("nogroup01.mdl", StringComparison.Ordinal));
    }

    /// <summary>主文件的纹理表与皮肤表都置 0：GoldSrc 把贴图放进同目录 <c>&lt;name&gt;T.mdl</c> 的形态。</summary>
    private static string CreateTextureTablelessModel(string directory, string fileName)
        => CreatePatchedModel(
            directory,
            fileName,
            (180, BitConverter.GetBytes(0)),
            (184, BitConverter.GetBytes(0)),
            (188, BitConverter.GetBytes(0)),
            (192, BitConverter.GetBytes(0)),
            (196, BitConverter.GetBytes(0)),
            (200, BitConverter.GetBytes(0)));

    /// <summary>写一个只含 244 字节 <c>IDSQ</c> v10 头的序列组桩文件。</summary>
    private static void WriteSequenceGroupStub(string path)
    {
        byte[] bytes = new byte[244];
        "IDSQ"u8.CopyTo(bytes);
        BitConverter.GetBytes(10).CopyTo(bytes, 4);
        "models\\hero01.mdl"u8.CopyTo(bytes.AsSpan(8));
        BitConverter.GetBytes(bytes.Length).CopyTo(bytes, 72);
        File.WriteAllBytes(path, bytes);
    }

    private static string CreatePatchedModel(
        string directory,
        string fileName,
        params (int Offset, byte[] Value)[] patches)
    {
        byte[] bytes = File.ReadAllBytes(TestPaths.PlayerModel);

        foreach ((int offset, byte[] value) in patches)
        {
            value.CopyTo(bytes, offset);
        }

        string path = Path.Combine(directory, fileName);
        File.WriteAllBytes(path, bytes);
        return path;
    }
}

internal static class TestPaths
{
    public static string RepositoryRoot { get; } = FindRepositoryRoot();

    // 测试模型放在 tests/test-models/；缺失时给出明确提示，而不是让每个测试分别报错。
    public static string PlayerModel
    {
        get
        {
            string path = Path.Combine(RepositoryRoot, "tests", "test-models", "player.mdl");
            return File.Exists(path)
                ? path
                : throw new FileNotFoundException(
                    "tests/test-models/player.mdl is missing. Copy it there before running tests.",
                    path);
        }
    }

    /// <summary>tests/test-models/ 下所有可用的 .mdl；用于“对所有模型都成立”的不变量测试。</summary>
    public static IReadOnlyList<string> AllModels()
    {
        string directory = Path.Combine(RepositoryRoot, "tests", "test-models");
        if (!Directory.Exists(directory))
        {
            return [PlayerModel];
        }

        string[] models = Directory.GetFiles(directory, "*.mdl");
        return models.Length == 0 ? [PlayerModel] : models;
    }

    public static string CreateTempDirectory()
    {
        string directory = Path.Combine(
            Path.GetTempPath(), "hlmv-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);

        while (directory is not null)
        {
            // 以已纳入版本控制的 Directory.Build.props 定位仓库根，不依赖 .git。
            if (File.Exists(Path.Combine(directory.FullName, "Directory.Build.props")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Cannot find repository root containing Directory.Build.props.");
    }
}

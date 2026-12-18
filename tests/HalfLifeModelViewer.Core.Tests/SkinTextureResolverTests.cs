using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Core.Presentation;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

public sealed class SkinTextureResolverTests
{
    [Fact]
    public void ResolveTextureIndex_UsesSelectedSkinFamilyMapping()
    {
        StudioModelDocument document = CreateDocument(
            [
                new StudioSkinFamily { Index = 0, TextureIndices = [0, 1, 2] },
                new StudioSkinFamily { Index = 1, TextureIndices = [1, 0, 4] },
                new StudioSkinFamily { Index = 2, TextureIndices = [0, 9, 2] },
            ],
            [0, 1, 2]);

        // 同一 skinref 槽位在不同皮肤族下指向不同的实际纹理索引。
        Assert.Equal(0, SkinTextureResolver.ResolveTextureIndex(document, 0, 0));
        Assert.Equal(1, SkinTextureResolver.ResolveTextureIndex(document, 0, 1));
        Assert.Equal(2, SkinTextureResolver.ResolveTextureIndex(document, 0, 2));

        Assert.Equal(1, SkinTextureResolver.ResolveTextureIndex(document, 1, 0));
        Assert.Equal(0, SkinTextureResolver.ResolveTextureIndex(document, 1, 1));
        Assert.Equal(4, SkinTextureResolver.ResolveTextureIndex(document, 1, 2));

        // 越界索引夹紧；无效槽位或映射到不存在的纹理时返回 -1。
        Assert.Equal(2, SkinTextureResolver.ResolveTextureIndex(document, 99, 2));
        Assert.Equal(-1, SkinTextureResolver.ResolveTextureIndex(document, 0, 3));
        Assert.Equal(-1, SkinTextureResolver.ResolveTextureIndex(document, 0, -1));
        Assert.Equal(-1, SkinTextureResolver.ResolveTextureIndex(document, 2, 1));
    }

    [Fact]
    public void ResolveTextureIndex_WithoutSkinFamilies_FallsBackToTextureIndex()
    {
        StudioModelDocument document = CreateDocument([], [0, 2, 3], textureCount: 3);

        Assert.Equal(2, SkinTextureResolver.ResolveTextureIndex(document, 0, 2));
        Assert.Equal(-1, SkinTextureResolver.ResolveTextureIndex(document, 0, 3));
    }

    [Fact]
    public void FindMeshesUsingTexture_FollowsSelectedSkinFamily()
    {
        StudioModelDocument document = CreateDocument(
            [
                new StudioSkinFamily { Index = 0, TextureIndices = [0, 1, 2] },
                new StudioSkinFamily { Index = 1, TextureIndices = [1, 0, 4] },
            ],
            [0, 1, 2]);

        var family0Texture0 = SkinTextureResolver.FindMeshesUsingTexture(document, 0, 0);
        var family1Texture0 = SkinTextureResolver.FindMeshesUsingTexture(document, 1, 0);
        var family0Texture4 = SkinTextureResolver.FindMeshesUsingTexture(document, 0, 4);
        var family1Texture4 = SkinTextureResolver.FindMeshesUsingTexture(document, 1, 4);

        Assert.Equal(0, Assert.Single(family0Texture0).Mesh.SkinRef);
        Assert.Equal(1, Assert.Single(family1Texture0).Mesh.SkinRef);
        Assert.Empty(family0Texture4);
        Assert.Equal(2, Assert.Single(family1Texture4).Mesh.SkinRef);

        // numtextures 是存储的纹理总数，不等于任一个皮肤族的槽位数。
        Assert.Equal(5, document.Textures.Count);
        Assert.Equal(3, document.SkinFamilies[0].TextureIndices.Count);
        Assert.Equal(3, document.SkinFamilies[1].TextureIndices.Count);
    }

    private static StudioModelDocument CreateDocument(
        IReadOnlyList<StudioSkinFamily> families,
        IReadOnlyList<int> meshSkinRefs,
        int textureCount = 5)
    {
        var textures = new StudioTexture[textureCount];
        for (int i = 0; i < textures.Length; i++)
        {
            textures[i] = new StudioTexture
            {
                Index = i,
                Name = $"texture{i}.bmp",
                Width = 1,
                Height = 1,
                Pixels = new byte[1],
                Palette = new byte[768],
            };
        }

        var meshes = new StudioMesh[meshSkinRefs.Count];
        for (int i = 0; i < meshes.Length; i++)
        {
            meshes[i] = new StudioMesh { Index = i, SkinRef = meshSkinRefs[i] };
        }

        var bodyParts = new[]
        {
            new StudioBodyPart
            {
                Index = 0,
                Name = "body",
                Base = 1,
                SubModels = [new StudioSubModel { Index = 0, Name = "submodel", Meshes = meshes }],
            },
        };

        return new StudioModelDocument(
            new StudioHeader { NumBodyParts = bodyParts.Length, NumTextures = textures.Length },
            Array.Empty<StudioBone>(),
            Array.Empty<StudioBoneController>(),
            Array.Empty<StudioHitbox>(),
            Array.Empty<StudioSequence>(),
            Array.Empty<StudioSequenceGroup>(),
            bodyParts,
            textures,
            families,
            Array.Empty<StudioAttachment>(),
            Array.Empty<StudioTransition>(),
            ReadOnlyMemory<byte>.Empty,
            "synthetic.mdl");
    }
}

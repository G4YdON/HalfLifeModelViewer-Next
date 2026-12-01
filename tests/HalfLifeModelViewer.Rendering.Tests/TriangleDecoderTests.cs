using System.Numerics;
using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Rendering.Tests;

public sealed class TriangleDecoderTests
{
    [Fact]
    public void Strip_DecodesTriangles_WithFlippedWinding()
    {
        var subModel = CreateSubModel(4);
        var mesh = CreateMesh(count: 4, corners:
        [
            (0, 0, 0, 0),
            (1, 1, 64, 0),
            (2, 2, 0, 64),
            (3, 3, 64, 64),
        ]);

        var decoded = TriangleDecoder.Decode(subModel, mesh);

        Assert.Equal(2, decoded.TriangleCount);
        Assert.Equal(4, decoded.Vertices.Length);
        // 坐标全程为 GoldSrc 系，不做转换；GoldSrc 正面为逆时针，D3D 以顺时针为正面，
        // 因此绕序反转：第一条命令的三角形为 (0, 2, 1)。
        Assert.Equal(new uint[] { 0u, 2u, 1u, 2u, 3u, 1u }, decoded.Indices);

        Assert.Equal(new Vector3(0f, 1f, 2f), decoded.Vertices[0].Position);
        // UV 与参考实现一致，直接使用纹素坐标。
        Assert.Equal(new Vector2(0f, 64f), decoded.Vertices[2].TexCoord);
        Assert.Equal(-1, decoded.Vertices[0].BoneIndex);
    }

    [Fact]
    public void Fan_DecodesTriangles()
    {
        var subModel = CreateSubModel(4);
        var mesh = CreateMesh(count: -4, corners:
        [
            (0, 0, 0, 0),
            (1, 1, 0, 0),
            (2, 2, 0, 0),
            (3, 3, 0, 0),
        ]);

        var decoded = TriangleDecoder.Decode(subModel, mesh);

        Assert.Equal(2, decoded.TriangleCount);
        Assert.Equal(new uint[] { 0u, 2u, 1u, 0u, 3u, 2u }, decoded.Indices);
    }

    [Fact]
    public void PlayerModel_EveryMesh_DecodesToDeclaredTriangleCount()
    {
        var document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        int total = 0;

        foreach (var bodyPart in document.BodyParts)
        {
            foreach (var subModel in bodyPart.SubModels)
            {
                foreach (var mesh in subModel.Meshes)
                {
                    var decoded = TriangleDecoder.Decode(subModel, mesh);
                    Assert.Equal(mesh.TriangleCount, decoded.TriangleCount);
                    Assert.All(decoded.Indices, index => Assert.True(index < (uint)decoded.Vertices.Length));
                    total += decoded.TriangleCount;
                }
            }
        }

        Assert.True(total > 0);
    }

    [Fact]
    public void PlayerModel_UvCoordinates_FitTextureBounds()
    {
        var document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        var skin = document.SkinFamilies[0];

        foreach (var bodyPart in document.BodyParts)
        {
            foreach (var subModel in bodyPart.SubModels)
            {
                foreach (var mesh in subModel.Meshes)
                {
                    var texture = document.Textures[skin.TextureIndices[mesh.SkinRef]];
                    var decoded = TriangleDecoder.Decode(subModel, mesh);

                    foreach (var vertex in decoded.Vertices)
                    {
                        Assert.InRange(vertex.TexCoord.X, 0f, texture.Width);
                        Assert.InRange(vertex.TexCoord.Y, 0f, texture.Height);
                    }
                }
            }
        }
    }

    private static StudioSubModel CreateSubModel(int vertexCount)
    {
        var vertices = new StudioVertex[vertexCount];
        var normals = new StudioVertex[vertexCount];
        for (int i = 0; i < vertexCount; i++)
        {
            var position = new Vector3(i, i + 1, i + 2);
            vertices[i] = new StudioVertex(position, null);
            normals[i] = new StudioVertex(Vector3.UnitZ, null);
        }

        return new StudioSubModel
        {
            Vertices = vertices,
            Normals = normals,
        };
    }

    private static StudioMesh CreateMesh(short count, (short Vertex, short Normal, short S, short T)[] corners)
    {
        var commands = new short[1 + (corners.Length * 4) + 1];
        commands[0] = count;
        for (int i = 0; i < corners.Length; i++)
        {
            int offset = 1 + (i * 4);
            commands[offset] = corners[i].Vertex;
            commands[offset + 1] = corners[i].Normal;
            commands[offset + 2] = corners[i].S;
            commands[offset + 3] = corners[i].T;
        }

        return new StudioMesh { TriangleCommands = commands };
    }
}

internal static class TestPaths
{
    // 测试模型放在 test-models/（不在版本控制中）；缺失时给出明确提示，而不是让每个测试分别报错。
    public static string PlayerModel
    {
        get
        {
            string path = Path.Combine(FindRepositoryRoot(), "test-models", "player.mdl");
            return File.Exists(path)
                ? path
                : throw new FileNotFoundException(
                    "test-models/player.mdl is missing. It is not tracked by git; copy it there before running tests.",
                    path);
        }
    }
    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            // 以已纳入版本控制的 Directory.Build.props 定位仓库根，不依赖 docs/ 或 .git。
            if (File.Exists(Path.Combine(directory.FullName, "Directory.Build.props")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Cannot find repository root containing Directory.Build.props.");
    }
}

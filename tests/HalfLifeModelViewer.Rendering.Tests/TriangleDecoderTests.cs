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
        // 坐标含反射，绕序必须反转：第一条命令的三角形为 (0, 2, 1)。
        Assert.Equal(new uint[] { 0u, 2u, 1u, 2u, 3u, 1u }, decoded.Indices);

        // 解码保留 GoldSrc 坐标；转换在蒙皮之后由 ToD3D 完成。
        Assert.Equal(new Vector3(0f, 1f, 2f), decoded.Vertices[0].Position);
        Assert.Equal(new Vector3(-2f, 3f, 1f), TriangleDecoder.ToD3D(new Vector3(1f, 2f, 3f)));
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
    public static string PlayerModel { get; } = Path.Combine(FindRepositoryRoot(), "player.mdl");

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "player.mdl"))
                && Directory.Exists(Path.Combine(directory.FullName, "docs")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Cannot find repository root containing player.mdl.");
    }
}

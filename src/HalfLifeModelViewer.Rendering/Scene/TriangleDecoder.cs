using System.Numerics;
using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer.Rendering;

/// <summary>
/// 一个网格解码后的三角形列表。顶点按三角形角点复制，
/// 因此每个顶点只带一个 UV 与一条骨骼绑定。
/// </summary>
public sealed class DecodedMesh
{
    public DecodedMesh(ModelVertex[] vertices, uint[] indices)
    {
        Vertices = vertices;
        Indices = indices;
    }

    public ModelVertex[] Vertices { get; }

    public uint[] Indices { get; }

    public int TriangleCount => Indices.Length / 3;
}

/// <summary>
/// 解码前的模型顶点：位置与法线保持在 GoldSrc 坐标系，蒙皮完成后再转换到 D3D；
/// UV 以纹素为单位（s、t 各除以 64），由渲染器按纹理尺寸归一化。
/// </summary>
public readonly record struct ModelVertex(Vector3 Position, Vector3 Normal, Vector2 TexCoord, int BoneIndex);

/// <summary>上传到 GPU 的顶点；骨骼索引不上传，蒙皮在 CPU 完成。</summary>
public readonly record struct PackedVertex(Vector3 Position, Vector3 Normal, Vector2 TexCoord)
{
    public const int SizeInBytes = 32;
}

/// <summary>
/// 把 <c>mstudiomesh_t</c> 的三角形命令流解码成索引三角形。
/// 命令流以 <c>short count</c> 开始：正数为三角带，负数为三角扇，0 结束。
/// </summary>
public static class TriangleDecoder
{
    /// <summary>GoldSrc 的 UV 以 1/64 纹素为单位。</summary>
    public const float TexCoordScale = 1f / 64f;

    public static DecodedMesh Decode(StudioSubModel subModel, StudioMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(subModel);
        ArgumentNullException.ThrowIfNull(mesh);

        var commands = mesh.TriangleCommands.Span;
        var vertices = new List<ModelVertex>(mesh.TriangleCount * 3);
        var indices = new List<uint>(mesh.TriangleCount * 3);
        int cursor = 0;

        while (true)
        {
            if (cursor >= commands.Length)
            {
                throw new InvalidOperationException($"网格 {mesh.Index} 的三角形命令缺少结束标记。");
            }

            short count = commands[cursor++];
            if (count == 0)
            {
                break;
            }

            bool isFan = count < 0;
            int cornerCount = Math.Abs((int)count);
            if (cornerCount < 3 || cursor + (cornerCount * 4) > commands.Length)
            {
                throw new InvalidOperationException($"网格 {mesh.Index} 的三角形命令长度无效：{count}。");
            }

            int firstVertex = vertices.Count;
            for (int i = 0; i < cornerCount; i++)
            {
                int offset = cursor + (i * 4);
                int vertexIndex = commands[offset];
                int normalIndex = commands[offset + 1];
                float s = commands[offset + 2] * TexCoordScale;
                float t = commands[offset + 3] * TexCoordScale;

                if ((uint)vertexIndex >= (uint)subModel.Vertices.Count
                    || (uint)normalIndex >= (uint)subModel.Normals.Count)
                {
                    throw new InvalidOperationException($"网格 {mesh.Index} 的顶点或法线索引超出范围。");
                }

                var position = subModel.Vertices[vertexIndex];
                var normal = subModel.Normals[normalIndex];
                vertices.Add(new ModelVertex(
                    position.Position,
                    normal.Position,
                    new Vector2(s, t),
                    position.Bone?.Index ?? -1));
            }

            cursor += cornerCount * 4;

            for (int i = 0; i < cornerCount - 2; i++)
            {
                uint a;
                uint b;
                uint c;
                if (isFan)
                {
                    a = (uint)firstVertex;
                    b = (uint)(firstVertex + i + 1);
                    c = (uint)(firstVertex + i + 2);
                }
                else if ((i & 1) == 0)
                {
                    a = (uint)(firstVertex + i);
                    b = (uint)(firstVertex + i + 1);
                    c = (uint)(firstVertex + i + 2);
                }
                else
                {
                    a = (uint)(firstVertex + i + 1);
                    b = (uint)(firstVertex + i);
                    c = (uint)(firstVertex + i + 2);
                }

                // 坐标转换含一次反射，必须反转绕序才能保持正面朝向。
                indices.Add(a);
                indices.Add(c);
                indices.Add(b);
            }
        }

        return new DecodedMesh(vertices.ToArray(), indices.ToArray());
    }

    /// <summary>GoldSrc（X 前、Y 左、Z 上，右手）转到 D3D（X 右、Y 上、Z 前，左手）。</summary>
    public static Vector3 ToD3D(Vector3 value) => new(-value.Y, value.Z, value.X);
}

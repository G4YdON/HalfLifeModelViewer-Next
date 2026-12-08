using System.Numerics;

namespace HalfLifeModelViewer.Rendering;

/// <summary>
/// CPU 蒙皮：按每顶点骨骼矩阵把模型空间顶点变换到姿态空间。
/// 从 <see cref="SceneRenderer"/> 抽出为纯函数，便于独立测试与基准。
/// </summary>
public static class Skinner
{
    /// <summary>
    /// 把 <paramref name="source"/> 逐顶点变换写入 <paramref name="target"/>。
    /// 骨骼索引越界的顶点按单位矩阵处理；UV 乘以 <paramref name="uvScale"/> 归一化。
    /// </summary>
    public static void Skin(
        ReadOnlySpan<ModelVertex> source,
        Span<PackedVertex> target,
        ReadOnlySpan<Matrix4x4> boneMatrices,
        Vector2 uvScale)
    {
        if (target.Length < source.Length)
        {
            throw new ArgumentException(
                $"Target vertex count {target.Length} is less than source count {source.Length}.",
                nameof(target));
        }

        float uvScaleX = uvScale.X;
        float uvScaleY = uvScale.Y;

        for (int i = 0; i < source.Length; i++)
        {
            ModelVertex vertex = source[i];
            Matrix4x4 matrix = (uint)vertex.BoneIndex < (uint)boneMatrices.Length
                ? boneMatrices[vertex.BoneIndex]
                : Matrix4x4.Identity;

            Vector3 position = Vector3.Transform(vertex.Position, matrix);
            Vector3 normal = Vector3.TransformNormal(vertex.Normal, matrix);
            float lengthSquared = normal.LengthSquared();
            if (lengthSquared > 1e-12f && float.IsFinite(lengthSquared))
            {
                normal /= MathF.Sqrt(lengthSquared);
            }
            else
            {
                normal = Vector3.UnitZ;
            }

            // 蒙皮后直接写入 GoldSrc 坐标，场景全程使用该坐标系。
            // UV 必须在此处同样归一化，否则会把纹素坐标重新写回顶点缓冲。
            target[i] = new PackedVertex(
                position,
                normal,
                new Vector2(vertex.TexCoord.X * uvScaleX, vertex.TexCoord.Y * uvScaleY));
        }
    }
}

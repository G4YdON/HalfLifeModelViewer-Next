using System.Numerics;
using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Rendering.Tests;

/// <summary>
/// <see cref="Skinner"/> 的性质测试。
/// 这些性质在重构（抽出纯函数、按姿态版本去重）前后都必须成立：
/// 蒙皮是“逐顶点独立”的，且只依赖该顶点的骨骼矩阵。
/// </summary>
public sealed class SkinnerTests
{
    private static readonly Vector2 UvScale = new(1f / 256f, 1f / 128f);

    [Fact]
    public void Skin_IsPointwise_EachVertexDependsOnlyOnItsOwnBone()
    {
        var source = new[]
        {
            new ModelVertex(new Vector3(1, 2, 3), Vector3.UnitX, new Vector2(4, 8), 0),
            new ModelVertex(new Vector3(-1, 0, 2), Vector3.UnitY, new Vector2(16, 32), 1),
            new ModelVertex(new Vector3(5, 5, 5), Vector3.UnitZ, new Vector2(64, 128), 2),
        };
        var bones = new[]
        {
            Matrix4x4.CreateRotationZ(0.5f) * Matrix4x4.CreateTranslation(10, 0, 0),
            Matrix4x4.CreateRotationX(-0.25f),
            Matrix4x4.CreateScale(1f) * Matrix4x4.CreateTranslation(0, 7, 0),
        };

        var together = new PackedVertex[source.Length];
        Skinner.Skin(source, together, bones, UvScale);

        // 逐顶点单独蒙皮，结果必须与整体蒙皮逐位一致。
        for (int i = 0; i < source.Length; i++)
        {
            var single = new PackedVertex[1];
            Skinner.Skin(source.AsSpan(i, 1), single, bones, UvScale);
            Assert.Equal(single[0], together[i]);
        }
    }

    [Fact]
    public void Skin_IdentityBone_OnlyScaleUv_AndKeepsPositionAndNormal()
    {
        var source = new[]
        {
            new ModelVertex(new Vector3(3, -4, 5), Vector3.Normalize(new Vector3(1, 2, 3)), new Vector2(10, 20), 0),
        };
        var target = new PackedVertex[1];

        Skinner.Skin(source, target, [Matrix4x4.Identity], UvScale);

        Assert.Equal(source[0].Position, target[0].Position);
        Assert.Equal(source[0].Normal, target[0].Normal, new VectorComparer(1e-6f));
        Assert.Equal(source[0].TexCoord.X * UvScale.X, target[0].TexCoord.X, 1e-6f);
        Assert.Equal(source[0].TexCoord.Y * UvScale.Y, target[0].TexCoord.Y, 1e-6f);
    }

    [Fact]
    public void Skin_RigidBone_PreservesNormalLength()
    {
        // 刚性（纯旋转 + 平移）骨骼不改变向量长度，因此法线保持单位长度。
        Matrix4x4 bone = Matrix4x4.CreateRotationY(1.1f) * Matrix4x4.CreateTranslation(3, -2, 9);
        var rng = new Random(1234);
        var source = new ModelVertex[64];
        for (int i = 0; i < source.Length; i++)
        {
            var normal = Vector3.Normalize(new Vector3(
                (float)rng.NextDouble() - 0.5f,
                (float)rng.NextDouble() - 0.5f,
                (float)rng.NextDouble() - 0.5f));
            source[i] = new ModelVertex(Vector3.Zero, normal, Vector2.Zero, 0);
        }

        var target = new PackedVertex[source.Length];
        Skinner.Skin(source, target, [bone], Vector2.One);

        foreach (PackedVertex vertex in target)
        {
            Assert.Equal(1f, vertex.Normal.Length(), 1e-5f);
        }
    }

    [Fact]
    public void Skin_OutOfRangeBoneIndex_FallsBackToIdentity()
    {
        var source = new[]
        {
            new ModelVertex(new Vector3(1, 2, 3), Vector3.UnitX, Vector2.Zero, 7),
        };
        var target = new PackedVertex[1];

        // 骨骼索引 7 超出仅含 1 个矩阵的数组。
        Skinner.Skin(source, target, [Matrix4x4.CreateTranslation(100, 0, 0)], Vector2.One);

        Assert.Equal(source[0].Position, target[0].Position);
        Assert.Equal(source[0].Normal, target[0].Normal, new VectorComparer(1e-6f));
    }

    [Fact]
    public void Skin_DegenerateNormal_FallsBackToUnitZ()
    {
        // 缩放为 0 的矩阵把法线压成零向量，必须回退为 +Z 而不是 NaN。
        var source = new[]
        {
            new ModelVertex(Vector3.Zero, Vector3.UnitX, Vector2.Zero, 0),
        };
        var target = new PackedVertex[1];

        Skinner.Skin(source, target, [new Matrix4x4()], Vector2.One);

        Assert.Equal(Vector3.UnitZ, target[0].Normal);
        Assert.True(float.IsFinite(target[0].Normal.X));
    }

    [Fact]
    public void Skin_TargetSmallerThanSource_Throws()
    {
        var source = new[]
        {
            new ModelVertex(Vector3.Zero, Vector3.UnitX, Vector2.Zero, 0),
            new ModelVertex(Vector3.Zero, Vector3.UnitX, Vector2.Zero, 0),
        };

        Assert.Throws<ArgumentException>(() =>
            Skinner.Skin(source, new PackedVertex[1], [Matrix4x4.Identity], Vector2.One));
    }

    [Fact]
    public void Skin_EmptySource_DoesNothing()
    {
        var target = new PackedVertex[1];
        var before = target[0];

        Skinner.Skin([], target, [Matrix4x4.Identity], Vector2.One);

        Assert.Equal(before, target[0]);
    }

    [Fact]
    public void Skin_TranslationBone_MovesPositionByTranslationOnly()
    {
        var source = new[]
        {
            new ModelVertex(new Vector3(1, 1, 1), Vector3.UnitZ, Vector2.Zero, 0),
        };
        var target = new PackedVertex[1];

        Skinner.Skin(source, target, [Matrix4x4.CreateTranslation(5, 6, 7)], Vector2.One);

        Assert.Equal(new Vector3(6, 7, 8), target[0].Position);
        Assert.Equal(Vector3.UnitZ, target[0].Normal);
    }

    /// <summary>逐分量比较，避免 Vector3 默认成员相等性带来的库版本差异。</summary>
    private sealed class VectorComparer(float tolerance) : IEqualityComparer<Vector3>
    {
        public bool Equals(Vector3 x, Vector3 y)
            => Vector3.Distance(x, y) <= tolerance;

        public int GetHashCode(Vector3 obj) => obj.GetHashCode();
    }
}

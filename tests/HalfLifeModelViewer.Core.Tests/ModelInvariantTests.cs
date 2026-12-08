using System.Numerics;
using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

/// <summary>
/// 从加载器 / 写入器 / 动画器代码里反推出来的隐含不变量。
/// 每条断言都对应一个“代码默认成立、但从未被写下来”的前提；
/// 若某天模型或代码破坏它，测试会直接失败而不是静默产生错误姿态或损坏文件。
/// </summary>
public sealed class ModelInvariantTests
{
    [Fact]
    public void Invariant_BoneParentsAlwaysComeBeforeChildren()
    {
        // 骨骼求值按数组顺序累乘父矩阵；GoldSrc 格式要求父骨骼在下标更小的位置。
        // 这条不变量是 BoneAnimator 正确性的前提。
        foreach (string path in TestPaths.AllModels())
        {
            StudioModelDocument document = StudioModelLoader.Load(path).Document;

            for (int i = 0; i < document.Bones.Count; i++)
            {
                int parent = document.Bones[i].ParentIndex;
                Assert.True(
                    parent < i,
                    $"{Path.GetFileName(path)} 骨骼 {i} 的父骨骼 {parent} 不在它之前");
            }
        }
    }

    [Fact]
    public void Invariant_EveryReferencedBoneIndexIsInRange()
    {
        foreach (string path in TestPaths.AllModels())
        {
            StudioModelDocument document = StudioModelLoader.Load(path).Document;
            int boneCount = document.Bones.Count;

            foreach (StudioHitbox hitbox in document.Hitboxes)
            {
                Assert.InRange(hitbox.BoneIndex, 0, boneCount - 1);
            }

            foreach (StudioAttachment attachment in document.Attachments)
            {
                Assert.InRange(attachment.BoneIndex, 0, boneCount - 1);
            }

            foreach (StudioBoneController controller in document.BoneControllers)
            {
                if (controller.BoneIndex >= 0)
                {
                    Assert.InRange(controller.BoneIndex, 0, boneCount - 1);
                }
            }
        }
    }

    [Fact]
    public void Invariant_SequenceEventFramesStayInsideTheSequence()
    {
        foreach (string path in TestPaths.AllModels())
        {
            StudioModelDocument document = StudioModelLoader.Load(path).Document;

            foreach (StudioSequence sequence in document.Sequences)
            {
                foreach (StudioSequenceEvent evt in sequence.Events)
                {
                    Assert.InRange(evt.Frame, 0, Math.Max(0, sequence.FrameCount - 1));
                    Assert.True(evt.Options.Length <= 63, "事件选项超过 63 字节字段宽度");
                }
            }
        }
    }

    [Fact]
    public void Invariant_HeaderDeclaredLengthMatchesActualFileSize()
    {
        foreach (string path in TestPaths.AllModels())
        {
            StudioModelDocument document = StudioModelLoader.Load(path).Document;
            long actual = new FileInfo(path).Length;

            Assert.Equal(actual, document.Header.Length);
        }
    }

    [Fact]
    public void Invariant_TexturePixelAndPaletteLengthsMatchDeclaredDimensions()
    {
        foreach (string path in TestPaths.AllModels())
        {
            StudioModelDocument document = StudioModelLoader.Load(path).Document;

            foreach (StudioTexture texture in document.Textures)
            {
                if (texture.Width <= 0 || texture.Height <= 0)
                {
                    continue;
                }

                Assert.True(
                    texture.Pixels.Length >= texture.Width * texture.Height,
                    $"纹理 {texture.Name} 像素数不足");
                Assert.True(texture.Palette.Length >= 768, $"纹理 {texture.Name} 调色板不足 768 字节");
            }
        }
    }

    [Fact]
    public void Invariant_BoneMatricesAreOrthonormalForEverySequenceAndFrame()
    {
        // 刚性骨骼矩阵必须保持正交且行列式为 +1；否则蒙皮会引入剪切/镜像。
        foreach (string path in TestPaths.AllModels())
        {
            StudioModelDocument document = StudioModelLoader.Load(path).Document;
            if (document.Bones.Count == 0 || document.Sequences.Count == 0)
            {
                continue;
            }

            var matrices = new Matrix4x4[document.Bones.Count];

            for (int seq = 0; seq < document.Sequences.Count; seq++)
            {
                int frameCount = Math.Max(1, document.Sequences[seq].FrameCount);
                for (int f = 0; f < frameCount; f += Math.Max(1, frameCount / 8))
                {
                    Core.Animation.BoneAnimator.Evaluate(
                        document,
                        new Core.Animation.PoseInputs { SequenceIndex = seq, Frame = f },
                        matrices);

                    for (int b = 0; b < matrices.Length; b++)
                    {
                        Matrix4x4 m = matrices[b];
                        var row0 = new Vector3(m.M11, m.M12, m.M13);
                        var row1 = new Vector3(m.M21, m.M22, m.M23);
                        var row2 = new Vector3(m.M31, m.M32, m.M33);

                        Assert.Equal(1f, row0.Length(), 2e-3f);
                        Assert.Equal(1f, row1.Length(), 2e-3f);
                        Assert.Equal(1f, row2.Length(), 2e-3f);
                        Assert.Equal(0f, Vector3.Dot(row0, row1), 3e-3f);
                        Assert.Equal(0f, Vector3.Dot(row0, row2), 3e-3f);
                        Assert.Equal(0f, Vector3.Dot(row1, row2), 3e-3f);
                        Assert.Equal(1f, m.GetDeterminant3x3(), 3e-3f);
                    }
                }
            }
        }
    }

    [Fact]
    public void Invariant_SavingAnUnmodifiedDocumentWritesNothing()
    {
        // 就地补丁的契约：没有任何编辑时不得改动字节，也不得触碰文件。
        string source = TestPaths.PlayerModel;
        string directory = TestPaths.CreateTempDirectory();
        string copy = Path.Combine(directory, "untouched.mdl");
        File.Copy(source, copy);

        byte[] before = File.ReadAllBytes(copy);
        LoadResult result = StudioModelLoader.Load(copy);
        IReadOnlyList<string> written = StudioModelWriter.Save(result.Document);
        byte[] after = File.ReadAllBytes(copy);

        Assert.Empty(written);
        Assert.Equal(before, after);
    }
}

/// <summary>正交矩阵的三阶行列式，用于验证没有镜像/剪切。</summary>
internal static class MatrixDeterminantExtensions
{
    public static float GetDeterminant3x3(this Matrix4x4 m)
        => (m.M11 * ((m.M22 * m.M33) - (m.M23 * m.M32)))
            - (m.M12 * ((m.M21 * m.M33) - (m.M23 * m.M31)))
            + (m.M13 * ((m.M21 * m.M32) - (m.M22 * m.M31)));
}

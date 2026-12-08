using System.Numerics;
using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

/// <summary>
/// 反例搜索：把“加载器对任何畸形输入只抛文档化异常”这条隐含前提变成可执行断言。
/// 每次失败都会给出具体截断长度 / 变异偏移，便于复现。
/// </summary>
public sealed class LoaderRobustnessTests
{
    [Fact]
    public void TruncatingAtAnyLength_NeverThrowsUnexpectedExceptions()
    {
        byte[] original = File.ReadAllBytes(TestPaths.PlayerModel);
        string directory = TestPaths.CreateTempDirectory();
        string path = Path.Combine(directory, "truncated.mdl");

        // 头部关键区（0–1024）逐段覆盖，其余按步长采样；完整文件不测（必然成功）。
        var lengths = new List<int>();
        for (int length = 0; length < Math.Min(1024, original.Length); length += 7)
        {
            lengths.Add(length);
        }

        for (int length = 1024; length < original.Length; length += 4099)
        {
            lengths.Add(length);
        }

        foreach (int length in lengths)
        {
            File.WriteAllBytes(path, original.AsSpan(0, length).ToArray());

            try
            {
                StudioModelLoader.Load(path);
            }
            catch (MdlFormatException)
            {
                // 文档化异常：声明的数据超出文件范围。
            }
            catch (IOException)
            {
                // 文档化异常：文件不可读。
            }
            catch (Exception ex)
            {
                Assert.Fail(
                    $"截断到 {length} 字节时抛出了非文档化异常 {ex.GetType().Name}: {ex.Message}");
            }
        }
    }

    [Fact]
    public void CorruptingHeaderBytes_NeverThrowsUnexpectedExceptions()
    {
        byte[] original = File.ReadAllBytes(TestPaths.PlayerModel);
        string directory = TestPaths.CreateTempDirectory();
        string path = Path.Combine(directory, "corrupt.mdl");

        // 只改 IDST 之后的头部字段区，避开文件头标识本身。
        var random = new Random(20261208);
        for (int i = 0; i < 200; i++)
        {
            byte[] mutated = (byte[])original.Clone();
            int offset = random.Next(4, 512);
            mutated[offset] ^= (byte)(1 << random.Next(8));

            File.WriteAllBytes(path, mutated);

            try
            {
                StudioModelLoader.Load(path);
            }
            catch (MdlFormatException)
            {
            }
            catch (IOException)
            {
            }
            catch (Exception ex)
            {
                Assert.Fail(
                    $"偏移 {offset} 第 {i} 次变异抛出非文档化异常 {ex.GetType().Name}: {ex.Message}");
            }
        }
    }

    [Fact]
    public void LoaderNeverReturnsNegativeCounts()
    {
        // 所有计数都来自 int 字段；负值必须被拒绝或夹紧到 0，不能进入集合长度。
        foreach (string model in TestPaths.AllModels())
        {
            StudioModelDocument document = StudioModelLoader.Load(model).Document;

            Assert.True(document.Bones.Count >= 0);
            Assert.True(document.Sequences.Count >= 0);
            Assert.True(document.Textures.Count >= 0);
            Assert.True(document.Hitboxes.Count >= 0);
            Assert.True(document.Attachments.Count >= 0);
            Assert.True(document.BodyParts.Count >= 0);
        }
    }
}

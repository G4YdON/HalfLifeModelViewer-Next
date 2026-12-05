using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

/// <summary>
/// 本地化资源的一致性检查：中英文键集合必须完全相同，并且同一键的格式化占位符一致。
/// 测试在 CI 的 dotnet test 里运行，缺键会直接失败。
/// </summary>
public sealed class LocalizationTests
{
    private static readonly Regex PlaceholderPattern = new(@"\{\d+\}", RegexOptions.Compiled);
    private static readonly Regex XamlUidPattern = new(@"x:Uid=""([^""]+)""", RegexOptions.Compiled);
    private static readonly Regex StringsCallPattern = new(@"Strings\.(?:Get|Format)\(""([^""]+)""", RegexOptions.Compiled);

    [Fact]
    public void ResourceKeysMatchBetweenLanguages()
    {
        Dictionary<string, string> en = Load("en-US");
        Dictionary<string, string> zh = Load("zh-CN");

        Assert.Equal(en.Keys.OrderBy(key => key, StringComparer.Ordinal), zh.Keys.OrderBy(key => key, StringComparer.Ordinal));
    }

    [Fact]
    public void FormatPlaceholdersMatchBetweenLanguages()
    {
        Dictionary<string, string> en = Load("en-US");
        Dictionary<string, string> zh = Load("zh-CN");

        foreach ((string key, string value) in en)
        {
            string[] enPlaceholders = Placeholders(value);
            string[] zhPlaceholders = Placeholders(zh[key]);
            Assert.True(
                enPlaceholders.SequenceEqual(zhPlaceholders),
                $"占位符不一致：{key}（en: {string.Join(", ", enPlaceholders)}；zh: {string.Join(", ", zhPlaceholders)}）");
        }
    }

    [Fact]
    public void ResourcesAreNotEmpty()
    {
        foreach (string culture in new[] { "en-US", "zh-CN" })
        {
            foreach ((string key, string value) in Load(culture))
            {
                Assert.False(string.IsNullOrWhiteSpace(value), $"{culture} 的 {key} 为空");
            }
        }
    }


    [Fact]
    public void XamlUidsHaveResources()
    {
        Dictionary<string, string> resources = Load("en-US");
        string root = FindRepositoryRoot();
        foreach (string file in Directory.EnumerateFiles(
                     Path.Combine(root, "src", "HalfLifeModelViewer.GUI"),
                     "*.xaml",
                     SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            {
                continue;
            }

            string text = File.ReadAllText(file);
            foreach (Match match in XamlUidPattern.Matches(text))
            {
                string uid = match.Groups[1].Value;
                Assert.True(
                    resources.Keys.Any(key => key.StartsWith(uid + ".", StringComparison.Ordinal)),
                    $"{Path.GetFileName(file)} 的 x:Uid=\"{uid}\" 没有对应资源");
            }
        }
    }

    [Fact]
    public void CodeResourceKeysExist()
    {
        Dictionary<string, string> resources = Load("en-US");
        string root = FindRepositoryRoot();
        foreach (string file in Directory.EnumerateFiles(
                     Path.Combine(root, "src", "HalfLifeModelViewer.GUI"),
                     "*.cs",
                     SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                || file.EndsWith("Strings.cs", StringComparison.Ordinal))
            {
                continue;
            }

            string text = File.ReadAllText(file);
            foreach (Match match in StringsCallPattern.Matches(text))
            {
                string key = match.Groups[1].Value;
                Assert.True(resources.ContainsKey(key), $"{Path.GetFileName(file)} 引用了不存在的资源键：{key}");
            }
        }
    }

    private static string[] Placeholders(string value)
        => PlaceholderPattern.Matches(value)
            .Select(match => match.Value)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();

    private static Dictionary<string, string> Load(string culture)
    {
        string root = FindRepositoryRoot();
        string path = Path.Combine(root, "src", "HalfLifeModelViewer.GUI", "Strings", culture, "Resources.resw");
        Assert.True(File.Exists(path), $"找不到资源文件：{path}");

        XDocument document = XDocument.Load(path);
        return document.Root!
            .Elements("data")
            .ToDictionary(
                data => data.Attribute("name")!.Value,
                data => data.Element("value")?.Value ?? string.Empty,
                StringComparer.Ordinal);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "HalfLifeModelViewer-Next.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("找不到 HalfLifeModelViewer-Next.slnx，无法定位仓库根目录。");
    }
}

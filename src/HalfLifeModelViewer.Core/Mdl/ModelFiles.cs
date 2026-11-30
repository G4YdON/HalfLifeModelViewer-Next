using System.IO;

namespace HalfLifeModelViewer.Core.Mdl;

/// <summary>
/// 模型主文件与同目录外部资源（<c>&lt;name&gt;T.mdl</c>、<c>&lt;name&gt;01.mdl</c>）的定位规则。
/// 加载与保存共用，避免两边对同一文件找到不同结果。
/// </summary>
internal static class ModelFiles
{
    /// <summary>主文件加后缀后的外部文件名，例如 <c>player</c> + <c>"T"</c> + <c>.mdl</c>。</summary>
    public static string SidecarName(string modelPath, string suffix)
        => Path.GetFileNameWithoutExtension(modelPath) + suffix + Path.GetExtension(modelPath);

    /// <summary>在模型所在目录按文件名查找，大小写不敏感，不递归子目录。</summary>
    public static string? FindSibling(string modelPath, string fileName)
    {
        string directory = Path.GetDirectoryName(modelPath) ?? ".";
        if (directory.Length == 0)
        {
            directory = ".";
        }

        string directPath = Path.Combine(directory, fileName);
        if (File.Exists(directPath))
        {
            return directPath;
        }

        if (!Directory.Exists(directory))
        {
            return null;
        }

        try
        {
            foreach (string candidate in Directory.EnumerateFiles(directory))
            {
                if (string.Equals(Path.GetFileName(candidate), fileName, StringComparison.OrdinalIgnoreCase))
                {
                    return candidate;
                }
            }
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        return null;
    }
}

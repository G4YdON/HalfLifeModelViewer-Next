using System.IO;

namespace HalfLifeModelViewer_Next.Services;

/// <summary>
/// 未处理异常的记录文件，与 settings.json 同在程序目录下。只追加，写入失败时忽略。
/// </summary>
public static class ErrorLog
{
    public const string FileName = "error.log";

    public static string FilePath => Path.Combine(AppContext.BaseDirectory, FileName);

    public static void Write(string source, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        try
        {
            File.AppendAllText(
                FilePath,
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{source}]{Environment.NewLine}{exception}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (Exception)
        {
            // 日志写不进去时不能再抛出异常。
        }
    }
}

namespace HalfLifeModelViewer_Next.Services;

/// <summary>启动参数：待打开的模型路径与 Portable 模式开关。</summary>
public sealed class CommandLineOptions
{
    public static CommandLineOptions Empty { get; } = new();

    /// <summary>是否使用 exe 所在目录保存设置与日志。</summary>
    public bool IsPortable { get; private init; }

    /// <summary>按命令行顺序排列的模型路径；首个用于启动时打开。</summary>
    public IReadOnlyList<string> Files { get; private init; } = Array.Empty<string>();

    public static CommandLineOptions Parse(IEnumerable<string> arguments)
    {
        var portable = false;
        var files = new List<string>();

        foreach (var argument in arguments)
        {
            if (string.Equals(argument, "--portable", StringComparison.OrdinalIgnoreCase))
            {
                portable = true;
            }
            else if (argument.Length > 0 && !argument.StartsWith("--", StringComparison.Ordinal))
            {
                files.Add(argument);
            }
        }

        return new CommandLineOptions
        {
            IsPortable = portable,
            Files = files,
        };
    }
}

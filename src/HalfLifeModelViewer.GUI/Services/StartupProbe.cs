using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace HalfLifeModelViewer.GUI.Services;

/// <summary>
/// 启动耗时探针。设置环境变量 <c>HLMV_STARTUP_LOG</c> 为文件路径后，进程把每个阶段的
/// 「距进程创建毫秒 / 距上一阶段毫秒」追加写入该文件；未设置时所有方法立即返回。
/// 只在界面线程调用，失败一律忽略，不影响正常启动。
/// </summary>
internal static class StartupProbe
{
    /// <summary>探针日志路径的环境变量名。</summary>
    public const string LogPathVariable = "HLMV_STARTUP_LOG";

    private static readonly string? LogFile = Environment.GetEnvironmentVariable(LogPathVariable);

    private static readonly bool Enabled = !string.IsNullOrWhiteSpace(LogFile);

    private static long _clockOrigin;
    private static double _processStartOffsetMs;
    private static bool _originCaptured;
    private static double _lastElapsedMs;

    /// <summary>探针是否启用；未启用时 <see cref="Mark"/> 是空操作。</summary>
    public static bool IsEnabled => Enabled;

    /// <summary>记录一个阶段：距进程创建的毫秒数、距上一阶段的毫秒数与阶段名。</summary>
    public static void Mark(string stage)
    {
        if (!Enabled)
        {
            return;
        }

        if (!_originCaptured)
        {
            CaptureOrigin();
        }

        long now = Stopwatch.GetTimestamp();
        double elapsed = _processStartOffsetMs + (now - _clockOrigin) * 1000.0 / Stopwatch.Frequency;
        double delta = elapsed - _lastElapsedMs;
        _lastElapsedMs = elapsed;

        try
        {
            File.AppendAllText(
                LogFile!,
                string.Format(CultureInfo.InvariantCulture, "{0}\t{1:F1}\t{2:F1}", stage, elapsed, delta) + Environment.NewLine);
        }
        catch (Exception)
        {
            // 探针写不进文件时保持静默：它是诊断工具，不能影响启动。
        }
    }

    /// <summary>
    /// 以首次标记的时刻为时钟零点，并用进程创建时间换算偏移，
    /// 这样记录的数值包含 CLR 与运行时初始化（开始标记之前的耗时）。
    /// </summary>
    private static void CaptureOrigin()
    {
        _originCaptured = true;
        _clockOrigin = Stopwatch.GetTimestamp();

        try
        {
            using var process = Process.GetCurrentProcess();
            _processStartOffsetMs = (DateTime.Now - process.StartTime).TotalMilliseconds;
        }
        catch (Exception)
        {
            _processStartOffsetMs = 0;
        }
    }
}

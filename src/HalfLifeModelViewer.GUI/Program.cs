using HalfLifeModelViewer.GUI.Services;

namespace HalfLifeModelViewer.GUI;

/// <summary>
/// 进程入口。取代 XAML 生成的 Main：在 <c>Application.Start</c> 之前先判断本次启动
/// 是「把模型交给已运行的实例」还是「自己开一个窗口」，这样被转发的进程不会闪一下窗口。
/// 其余初始化（ComWrappers、Application.Start）仍交给生成的 <c>XamlGeneratedProgram</c>。
/// </summary>
public static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        StartupProbe.Mark("main");

        try
        {
            if (TryRedirectToRunningInstance(args))
            {
                return;
            }
        }
        catch (Exception ex)
        {
            // 单实例转发出问题时照常启动，比让进程直接崩掉更有用。
            ErrorLog.Write("Program.Main", ex);
        }

        StartupProbe.Mark("single-instance");

        // 在任何 XAML/资源查找之前定下本次进程的语言；运行中可在标题栏或设置页热切换。
        AppLanguage.Apply(SettingsService.Load().Language);
        StartupProbe.Mark("app-language");
        XamlGeneratedProgram.XamlGeneratedMain();
    }

    /// <summary>
    /// 这次启动是否需要转发给已运行的实例。成功转发时返回 true，调用方直接退出；
    /// 返回 false 时由调用方照常创建窗口（首个实例、设置要求独立实例，或转发失败）。
    /// </summary>
    private static bool TryRedirectToRunningInstance(string[] args)
    {
        CommandLineOptions options = CommandLineOptions.Parse(args);
        AppSettings settings = SettingsService.Load();

        if (SingleInstance.TryBecomePrimary())
        {
            // 第一个实例：后台监听管道，接收之后由资源管理器转来的模型路径。
            SingleInstance.StartListening();
            return false;
        }

        return !settings.OpenInNewInstance && SingleInstance.TrySendToRunningInstance(options.Files);
    }
}

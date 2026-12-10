using HalfLifeModelViewer.GUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Xaml.Shapes;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;
using Windows.Foundation;
using Windows.Foundation.Collections;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace HalfLifeModelViewer.GUI
{
    /// <summary>
    /// Provides application-specific behavior to supplement the default Application class.
    /// </summary>
    public partial class App : Application
    {
        private Window? _window;

        /// <summary>
        /// Initializes the singleton application object.  This is the first line of authored code
        /// executed, and as such is the logical equivalent of main() or WinMain().
        /// </summary>
        public App()
        {
            StartupProbe.Mark("app-ctor");
            InitializeComponent();
            StartupProbe.Mark("app-resources");
            Options = CommandLineOptions.Parse(Environment.GetCommandLineArgs().Skip(1));
            Settings = SettingsService.Load();
            StartupProbe.Mark("app-config");
            UnhandledException += OnUnhandledException;
        }

        /// <summary>
        /// 界面回调中抛出的异常不再让程序直接崩溃：记录到 error.log，并在状态栏提示。
        /// </summary>
        private void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
        {
            ErrorLog.Write("UnhandledException", e.Exception ?? new Exception(e.Message));
            e.Handled = true;

            if (_window is MainWindow window)
            {
                window.ReportError(Strings.Format("Status_Error", e.Message));
            }
        }

        /// <summary>当前进程的启动参数。</summary>
        public static CommandLineOptions Options { get; private set; } = CommandLineOptions.Empty;

        /// <summary>当前生效的全局选项；由设置页写入并通过 SettingsService 持久化。</summary>
        public static AppSettings Settings { get; internal set; } = AppSettings.Default;

        /// <summary>当前主窗口；供信息页打开文件选择器与显示状态提示。</summary>
        public static MainWindow? Shell { get; private set; }

        /// <summary>
        /// Invoked when the application is launched.
        /// </summary>
        /// <param name="args">Details about the launch request and process.</param>
        protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
        {
            StartupProbe.Mark("launched");
            _window = new MainWindow();
            StartupProbe.Mark("window-built");
            Shell = (MainWindow)_window;
            _window.Activate();
            StartupProbe.Mark("activated");
        }
    }
}

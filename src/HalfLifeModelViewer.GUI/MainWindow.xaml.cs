using System.IO;
using System.Runtime.InteropServices;
using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.GUI.Controls;
using HalfLifeModelViewer.GUI.Models;
using HalfLifeModelViewer.GUI.Services;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace HalfLifeModelViewer.GUI;

/// <summary>
/// 主窗口外壳：菜单栏、命令栏、多标签视图、左侧面板切换与状态栏。
/// 每个标签的内容是一个 <see cref="DocumentView"/>，独立持有相机、序列、帧与渲染设置。
/// </summary>
public sealed partial class MainWindow : Window
{
    private const string SettingsTabTag = "settings";

    /// <summary>标题栏主题按钮的当前模式，与 settings.json 里的 Theme 同步。</summary>
    private AppThemeMode _themeMode = AppThemeMode.System;

    private TabViewItem? _settingsTab;

    /// <summary>临时状态提示的取消令牌；新提示会取消旧提示的清除计时。</summary>
    private CancellationTokenSource? _statusCts;

    /// <summary>用户已经确认过关闭（保存完或选择不保存），之后的关闭请求直接放行。</summary>
    private bool _closeConfirmed;

    /// <summary>关闭提示框正在显示，避免连点关闭按钮时弹出多个对话框。</summary>
    private bool _closePromptOpen;

    /// <summary>首帧之后才执行的启动工作队列，见 <see cref="DeferUntilFirstFrame"/>。</summary>
    private readonly Queue<Action> _deferredStartup = new();

    private bool _deferredStartupScheduled;

    private bool _firstFrameRendered;

    public MainWindow()
    {
        StartupProbe.Mark("window-ctor");

        InitializeComponent();
        StartupProbe.Mark("window-xaml");
        Title = Strings.Get("App_ProductName");

        StartupProbe.Mark("window-chrome");

        _themeMode = AppTheme.Parse(App.Settings.Theme);
        ConfigureTitleBar();
        StartupProbe.Mark("window-titlebar");
        AppWindow.Closing += OnAppWindowClosing;

        // 显式选中默认页：XAML 虽有 IsSelected="True"，但不同步 SelectedItem 时
        // NavigationView 会在加载阶段再做一次选择校正，多出一轮侧栏布局，首帧反而更晚。
        Sections.SelectedItem = ModelDataSection;
        StartupProbe.Mark("section-selected");

        bool firstLoaded = true;
        foreach (var path in App.Options.Files)
        {
            if (OpenModel(path, firstLoaded))
            {
                firstLoaded = false;
            }
        }

        UpdateContentVisibility();
        UpdateFilePath();
        StartupProbe.Mark("window-ready");

        // 下面这些都不影响第一帧，排到窗口画出来之后再执行：
        // 工具栏提示与复制支持、语言按钮的提示，以及单实例管道订阅。
        DeferUntilFirstFrame(ApplyStartupBackdrop);

        // 系统绘制按钮的颜色是 10 次同步 DWM 调用，放到低优先级队列：
        // 三维视图初始化在常规优先级上排队会先跑，模型因此更早画出来。
        DeferUntilFirstFrame(() => DispatcherQueue.TryEnqueue(
            Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, ApplyStartupSystemColors));
        DeferUntilFirstFrame(ApplyStartupLocalizationAndCopySupport);

        // 之后由资源管理器打开的模型会转发到这里：在已有窗口里加标签页。
        // 窗口建好前收到的路径由 SingleInstance 排队，Subscribe 会补发，因此放晚不会丢。
        DeferUntilFirstFrame(() => SingleInstance.Subscribe(OnFilesFromShell));
    }

    /// <summary>
    /// 窗口背景与图标：紧跟首帧执行。Mica 晚挂会让窗口先露出一帧纯色背景，
    /// 所以这两项不走低优先级队列。
    /// </summary>
    private void ApplyStartupBackdrop()
    {
        // 标题栏、任务栏与 Alt-Tab 共用 Assets/app.ico；ApplicationIcon 只嵌入 exe，不会复制到输出目录。
        string appIconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
        if (File.Exists(appIconPath))
        {
            AppWindow.SetIcon(appIconPath);
        }

        // Mica 只在支持的系统上挂：Windows 10 上没有这层材质，留给系统默认背景。
        if (Microsoft.UI.Composition.SystemBackdrops.MicaController.IsSupported())
        {
            SystemBackdrop = new MicaBackdrop();
        }

        StartupProbe.Mark("backdrop");
    }

    /// <summary>系统绘制的最小化/最大化/关闭按钮与状态栏文字颜色：10 次同步 DWM 调用。</summary>
    private void ApplyStartupSystemColors()
    {
        ApplyThemeColors(Root.ActualTheme == ElementTheme.Dark);
        StartupProbe.Mark("system-colors");
    }

    /// <summary>工具栏提示、状态栏复制支持与语言按钮文案：只影响文字，不影响布局。</summary>
    private void ApplyStartupLocalizationAndCopySupport()
    {
        // 工具栏的提示文字含快捷键，放在代码里统一从资源取；导航项提示也在首帧后由代码设置。
        ToolTipService.SetToolTip(OpenButton, Strings.Get("Main_OpenToolTip"));
        ToolTipService.SetToolTip(SaveButton, Strings.Get("Main_SaveToolTip"));
        ToolTipService.SetToolTip(ScreenshotButton, Strings.Get("Main_ScreenshotToolTip"));
        ToolTipService.SetToolTip(UndoButton, Strings.Get("Main_UndoToolTip"));
        ToolTipService.SetToolTip(RedoButton, Strings.Get("Main_RedoToolTip"));

        // 状态栏的统计信息与文件路径是只读文本：支持点击/右键复制。
        CopySupport.Attach(StatusText);
        CopySupport.Attach(FilePathText);

        UpdateLanguageButton();
        ApplyNavigationToolTips();
    }

    /// <summary>
    /// 把不影响第一帧的启动工作排到窗口画出来之后（Loaded 之后的下一个合成帧）。
    /// 首帧已经画过时立即执行，队列不会滞留。
    /// </summary>
    private void DeferUntilFirstFrame(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (_firstFrameRendered)
        {
            action();
            return;
        }

        _deferredStartup.Enqueue(action);
        if (_deferredStartupScheduled)
        {
            return;
        }

        _deferredStartupScheduled = true;
        Root.Loaded += OnRootLoadedDeferredStartup;
    }

    private void OnRootLoadedDeferredStartup(object sender, RoutedEventArgs e)
    {
        Root.Loaded -= OnRootLoadedDeferredStartup;
        StartupProbe.Mark("window-loaded");
        CompositionTarget.Rendering += OnDeferredStartupFrame;
    }

    /// <summary>首个合成帧出现：首帧已经呈现，执行排队的启动工作。</summary>
    private void OnDeferredStartupFrame(object? sender, object e)
    {
        CompositionTarget.Rendering -= OnDeferredStartupFrame;
        _firstFrameRendered = true;
        StartupProbe.Mark("first-frame");

        if (_deferredStartup.Count == 0)
        {
            return;
        }

        // 先取空队列再执行：执行过程中再次调用 DeferUntilFirstFrame 会直接执行，不会滞留。
        Action[] pending = [.. _deferredStartup];
        _deferredStartup.Clear();
        foreach (Action action in pending)
        {
            action();
        }
    }

    /// <summary>
    /// 标签视图按需创建：启动时通常一个模型都没打开，构造 TabView 并解析它整套模板
    /// 纯属浪费首帧时间。第一个标签出现时才建出来，加到 ContentHost 里与 XAML 顺序一致。
    /// </summary>
    private TabView? _tabs;

    private TabView Tabs => _tabs ??= CreateTabs();

    private TabView CreateTabs()
    {
        var tabs = new TabView
        {
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            CloseButtonOverlayMode = TabViewCloseButtonOverlayMode.OnPointerOver,
            IsAddTabButtonVisible = true,
            TabWidthMode = TabViewWidthMode.SizeToContent,
        };

        tabs.AddTabButtonClick += OnAddTabClick;
        tabs.SelectionChanged += OnTabSelectionChanged;
        tabs.TabCloseRequested += OnTabCloseRequested;

        _tabs = tabs;
        ContentHost.Children.Add(tabs);
        return tabs;
    }

    private DocumentView? ActiveView => (_tabs?.SelectedItem as TabViewItem)?.Content as DocumentView;

    /// <summary>
    /// 自定义标题栏：只有左侧 <see cref="AppTitleBar"/> 是拖动区域，右上角的语言/主题按钮
    /// 位于独立列，双击按钮不会触发标题栏的最大化/还原。最小化/最大化/关闭仍由系统绘制，
    /// 右侧留出系统按钮占用的宽度，按钮因此紧贴最小化按钮左侧。
    /// </summary>
    private void ConfigureTitleBar()
    {
        ExtendsContentIntoTitleBar = true;
        StartupProbe.Mark("bar-extend");
        SetTitleBar(AppTitleBar);
        StartupProbe.Mark("bar-set");
        UpdateTitleBarPadding();
        StartupProbe.Mark("bar-padding");
        ApplyThemeMode(deferSystemColors: true);
        StartupProbe.Mark("bar-theme");

        // 系统主题变化（未手动切换时）跟随更新标题栏按钮与状态栏文字颜色。
        Root.ActualThemeChanged += (_, _) => ApplyThemeColors(Root.ActualTheme == ElementTheme.Dark);
        // 跨显示器移动导致 DPI 变化时，系统按钮宽度会变，重新留出空间。
        AppWindow.Changed += (_, args) =>
        {
            if (args.DidSizeChange)
            {
                UpdateTitleBarPadding();
            }
        };
        // 布局完成后 XamlRoot 才可用，此时才能换算 DPI。
        Root.Loaded += (_, _) => UpdateTitleBarPadding();
    }

    /// <summary>
    /// 按系统标题栏按钮的宽度设置标题栏右侧内边距。
    /// <c>RightInset</c> 是物理像素，XAML 的内边距用 DIP，需要按光栅化比例换算。
    /// </summary>
    private void UpdateTitleBarPadding()
    {
        double scale = Root.XamlRoot?.RasterizationScale ?? 1.0;
        if (!(scale > 0))
        {
            scale = 1.0;
        }

        double right = Math.Max(0, AppWindow.TitleBar.RightInset / scale);
        AppTitleBar.Padding = new Thickness(12, 0, 0, 0);
        TitleBarButtons.Margin = new Thickness(0, 0, right, 0);
    }

    /// <summary>语言按钮：在中文与英文之间切换，并立即刷新整个界面。</summary>
    private void OnLanguageToggleClick(object sender, RoutedEventArgs e)
    {
        string target = AppLanguage.Current == AppLanguage.Chinese
            ? AppLanguage.English
            : AppLanguage.Chinese;

        var settings = App.Settings with { Language = target };
        App.Settings = settings;
        ApplyLanguageChange(target);

        try
        {
            SettingsService.Save(settings);
        }
        catch (Exception ex)
        {
            ShowStatus(Strings.Format("Status_SaveSettingsFailed", ex.Message), 8000);
        }
    }

    /// <summary>应用新的界面语言并刷新外壳、信息面板与设置页，不重建窗口。</summary>
    private void ApplyLanguageChange(string setting)
    {
        AppLanguage.Apply(setting);
        RelocalizeShell();
    }

    /// <summary>语言切换后重新设置所有由代码或 XAML 生成的界面文案。</summary>
    private void RelocalizeShell()
    {
        Title = Strings.Get("App_ProductName");
        AppTitleText.Text = Strings.GetUid("App_Title");
        OpenText.Text = Strings.GetUid("Main_Open");
        SaveText.Text = Strings.GetUid("Main_Save");
        ScreenshotText.Text = Strings.GetUid("Main_Screenshot");
        UndoText.Text = Strings.GetUid("Main_Undo");
        RedoText.Text = Strings.GetUid("Main_Redo");
        DropPlaceholderText.Text = Strings.GetUid("Main_DropPlaceholder");

        ToolTipService.SetToolTip(OpenButton, Strings.Get("Main_OpenToolTip"));
        ToolTipService.SetToolTip(SaveButton, Strings.Get("Main_SaveToolTip"));
        ToolTipService.SetToolTip(ScreenshotButton, Strings.Get("Main_ScreenshotToolTip"));
        ToolTipService.SetToolTip(UndoButton, Strings.Get("Main_UndoToolTip"));
        ToolTipService.SetToolTip(RedoButton, Strings.Get("Main_RedoToolTip"));
        ApplyNavigationToolTips();

        NavViewHeader.Content = Strings.GetUid("Nav_View", "Content");
        NavCamerasItem.Content = Strings.GetUid("Nav_Cameras", "Content");
        NavSceneItem.Content = Strings.GetUid("Nav_Scene", "Content");
        NavModelDisplayItem.Content = Strings.GetUid("Nav_ModelDisplay", "Content");
        NavLightingItem.Content = Strings.GetUid("Nav_Lighting", "Content");
        NavModelHeader.Content = Strings.GetUid("Nav_Model", "Content");
        ModelDataSection.Content = Strings.GetUid("Nav_ModelData", "Content");
        NavSequencesItem.Content = Strings.GetUid("Nav_Sequences", "Content");
        NavBodyPartsItem.Content = Strings.GetUid("Nav_BodyParts", "Content");
        NavTexturesItem.Content = Strings.GetUid("Nav_Textures", "Content");
        NavStructureHeader.Content = Strings.GetUid("Nav_Structure", "Content");
        NavBonesItem.Content = Strings.GetUid("Nav_Bones", "Content");
        NavBoneControllersItem.Content = Strings.GetUid("Nav_BoneControllers", "Content");
        NavAttachmentsItem.Content = Strings.GetUid("Nav_Attachments", "Content");
        NavHitboxesItem.Content = Strings.GetUid("Nav_Hitboxes", "Content");
        NavOtherHeader.Content = Strings.GetUid("Nav_Other", "Content");
        NavTransformationItem.Content = Strings.GetUid("Nav_Transformation", "Content");
        NavSettingsItem.Content = Strings.GetUid("Nav_Settings", "Content");
        NavAboutItem.Content = Strings.GetUid("Nav_About", "Content");

        ApplyThemeMode();
        UpdateLanguageButton();

        if (_tabs is not null)
        {
            foreach (TabViewItem item in _tabs.TabItems.OfType<TabViewItem>())
            {
                if (item.Content is DocumentView view)
                {
                    view.Relocalize();
                }
            }
        }

        if (_settingsTab is { } settingsTab)
        {
            settingsTab.Header = Strings.Get("Main_Settings");
            if (settingsTab.Content is SettingsView settingsView)
            {
                settingsView.Relocalize(App.Settings);
            }
        }
    }

    /// <summary>刷新语言按钮的提示与辅助功能名称。</summary>
    private void UpdateLanguageButton()
    {
        bool chinese = AppLanguage.Current == AppLanguage.Chinese;
        string current = Strings.Get(chinese ? "Settings_Language_Chinese" : "Settings_Language_English");
        string target = Strings.Get(chinese ? "Settings_Language_English" : "Settings_Language_Chinese");
        string text = Strings.Format("Language_ButtonToolTip", current, target);
        ToolTipService.SetToolTip(LanguageButton, text);
        AutomationProperties.SetName(LanguageButton, text);
    }

    /// <summary>
    /// 导航项提示文字。原先由 XAML 反射绑定到自身 Content；AOT 下改为直接取同一份本地化文案，
    /// 同时保留首次绘制后再设置的启动顺序。
    /// </summary>
    private void ApplyNavigationToolTips()
    {
        ToolTipService.SetToolTip(NavCamerasItem, Strings.GetUid("Nav_Cameras", "Content"));
        ToolTipService.SetToolTip(NavSceneItem, Strings.GetUid("Nav_Scene", "Content"));
        ToolTipService.SetToolTip(NavModelDisplayItem, Strings.GetUid("Nav_ModelDisplay", "Content"));
        ToolTipService.SetToolTip(NavLightingItem, Strings.GetUid("Nav_Lighting", "Content"));
        ToolTipService.SetToolTip(ModelDataSection, Strings.GetUid("Nav_ModelData", "Content"));
        ToolTipService.SetToolTip(NavSequencesItem, Strings.GetUid("Nav_Sequences", "Content"));
        ToolTipService.SetToolTip(NavBodyPartsItem, Strings.GetUid("Nav_BodyParts", "Content"));
        ToolTipService.SetToolTip(NavTexturesItem, Strings.GetUid("Nav_Textures", "Content"));
        ToolTipService.SetToolTip(NavBonesItem, Strings.GetUid("Nav_Bones", "Content"));
        ToolTipService.SetToolTip(NavBoneControllersItem, Strings.GetUid("Nav_BoneControllers", "Content"));
        ToolTipService.SetToolTip(NavAttachmentsItem, Strings.GetUid("Nav_Attachments", "Content"));
        ToolTipService.SetToolTip(NavHitboxesItem, Strings.GetUid("Nav_Hitboxes", "Content"));
        ToolTipService.SetToolTip(NavTransformationItem, Strings.GetUid("Nav_Transformation", "Content"));
        ToolTipService.SetToolTip(NavSettingsItem, Strings.GetUid("Nav_Settings", "Content"));
        ToolTipService.SetToolTip(NavAboutItem, Strings.GetUid("Nav_About", "Content"));
    }

    /// <summary>深色模式按钮：按“跟随系统 → 浅色 → 深色”循环切换本窗口主题，并保存到 settings.json。</summary>
    private void OnThemeToggleClick(object sender, RoutedEventArgs e)
    {
        _themeMode = _themeMode switch
        {
            AppThemeMode.System => AppThemeMode.Light,
            AppThemeMode.Light => AppThemeMode.Dark,
            _ => AppThemeMode.System,
        };

        ApplyThemeMode();
        SaveThemeSetting();
    }

    /// <summary>把当前主题写回全局设置并保存；失败时在状态栏提示，内存中的设置仍然生效。</summary>
    private void SaveThemeSetting()
    {
        var settings = App.Settings with { Theme = AppTheme.ToSetting(_themeMode) };
        App.Settings = settings;

        try
        {
            SettingsService.Save(settings);
        }
        catch (Exception ex)
        {
            ShowStatus(Strings.Format("Status_SaveSettingsFailed", ex.Message), 8000);
        }

        // 设置标签页开着时，让下拉框跟上标题栏按钮的变化。
        if (_settingsTab?.Content is SettingsView view)
        {
            view.RefreshTheme(settings.Theme);
        }
    }

    /// <summary>把当前主题模式写入 <see cref="FrameworkElement.RequestedTheme"/> 并刷新图标、提示与颜色。</summary>
    private void ApplyThemeMode(bool deferSystemColors = false)
    {
        ElementTheme theme = _themeMode switch
        {
            AppThemeMode.Light => ElementTheme.Light,
            AppThemeMode.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };

        // 只在真正需要时写 RequestedTheme：赋值会让整棵界面树重新解析主题资源。
        // 跟随系统时值本来就是 Default，多写一次只是白花时间。
        if (Root.RequestedTheme != theme)
        {
            Root.RequestedTheme = theme;
        }
        StartupProbe.Mark("theme-set");

        // 图标表示当前模式：显示器=跟随系统，太阳=浅色，月亮=深色。
        ThemeIcon.Glyph = _themeMode switch
        {
            AppThemeMode.Light => "\uE706",
            AppThemeMode.Dark => "\uE708",
            _ => "\uE7F4",
        };

        string label = _themeMode switch
        {
            AppThemeMode.Light => Strings.Get("Theme_Light"),
            AppThemeMode.Dark => Strings.Get("Theme_Dark"),
            _ => Strings.Get("Theme_System"),
        };
        string next = _themeMode switch
        {
            AppThemeMode.Light => Strings.Get("Theme_Dark"),
            AppThemeMode.Dark => Strings.Get("Theme_System"),
            _ => Strings.Get("Theme_Light"),
        };
        string text = Strings.Format("Theme_ButtonToolTip", label, next);
        ToolTipService.SetToolTip(ThemeButton, text);
        AutomationProperties.SetName(ThemeButton, text);

        // 启动路径上系统绘制按钮的颜色推迟到首帧之后再铺（见 ApplyStartupChrome），
        // 那 10 次属性写入都要等一次 DWM 响应，放在这里会直接拖慢窗口出现。
        if (deferSystemColors)
        {
            return;
        }

        ApplyThemeColors(Root.ActualTheme == ElementTheme.Dark);
    }

    /// <summary>
    /// 窗口按钮由系统绘制，颜色不随 <see cref="FrameworkElement.RequestedTheme"/> 变化，需要显式设置；
    /// 状态栏文字在浅色下用黑色、深色下用白色，保证两种主题下都清晰。
    /// 图标由 <see cref="ApplyThemeMode"/> 按模式设置，这里不改。
    /// </summary>
    private void ApplyThemeColors(bool dark)
    {
        var foreground = dark ? Microsoft.UI.Colors.White : Microsoft.UI.Colors.Black;
        var muted = dark ? Windows.UI.Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF) : Windows.UI.Color.FromArgb(0x99, 0, 0, 0);

        var titleBar = AppWindow.TitleBar;
        titleBar.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
        titleBar.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
        titleBar.ButtonForegroundColor = foreground;
        titleBar.ButtonInactiveForegroundColor = muted;
        titleBar.ButtonHoverForegroundColor = foreground;
        titleBar.ButtonHoverBackgroundColor = dark
            ? Windows.UI.Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)
            : Windows.UI.Color.FromArgb(0x1F, 0, 0, 0);
        titleBar.ButtonPressedForegroundColor = foreground;
        titleBar.ButtonPressedBackgroundColor = dark
            ? Windows.UI.Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF)
            : Windows.UI.Color.FromArgb(0x10, 0, 0, 0);

        StatusText.Foreground = new SolidColorBrush(foreground);
        FilePathText.Foreground = new SolidColorBrush(foreground);
    }

    /// <summary>顶部栏显示当前活动标签的模型完整路径；无模型时清空。</summary>
    private void UpdateFilePath()
    {
        string path = ActiveView?.Tab?.SourcePath ?? string.Empty;
        FilePathText.Text = path;
        ToolTipService.SetToolTip(FilePathText, path);
    }

    /// <summary>在状态栏显示错误信息；供未处理异常的全局处理使用。</summary>
    public void ReportError(string message)
    {
        _statusCts?.Cancel();
        StatusText.Text = message;
    }

    /// <summary>在状态栏显示一条需要停留片刻的提示，供信息页（例如纹理导入导出）使用。</summary>
    public void ReportStatus(string message, int holdMilliseconds = 4000)
        => ShowStatus(message, holdMilliseconds);

    /// <summary>
    /// 加载模型并在新标签中打开；失败时在状态栏提示，不抛出。
    /// <paramref name="activate"/> 为 false 时只在后台建立标签，用于一次打开多个文件，
    /// 避免逐个切换造成画面闪烁；返回是否加载成功。
    /// </summary>
    private bool OpenModel(string path, bool activate = true)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            StartupProbe.Mark("model-load-start");
            var result = StudioModelLoader.Load(path);
            StartupProbe.Mark("model-load-end");
            var tab = new DocumentTab(path, result.Document, result.Diagnostics);
            var view = new DocumentView();
            StartupProbe.Mark("view-built");
            view.Load(tab);
            StartupProbe.Mark("view-loaded");
            view.ApplySettings(App.Settings);
            view.ApplyStartupBackground(SceneColor.FromHex(App.Settings.BackgroundColor));
            view.FilesDropped += OnViewFilesDropped;
            view.UndoChanged += OnViewUndoChanged;

            var item = new TabViewItem
            {
                Header = tab.Title,
                Content = view,
                IsClosable = true,
                // TabViewItem 默认垂直对齐为 Top，内容会按自身高度停在顶部，
                // 时间轴因此不贴底；必须显式拉伸。
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch,
            };

            Tabs.TabItems.Add(item);
            UpdateContentVisibility();
            ApplyInspectorPage();

            if (activate)
            {
                Tabs.SelectedItem = item;
                UpdateFilePath();
            }

            return true;
        }
        catch (Exception ex)
        {
            ShowStatus(Strings.Format("Status_OpenFailed", Path.GetFileName(path), ex.Message), 8000);
            return false;
        }
    }

    /// <summary>
    /// 另一个进程（资源管理器打开 .mdl）把模型路径转发过来：在已有窗口里新建标签页并激活窗口。
    /// 回调在监听线程上触发，这里切回界面线程。
    /// </summary>
    private void OnFilesFromShell(IReadOnlyList<string> files)
    {
        if (DispatcherQueue is not { } queue)
        {
            return;
        }

        queue.TryEnqueue(() => OpenFilesFromShell(files));
    }

    private void OpenFilesFromShell(IReadOnlyList<string> files)
    {
        bool firstLoaded = true;
        foreach (string path in files)
        {
            if (OpenModel(path, firstLoaded))
            {
                firstLoaded = false;
            }
        }

        BringToForeground();
    }

    /// <summary>把窗口从最小化恢复并提到最前；由转发的进程交出前台权限后调用。</summary>
    private void BringToForeground()
    {
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }

        Activate();
        SetForegroundWindow(WindowNative.GetWindowHandle(this));
    }

    /// <summary>显示一条需要停留片刻的状态提示；到时自动清空，避免底部留下常驻信息。</summary>
    private void ShowStatus(string message, int holdMilliseconds = 4000)
    {
        StatusText.Text = message;

        _statusCts?.Cancel();
        var cts = new CancellationTokenSource();
        _statusCts = cts;
        _ = ClearStatusLaterAsync(holdMilliseconds, cts.Token);
    }

    private async Task ClearStatusLaterAsync(int holdMilliseconds, CancellationToken token)
    {
        try
        {
            await Task.Delay(holdMilliseconds, token);
            if (!token.IsCancellationRequested)
            {
                StatusText.Text = string.Empty;
            }
        }
        catch (OperationCanceledException)
        {
            // 新提示已接管状态栏。
        }
    }

    private async Task OpenViaPickerAsync()
    {
        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add(".mdl");
        picker.SuggestedStartLocation = PickerLocationId.ComputerFolder;
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));

        var files = await picker.PickMultipleFilesAsync();
        bool firstLoaded = true;
        foreach (var file in files)
        {
            if (OpenModel(file.Path, firstLoaded))
            {
                firstLoaded = false;
            }
        }
    }

    /// <summary>
    /// 关闭标签页：有未保存修改时先确认（Save / Don't Save / Cancel）。
    /// 确认之前不切换标签、不释放视图，取消时选中项与撤销栈保持原样。
    /// </summary>
    private async Task CloseTabAsync(TabViewItem item)
    {
        if (item.Content is DocumentView { Tab: { } tab } && tab.IsModified)
        {
            if (!await ConfirmCloseTabAsync(tab))
            {
                return;
            }
        }

        CloseTabCore(item);
    }

    /// <summary>保存或放弃修改后才真正关闭；与窗口关闭共用 <see cref="TrySaveTab"/>。</summary>
    private async Task<bool> ConfirmCloseTabAsync(DocumentTab tab)
    {
        // 同一时刻只能显示一个 ContentDialog：已有提示时保持标签打开。
        if (_closePromptOpen)
        {
            return false;
        }

        _closePromptOpen = true;
        try
        {
            var dialog = new ContentDialog
            {
                XamlRoot = Root.XamlRoot,
                Title = Strings.Get("Dialog_UnsavedTitle"),
                Content = new TextBlock
                {
                    Text = Strings.Format("Dialog_UnsavedTabMessage", tab.Title),
                    TextWrapping = TextWrapping.Wrap,
                },
                PrimaryButtonText = Strings.Get("Dialog_Save"),
                SecondaryButtonText = Strings.Get("Dialog_DontSave"),
                CloseButtonText = Strings.Get("Dialog_Cancel"),
                DefaultButton = ContentDialogButton.Primary,
            };

            ContentDialogResult result;
            try
            {
                result = await dialog.ShowAsync();
            }
            catch (Exception ex)
            {
                // 例如另一个 ContentDialog 正在显示：保留标签，避免丢修改。
                ErrorLog.Write("CloseTabPrompt", ex);
                return false;
            }

            if (result == ContentDialogResult.None)
            {
                return false;
            }

            if (result == ContentDialogResult.Secondary)
            {
                return true;
            }

            if (!TrySaveTab(tab, out string message))
            {
                ShowStatus(message, holdMilliseconds: 8000);
                UpdateSaveButton();
                return false;
            }

            ShowStatus(message, holdMilliseconds: 4000);
            UpdateSaveButton();
            return true;
        }
        finally
        {
            _closePromptOpen = false;
        }
    }

    private void CloseTabCore(TabViewItem item)
    {
        if (ReferenceEquals(item, _settingsTab))
        {
            CloseSettingsTab();
            return;
        }

        // 先切换到相邻标签，再释放即将关闭的视图：交换链释放后会先显示一帧
        // 空白背景，若此时仍停留在该标签上就会闪烁。
        var tabs = Tabs.TabItems.OfType<TabViewItem>().ToList();
        if (ReferenceEquals(Tabs.SelectedItem, item) && tabs.Count > 1)
        {
            int index = tabs.IndexOf(item);
            Tabs.SelectedItem = index + 1 < tabs.Count ? tabs[index + 1] : tabs[index - 1];
        }
        else if (tabs.Count == 1)
        {
            // 关闭最后一个标签时先切到占位区，同样避免空白帧。
            DropPlaceholder.Visibility = Visibility.Visible;
            Tabs.Visibility = Visibility.Collapsed;
        }

        if (item.Content is DocumentView view)
        {
            view.FilesDropped -= OnViewFilesDropped;
            view.UndoChanged -= OnViewUndoChanged;
            view.Dispose();
        }

        Tabs.TabItems.Remove(item);
        UpdateContentVisibility();
        UpdateFilePath();
        UpdateUndoRedoButtons();
    }

    private void ApplyInspectorPage()
    {
        string? tag = (Sections.SelectedItem as NavigationViewItem)?.Tag as string;
        var page = Enum.TryParse(tag, ignoreCase: true, out InspectorPage parsed)
            ? parsed
            : InspectorPage.ModelData;

        foreach (var item in Tabs.TabItems.OfType<TabViewItem>())
        {
            if (item.Content is DocumentView view)
            {
                view.ShowInspector(page);
            }
        }
    }

    private void OnSectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
        => ApplyInspectorPage();

    private async void OnAddTabClick(TabView sender, object args) => await OpenViaPickerAsync();

    private async void OnTabCloseRequested(TabView sender, TabViewTabCloseRequestedEventArgs args)
        => await CloseTabAsync(args.Tab);

    private void OnTabSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateFilePath();
        UpdateUndoRedoButtons();
        UpdateSaveButton();
    }

    /// <summary>撤销栈变化后：已修改的标签在标题后加“*”，并刷新撤销/重做与保存按钮状态。</summary>
    private void OnViewUndoChanged(object? sender, EventArgs e)
    {
        if (sender is DocumentView { Tab: { } tab })
        {
            UpdateTabHeader(tab);
        }

        UpdateUndoRedoButtons();
        UpdateSaveButton();
    }

    /// <summary>按文档的修改标记刷新标签标题后的“*”。</summary>
    private void UpdateTabHeader(DocumentTab tab)
    {
        TabViewItem? item = Tabs.TabItems.OfType<TabViewItem>()
            .FirstOrDefault(candidate => candidate.Content is DocumentView view && ReferenceEquals(view.Tab, tab));
        if (item is not null)
        {
            item.Header = tab.IsModified ? $"{tab.Title} *" : tab.Title;
        }
    }

    private void UpdateUndoRedoButtons()
    {
        UndoStack? undo = ActiveView?.Tab?.Undo;
        UndoButton.IsEnabled = undo?.CanUndo == true;
        RedoButton.IsEnabled = undo?.CanRedo == true;
    }

    /// <summary>只有当前标签有未保存的修改时才能保存；切换标签、编辑与保存后都要刷新。</summary>
    private void UpdateSaveButton()
        => SaveButton.IsEnabled = ActiveView?.Tab?.IsModified == true;

    private void OnSaveClick(object sender, RoutedEventArgs e) => SaveActiveModel();

    private void OnSaveAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        SaveActiveModel();
    }

    /// <summary>
    /// 把当前标签的修改写回源文件。写的是固定长度字段，其余字节保持原样（见 <see cref="StudioModelWriter"/>）；
    /// 成功后清掉标题里的“*”，失败时把原因显示在状态栏，文件保持原状。
    /// </summary>
    private void SaveActiveModel()
    {
        if (ActiveView?.Tab is not { } tab)
        {
            ShowStatus(Strings.Get("Status_NoModelToSave"));
            return;
        }

        if (!tab.IsModified)
        {
            ShowStatus(Strings.Get("Status_NoChangesToSave"));
            return;
        }

        bool saved = TrySaveTab(tab, out string message);
        ShowStatus(message, holdMilliseconds: saved ? 4000 : 8000);
        UpdateSaveButton();
    }

    /// <summary>
    /// 保存一个标签的修改。成功时清掉标题里的“*”，失败时把原因写进 <paramref name="message"/>，
    /// 文件保持原状（<see cref="StudioModelWriter"/> 先校验后落盘）。
    /// </summary>
    private bool TrySaveTab(DocumentTab tab, out string message)
    {
        try
        {
            IReadOnlyList<string> written = StudioModelWriter.Save(tab.Document);
            message = written.Count == 0
                ? Strings.Get("Status_NothingToWrite")
                : Strings.Format("Status_SavedFiles", string.Join(", ", written.Select(Path.GetFileName)));
            UpdateTabHeader(tab);
            return true;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("SaveModel", ex);
            message = Strings.Format("Status_SaveFailed", Path.GetFileName(tab.SourcePath), ex.Message);
            return false;
        }
    }

    /// <summary>关闭窗口时若有未保存的修改，先取消关闭并弹提示；确认后才真正关闭。</summary>
    private void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_closeConfirmed)
        {
            return;
        }

        List<DocumentTab> modified = ModifiedTabs();
        if (modified.Count == 0)
        {
            return;
        }

        args.Cancel = true;
        _ = PromptCloseAsync(modified);
    }

    private List<DocumentTab> ModifiedTabs()
        => _tabs is null
            ? []
            : _tabs.TabItems.OfType<TabViewItem>()
            .Select(item => (item.Content as DocumentView)?.Tab)
            .OfType<DocumentTab>()
            .Where(tab => tab.IsModified)
            .ToList();

    /// <summary>提示框：Save All / Don't Save / Cancel。保存失败时留在窗口内，让用户先处理。</summary>
    private async Task PromptCloseAsync(List<DocumentTab> modified)
    {
        if (_closePromptOpen)
        {
            return;
        }

        _closePromptOpen = true;
        try
        {
            var content = new TextBlock
            {
                Text = BuildClosePrompt(modified),
                TextWrapping = TextWrapping.Wrap,
            };

            var dialog = new ContentDialog
            {
                XamlRoot = Root.XamlRoot,
                Title = Strings.Get("Dialog_UnsavedTitle"),
                Content = content,
                PrimaryButtonText = Strings.Get("Dialog_SaveAll"),
                SecondaryButtonText = Strings.Get("Dialog_DontSave"),
                CloseButtonText = Strings.Get("Dialog_Cancel"),
                DefaultButton = ContentDialogButton.Primary,
            };

            ContentDialogResult result;
            try
            {
                result = await dialog.ShowAsync();
            }
            catch (Exception ex)
            {
                // 例如另一个 ContentDialog 正在显示：保留窗口，不让关闭请求把未保存内容丢掉。
                ErrorLog.Write("ClosePrompt", ex);
                return;
            }

            if (result == ContentDialogResult.None)
            {
                return;
            }

            if (result == ContentDialogResult.Primary)
            {
                var failures = new List<string>();
                foreach (DocumentTab tab in modified)
                {
                    if (!TrySaveTab(tab, out string message))
                    {
                        failures.Add(message);
                    }
                }

                UpdateSaveButton();

                if (failures.Count > 0)
                {
                    ShowStatus(failures[0], holdMilliseconds: 8000);
                    return;
                }
            }

            CloseConfirmed();
        }
        finally
        {
            _closePromptOpen = false;
        }
    }

    private static string BuildClosePrompt(IReadOnlyList<DocumentTab> modified)
    {
        string header = modified.Count == 1
            ? Strings.Get("Dialog_UnsavedModelsHeader_One")
            : Strings.Format("Dialog_UnsavedModelsHeader_Many", modified.Count);
        string list = string.Join("\n", modified.Select(tab => $"• {tab.Title}"));
        return header + "\n" + list + "\n\n" + Strings.Get("Dialog_SaveBeforeClosing");
    }

    private void CloseConfirmed()
    {
        _closeConfirmed = true;
        Close();
    }

    private void OnUndoClick(object sender, RoutedEventArgs e) => ActiveView?.Tab?.Undo.Undo();

    private void OnRedoClick(object sender, RoutedEventArgs e) => ActiveView?.Tab?.Undo.Redo();

    private void OnUndoAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        ActiveView?.Tab?.Undo.Undo();
    }

    private void OnRedoAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        ActiveView?.Tab?.Undo.Redo();
    }

    private async void OnOpenClick(object sender, RoutedEventArgs e) => await OpenViaPickerAsync();

    private void OnScreenshotClick(object sender, RoutedEventArgs e) => TakeScreenshot();

    private void TakeScreenshot()
    {
        var view = ActiveView;
        if (view is null)
        {
            ShowStatus(Strings.Get("Status_NoModelScreenshot"));
            return;
        }

        try
        {
            ShowStatus(Strings.Format("Status_ScreenshotSaved", view.TakeScreenshot()));
        }
        catch (Exception ex)
        {
            ShowStatus(Strings.Format("Status_ScreenshotFailed", ex.Message), 8000);
        }
    }

    private void OnSettingsTapped(object sender, TappedRoutedEventArgs e)
        => ShowSettingsTab();

    /// <summary>设置标签页唯一：已存在时只切换到它。</summary>
    private void ShowSettingsTab()
    {
        if (_settingsTab is not null && Tabs.TabItems.Contains(_settingsTab))
        {
            Tabs.SelectedItem = _settingsTab;
            return;
        }

        var view = new SettingsView(App.Settings, ApplyAppSettings);
        view.CloseRequested += (_, _) => CloseSettingsTab();

        var item = new TabViewItem
        {
            Header = Strings.Get("Main_Settings"),
            Content = view,
            Tag = SettingsTabTag,
            IsClosable = true,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        };

        _settingsTab = item;
        Tabs.TabItems.Add(item);
        Tabs.SelectedItem = item;

        UpdateContentVisibility();
        UpdateFilePath();
    }

    private void CloseSettingsTab()
    {
        if (_settingsTab is null)
        {
            return;
        }

        var item = _settingsTab;
        _settingsTab = null;
        Tabs.TabItems.Remove(item);

        UpdateContentVisibility();
        UpdateFilePath();
    }

    /// <summary>保存并应用设置；保存失败返回 false，但内存中的设置仍然生效。</summary>
    private bool ApplyAppSettings(AppSettings settings)
    {
        App.Settings = settings;

        // 设置页选择的语言也立即生效；排到当前回调之后再重建页面，避免正在执行的页面被替换。
        bool languageChanged = !string.Equals(
            AppLanguage.Resolve(settings.Language),
            AppLanguage.Current,
            StringComparison.OrdinalIgnoreCase);

        // 主题来自设置页：先应用到窗口，再保存。
        var mode = AppTheme.Parse(settings.Theme);
        if (mode != _themeMode)
        {
            _themeMode = mode;
            ApplyThemeMode();
        }

        bool saved = true;
        try
        {
            SettingsService.Save(settings);
        }
        catch (Exception ex)
        {
            saved = false;
            ShowStatus(Strings.Format("Status_SaveSettingsFailed", ex.Message), 8000);
        }

        foreach (var item in Tabs.TabItems.OfType<TabViewItem>())
        {
            if (item.Content is DocumentView view)
            {
                view.ApplySettings(settings);
            }
        }

        if (saved)
        {
            ShowStatus(Strings.Format("Status_SettingsSaved", SettingsService.FilePath));
        }

        if (languageChanged)
        {
            DispatcherQueue.TryEnqueue(() => ApplyLanguageChange(settings.Language));
        }

        return saved;
    }

    private void OnAboutTapped(object sender, TappedRoutedEventArgs e)
        => _ = ShowAboutDialogAsync();

    private async Task ShowAboutDialogAsync()
    {
        // 作者与开源地址不翻译，直接写死在代码里。
        var content = new StackPanel { Spacing = 6 };
        content.Children.Add(new TextBlock
        {
            Text = Strings.Get("About_Description"),
            TextWrapping = TextWrapping.Wrap,
        });
        content.Children.Add(new TextBlock
        {
            Text = $"By {AboutAuthor}",
            Margin = new Thickness(0, 4, 0, 0),
        });
        content.Children.Add(new HyperlinkButton
        {
            Content = AboutSourceUrl,
            NavigateUri = new Uri(AboutSourceUrl),
            Padding = new Thickness(0),
        });

        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = Strings.Get("App_ProductName"),
            Content = content,
            CloseButtonText = Strings.Get("Common_Close"),
        };

        await dialog.ShowAsync();
    }

    private const string AboutAuthor = "G4Yd0N";

    private const string AboutSourceUrl = "https://gitee.com/g4ymc/half-life-model-viewer-next";

    private void OnOpenAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        _ = OpenViaPickerAsync();
    }

    private async void OnCloseTabAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (Tabs.SelectedItem is TabViewItem item)
        {
            await CloseTabAsync(item);
        }
    }

    private void OnPlayPauseAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        ActiveView?.PlayPause();
    }

    private void OnScreenshotAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        TakeScreenshot();
    }

    /// <summary>无标签时显示拖放占位控件，有标签时显示 TabView。</summary>
    private void UpdateContentVisibility()
    {
        bool empty = _tabs is null || _tabs.TabItems.Count == 0;
        DropPlaceholder.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;

        // 标签视图还没建出来时不用管它的可见性，空启动因此不必构造它。
        if (_tabs is not null)
        {
            _tabs.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    private void OnPlaceholderDragOver(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        // 使用 Windows 原生拖放提示（"+ Copy"），不自定义 Caption。
        // 标记已处理：拖放事件会向父级冒泡，侧边栏与占位区都绑定了同一处理器，
        // 不拦截会让一次拖放重复打开多个标签页。
        e.Handled = true;
        e.AcceptedOperation = DataPackageOperation.Copy;
    }

    private async void OnPlaceholderDrop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        e.Handled = true;
        var items = await e.DataView.GetStorageItemsAsync();
        bool firstLoaded = true;
        foreach (var file in items.OfType<StorageFile>())
        {
            if (string.Equals(file.FileType, ".mdl", StringComparison.OrdinalIgnoreCase)
                && OpenModel(file.Path, firstLoaded))
            {
                firstLoaded = false;
            }
        }
    }

    /// <summary>文档区拖入文件时，为每个路径新建标签页；只激活第一个。</summary>
    private void OnViewFilesDropped(object? sender, IReadOnlyList<string> paths)
    {
        bool firstLoaded = true;
        foreach (var path in paths)
        {
            if (OpenModel(path, firstLoaded))
            {
                firstLoaded = false;
            }
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}

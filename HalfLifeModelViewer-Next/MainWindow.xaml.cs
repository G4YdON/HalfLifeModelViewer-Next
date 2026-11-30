using System.Diagnostics;
using System.IO;
using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer_Next.Controls;
using HalfLifeModelViewer_Next.Models;
using HalfLifeModelViewer_Next.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using WinRT.Interop;

namespace HalfLifeModelViewer_Next;

/// <summary>
/// 主窗口外壳：菜单栏、命令栏、多标签视图、左侧面板切换与状态栏。
/// 每个标签的内容是一个 <see cref="DocumentView"/>，独立持有相机、序列、帧与渲染设置。
/// </summary>
public sealed partial class MainWindow : Window
{
    private const string SettingsTabTag = "settings";

    /// <summary>标题栏主题按钮的当前模式，与 settings.json 里的 Theme 同步。</summary>
    private AppThemeMode _themeMode = AppThemeMode.System;

    /// <summary>扩散动画进行中，忽略重复点击。</summary>
    private bool _themeAnimating;

    private TabViewItem? _settingsTab;

    public MainWindow()
    {
        InitializeComponent();
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1440, 900));

        _themeMode = AppTheme.Parse(App.Settings.Theme);
        ConfigureTitleBar();

        // 显式选中默认页，避免 NavigationView 在绑定前选中第一个可用项。
        Sections.SelectedItem = ModelDataSection;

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
        if (Tabs.TabItems.Count == 0)
        {
            StatusText.Text = "Open or drop a .mdl model to start.";
        }
    }

    private DocumentView? ActiveView => (Tabs.SelectedItem as TabViewItem)?.Content as DocumentView;

    /// <summary>
    /// 自定义标题栏：<see cref="AppTitleBar"/> 整行作为拖动区域，右上角的最小化/最大化/关闭
    /// 仍由系统绘制，尺寸与悬停效果与资源管理器一致。
    /// 右侧留出系统按钮占用的宽度，深色模式按钮因此紧贴最小化按钮左侧。
    /// </summary>
    private void ConfigureTitleBar()
    {
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        UpdateTitleBarPadding();
        ApplyThemeMode();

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

        double right = AppWindow.TitleBar.RightInset / scale;
        AppTitleBar.Padding = new Thickness(12, 0, Math.Max(0, right), 0);
    }

    /// <summary>
    /// 深色模式按钮：按“跟随系统 → 浅色 → 深色”循环切换本窗口主题，并保存到 settings.json。
    /// 切换时先从按钮中心扩散揭幕：截下旧画面盖在上面，再用逐渐变大的圆把旧画面裁掉，
    /// 效果与网页版 <c>clip-path: circle()</c> 的主题切换一致。
    /// </summary>
    private async void OnThemeToggleClick(object sender, RoutedEventArgs e)
    {
        if (_themeAnimating)
        {
            return;
        }

        // 截屏是异步的：先占住标志，避免这段时间里的重复点击再起一次。
        _themeAnimating = true;

        var next = _themeMode switch
        {
            AppThemeMode.System => AppThemeMode.Light,
            AppThemeMode.Light => AppThemeMode.Dark,
            _ => AppThemeMode.System,
        };

        // 先在旧主题上抓一帧，切换后再用它当遮罩层。
        Point center = GetThemeButtonCenter();
        double radius = MaxRevealRadius(center);
        ImageSource? snapshot = radius > 0 ? await CaptureWindowAsync() : null;

        _themeMode = next;
        ApplyThemeMode();
        SaveThemeSetting();

        if (snapshot is not null)
        {
            StartThemeReveal(snapshot, center, radius);
        }
        else
        {
            // 截屏失败（或窗口还没布局）时不做动画，直接切完主题。
            _themeAnimating = false;
        }
    }

    /// <summary>主题按钮中心在 <see cref="Root"/> 坐标系中的位置（DIP）。</summary>
    private Point GetThemeButtonCenter()
    {
        if (ThemeButton.ActualWidth <= 0 || ThemeButton.ActualHeight <= 0)
        {
            return default;
        }

        try
        {
            return ThemeButton.TransformToVisual(Root).TransformPoint(
                new Point(ThemeButton.ActualWidth / 2, ThemeButton.ActualHeight / 2));
        }
        catch (Exception)
        {
            return default;
        }
    }

    /// <summary>从 <paramref name="center"/> 到窗口最远一角的距离，圆要涨到这么大才能盖满。</summary>
    private double MaxRevealRadius(Point center)
    {
        double width = Root.ActualWidth;
        double height = Root.ActualHeight;
        if (width <= 0 || height <= 0)
        {
            return 0;
        }

        double dx = Math.Max(center.X, width - center.X);
        double dy = Math.Max(center.Y, height - center.Y);
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    /// <summary>
    /// 抓取当前窗口客户区。截屏要等窗口处理绘制消息，放到后台线程执行，避免卡住 UI 线程。
    /// 失败（例如显卡/合成模式不支持）时返回 <see langword="null"/>，调用方直接切换主题。
    /// </summary>
    private async Task<ImageSource?> CaptureWindowAsync()
    {
        byte[]? bytes;
        try
        {
            nint hwnd = WindowNative.GetWindowHandle(this);
            bytes = await Task.Run(() => WindowCapture.CaptureClientArea(hwnd));
        }
        catch (Exception)
        {
            return null;
        }

        if (bytes is null)
        {
            return null;
        }

        try
        {
            var stream = new InMemoryRandomAccessStream();
            var writer = new DataWriter(stream);
            writer.WriteBytes(bytes);
            await writer.StoreAsync();
            await writer.FlushAsync();
            writer.DetachStream();
            stream.Seek(0);

            var image = new BitmapImage();
            await image.SetSourceAsync(stream);
            return image;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// 把旧画面盖在整个窗口上，用“矩形减圆”的偶奇几何挖出圆洞；圆从按钮中心长大到盖满窗口后
    /// 移除遮罩。旧画面用 <see cref="ImageBrush"/> 填充 <see cref="Shapes.Path"/>，因为
    /// <see cref="UIElement.Clip"/> 只接受矩形几何。逐帧改几何比 Storyboard 可靠：
    /// 几何属性不是独立的动画目标。
    /// </summary>
    private void StartThemeReveal(ImageSource snapshot, Point center, double maxRadius)
    {
        var hole = new EllipseGeometry { Center = center, RadiusX = 0, RadiusY = 0 };
        var data = new GeometryGroup();
        data.FillRule = FillRule.EvenOdd;
        var frame = new RectangleGeometry();
        frame.Rect = new Rect(0, 0, Root.ActualWidth, Root.ActualHeight);
        data.Children.Add(frame);
        data.Children.Add(hole);

        var overlay = new Microsoft.UI.Xaml.Shapes.Path();
        overlay.Data = data;
        overlay.Fill = new ImageBrush { ImageSource = snapshot, Stretch = Stretch.Fill };
        overlay.Stretch = Stretch.None;
        overlay.IsHitTestVisible = false;
        // 固定元素尺寸为窗口大小：几何会随着圆长大而变大，如果让元素按几何自适应，
        // 画刷就会按变大的包围盒重新铺图，旧画面看起来被放大变形。
        overlay.Width = Root.ActualWidth;
        overlay.Height = Root.ActualHeight;
        overlay.HorizontalAlignment = HorizontalAlignment.Left;
        overlay.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetRowSpan(overlay, Math.Max(1, Root.RowDefinitions.Count));
        Root.Children.Add(overlay);

        var clock = Stopwatch.StartNew();
        const double durationMs = 460;

        void OnFrame(object? sender, object args)
        {
            double progress = Math.Min(1d, clock.Elapsed.TotalMilliseconds / durationMs);
            // 先快后慢，扩散到边缘时收得干净。
            double eased = 1d - Math.Pow(1d - progress, 3d);
            hole.RadiusX = maxRadius * eased;
            hole.RadiusY = maxRadius * eased;

            if (progress >= 1d)
            {
                CompositionTarget.Rendering -= OnFrame;
                Root.Children.Remove(overlay);
                _themeAnimating = false;
            }
        }

        CompositionTarget.Rendering += OnFrame;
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
            StatusText.Text = $"Failed to save settings: {ex.Message}";
        }

        // 设置标签页开着时，让下拉框跟上标题栏按钮的变化。
        if (_settingsTab?.Content is SettingsView view)
        {
            view.RefreshTheme(settings.Theme);
        }
    }

    /// <summary>把当前主题模式写入 <see cref="FrameworkElement.RequestedTheme"/> 并刷新图标、提示与颜色。</summary>
    private void ApplyThemeMode()
    {
        Root.RequestedTheme = _themeMode switch
        {
            AppThemeMode.Light => ElementTheme.Light,
            AppThemeMode.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };

        // 图标表示当前模式：显示器=跟随系统，太阳=浅色，月亮=深色。
        ThemeIcon.Glyph = _themeMode switch
        {
            AppThemeMode.Light => "\uE706",
            AppThemeMode.Dark => "\uE708",
            _ => "\uE7F4",
        };

        string label = _themeMode switch
        {
            AppThemeMode.Light => "Light",
            AppThemeMode.Dark => "Dark",
            _ => "Follow system",
        };
        string next = _themeMode switch
        {
            AppThemeMode.Light => "Dark",
            AppThemeMode.Dark => "Follow system",
            _ => "Light",
        };
        string text = $"Theme: {label} · click for {next}";
        ToolTipService.SetToolTip(ThemeButton, text);
        AutomationProperties.SetName(ThemeButton, text);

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
        => FilePathText.Text = ActiveView?.Tab?.SourcePath ?? string.Empty;

    /// <summary>在状态栏显示错误信息；供未处理异常的全局处理使用。</summary>
    public void ReportError(string message) => StatusText.Text = message;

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
            var result = StudioModelLoader.Load(path);
            var tab = new DocumentTab(path, result.Document, result.Diagnostics);
            var view = new DocumentView();
            view.Load(tab);
            view.ApplySettings(App.Settings);
            view.ApplyStartupBackground(SceneColor.FromHex(App.Settings.BackgroundColor));
            view.StatisticsUpdated += OnStatisticsUpdated;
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
                StatusText.Text = Describe(tab);
            }

            return true;
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Failed to open ({Path.GetFileName(path)}): {ex.Message}";
            return false;
        }
    }

    private static string Describe(DocumentTab tab)
    {
        var document = tab.Document;
        var text = $"{tab.Title} · {document.Bones.Count} bones · "
            + $"{document.Sequences.Count} sequences · {document.Textures.Count} textures";
        return tab.DiagnosticCount > 0 ? $"{text} · {tab.DiagnosticCount} diagnostics" : text;
    }

    private void OnStatisticsUpdated(object? sender, SceneStatistics statistics)
    {
        StatusText.Text = $"{statistics.SequenceName} · frame {statistics.Frame:F1}/"
            + $"{Math.Max(0, statistics.FrameCount - 1)} · {statistics.TriangleCount} triangles · "
            + $"Distance {statistics.CameraDistance:F0} · {statistics.FramesPerSecond:F0} FPS";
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

    private void CloseTab(TabViewItem item)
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
            view.StatisticsUpdated -= OnStatisticsUpdated;
            view.FilesDropped -= OnViewFilesDropped;
            view.UndoChanged -= OnViewUndoChanged;
            view.Dispose();
        }

        Tabs.TabItems.Remove(item);
        UpdateContentVisibility();
        UpdateFilePath();
        UpdateUndoRedoButtons();

        if (Tabs.TabItems.Count == 0)
        {
            StatusText.Text = "All tabs closed.";
        }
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

    private void OnTabCloseRequested(TabView sender, TabViewTabCloseRequestedEventArgs args)
        => CloseTab(args.Tab);

    private void OnTabSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateFilePath();
        if (ActiveView?.Tab is { } tab)
        {
            StatusText.Text = Describe(tab);
        }
        else if (Tabs.SelectedItem is TabViewItem { Tag: string tag } && tag == SettingsTabTag)
        {
            StatusText.Text = "Settings";
        }

        UpdateUndoRedoButtons();
    }

    /// <summary>撤销栈变化后：已修改的标签在标题后加“*”，并刷新撤销/重做按钮状态。</summary>
    private void OnViewUndoChanged(object? sender, EventArgs e)
    {
        if (Tabs.TabItems.OfType<TabViewItem>().FirstOrDefault(item => ReferenceEquals(item.Content, sender))
            is { } item
            && sender is DocumentView { Tab: { } tab })
        {
            item.Header = tab.IsModified ? $"{tab.Title} *" : tab.Title;
        }

        UpdateUndoRedoButtons();
    }

    private void UpdateUndoRedoButtons()
    {
        UndoStack? undo = ActiveView?.Tab?.Undo;
        UndoButton.IsEnabled = undo?.CanUndo == true;
        RedoButton.IsEnabled = undo?.CanRedo == true;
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
            StatusText.Text = "No model open, cannot take screenshot.";
            return;
        }

        try
        {
            StatusText.Text = $"Screenshot saved: {view.TakeScreenshot()}";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Screenshot failed: {ex.Message}";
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
            Header = "Settings",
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
        StatusText.Text = "Settings";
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
        if (Tabs.TabItems.Count == 0)
        {
            StatusText.Text = "All tabs closed.";
        }
    }

    /// <summary>保存并应用设置；保存失败返回 false，但内存中的设置仍然生效。</summary>
    private bool ApplyAppSettings(AppSettings settings)
    {
        App.Settings = settings;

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
            StatusText.Text = $"Failed to save settings: {ex.Message}";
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
            StatusText.Text = $"Settings saved to {SettingsService.FilePath}";
        }

        return saved;
    }

    private void OnAboutTapped(object sender, TappedRoutedEventArgs e)
        => _ = ShowAboutDialogAsync();

    private async Task ShowAboutDialogAsync()
    {
        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = "HalfLifeModelViewer-Next",
            Content = "GoldSrc StudioModel (IDST v10) viewer.\nRead-only tool: does not write back to .mdl files.",
            CloseButtonText = "Close",
        };

        await dialog.ShowAsync();
    }

    private void OnOpenAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        _ = OpenViaPickerAsync();
    }

    private void OnCloseTabAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (Tabs.SelectedItem is TabViewItem item)
        {
            CloseTab(item);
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
        bool empty = Tabs.TabItems.Count == 0;
        DropPlaceholder.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        Tabs.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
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
}

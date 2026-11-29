using System.IO;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer_Next.Controls;
using HalfLifeModelViewer_Next.Models;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace HalfLifeModelViewer_Next;

/// <summary>
/// 主窗口外壳：菜单栏、命令栏、多标签视图、左侧面板切换与状态栏。
/// 每个标签的内容是一个 <see cref="DocumentView"/>，独立持有相机、序列、帧与渲染设置。
/// </summary>
public sealed partial class MainWindow : Window
{
    private bool _isFullScreen;

    public MainWindow()
    {
        InitializeComponent();
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1440, 900));

        // LeftCompact 收起时 NavigationView 自身仍占 OpenPaneLength（176），图标条只占
        // CompactPaneLength（48），右侧留下空白。用负右边距抵消这段空白，使 Auto 列
        // 回缩到图标条宽度，同时不裁剪图标。
        Sections.RegisterPropertyChangedCallback(NavigationView.IsPaneOpenProperty, (_, _) =>
            Sections.Margin = Sections.IsPaneOpen
                ? new Thickness(0)
                : new Thickness(0, 0, -128, 0));

        // 显式选中默认页，避免 NavigationView 在绑定前选中第一个可用项。
        Sections.SelectedItem = ModelDataSection;

        foreach (var path in App.Options.Files)
        {
            OpenModel(path);
        }

        UpdateContentVisibility();
        if (Tabs.TabItems.Count == 0)
        {
            StatusText.Text = "打开或拖入 .mdl 模型开始。";
        }
    }

    private DocumentView? ActiveView => (Tabs.SelectedItem as TabViewItem)?.Content as DocumentView;

    /// <summary>加载模型并在新标签中打开；失败时在状态栏提示，不抛出。</summary>
    private void OpenModel(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            var result = StudioModelLoader.Load(path);
            var tab = new DocumentTab(path, result.Document, result.Diagnostics);

            var view = new DocumentView();
            view.Load(tab);
            view.StatisticsUpdated += OnStatisticsUpdated;
            view.FilesDropped += OnViewFilesDropped;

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
            Tabs.SelectedItem = item;
            UpdateContentVisibility();

            ApplyInspectorPage();
            StatusText.Text = Describe(tab);
        }
        catch (Exception ex)
        {
            StatusText.Text = $"打开失败（{Path.GetFileName(path)}）：{ex.Message}";
        }
    }

    private static string Describe(DocumentTab tab)
    {
        var document = tab.Document;
        var text = $"{tab.Title} · {document.Bones.Count} 骨骼 · "
            + $"{document.Sequences.Count} 序列 · {document.Textures.Count} 纹理";
        return tab.DiagnosticCount > 0 ? $"{text} · {tab.DiagnosticCount} 条诊断" : text;
    }

    private void OnStatisticsUpdated(object? sender, SceneStatistics statistics)
    {
        StatusText.Text = $"{statistics.SequenceName} · 帧 {statistics.Frame:F1}/"
            + $"{Math.Max(0, statistics.FrameCount - 1)} · {statistics.TriangleCount} 三角形 · "
            + $"距离 {statistics.CameraDistance:F0} · {statistics.FramesPerSecond:F0} FPS";
    }

    private async Task OpenViaPickerAsync()
    {
        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add(".mdl");
        picker.SuggestedStartLocation = PickerLocationId.ComputerFolder;
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));

        var files = await picker.PickMultipleFilesAsync();
        foreach (var file in files)
        {
            OpenModel(file.Path);
        }
    }

    private void CloseTab(TabViewItem item)
    {
        if (item.Content is DocumentView view)
        {
            view.StatisticsUpdated -= OnStatisticsUpdated;
            view.FilesDropped -= OnViewFilesDropped;
            view.Dispose();
        }

        Tabs.TabItems.Remove(item);
        UpdateContentVisibility();

        if (Tabs.TabItems.Count == 0)
        {
            StatusText.Text = "已关闭全部标签。";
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
        if (ActiveView?.Tab is { } tab)
        {
            StatusText.Text = Describe(tab);
        }
    }

    private async void OnOpenClick(object sender, RoutedEventArgs e) => await OpenViaPickerAsync();

    private void OnCloseTabClick(object sender, RoutedEventArgs e)
    {
        if (Tabs.SelectedItem is TabViewItem item)
        {
            CloseTab(item);
        }
    }

    private void OnExitClick(object sender, RoutedEventArgs e) => Close();

    private void OnScreenshotClick(object sender, RoutedEventArgs e) => TakeScreenshot();

    private void OnFullScreenClick(object sender, RoutedEventArgs e) => ToggleFullScreen();

    private void TakeScreenshot()
    {
        var view = ActiveView;
        if (view is null)
        {
            StatusText.Text = "没有打开的模型，无法截图。";
            return;
        }

        try
        {
            StatusText.Text = $"已保存截图：{view.TakeScreenshot()}";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"截图失败：{ex.Message}";
        }
    }

    private void ToggleFullScreen()
    {
        _isFullScreen = !_isFullScreen;
        AppWindow.SetPresenter(_isFullScreen ? AppWindowPresenterKind.FullScreen : AppWindowPresenterKind.Overlapped);
    }

    private void OnAboutTapped(object sender, TappedRoutedEventArgs e)
        => _ = ShowAboutDialogAsync();

    private async Task ShowAboutDialogAsync()
    {
        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = "HalfLifeModelViewer-Next",
            Content = "GoldSrc StudioModel（IDST v10）查看器。\n只读工具：不会写回 .mdl 文件。",
            CloseButtonText = "关闭",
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

    private void OnFullScreenAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        ToggleFullScreen();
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

        // 使用 Windows 原生拖放提示（"+ 复制"），不自定义 Caption。
        e.AcceptedOperation = DataPackageOperation.Copy;
    }

    private async void OnPlaceholderDrop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        var items = await e.DataView.GetStorageItemsAsync();
        foreach (var file in items.OfType<StorageFile>())
        {
            if (string.Equals(file.FileType, ".mdl", StringComparison.OrdinalIgnoreCase))
            {
                OpenModel(file.Path);
            }
        }
    }

    /// <summary>文档区拖入文件时，为每个路径新建标签页。</summary>
    private void OnViewFilesDropped(object? sender, IReadOnlyList<string> paths)
    {
        foreach (var path in paths)
        {
            OpenModel(path);
        }
    }
}

using System.IO;
using System.Numerics;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Rendering;
using HalfLifeModelViewer.GUI.Controls.Inspectors;
using HalfLifeModelViewer.GUI.Models;
using HalfLifeModelViewer.GUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace HalfLifeModelViewer.GUI.Controls;

/// <summary>
/// 一个标签页的内容：三维视图 + 侧边信息面板 + 底部时间轴。
/// 相机、序列、帧与渲染设置保存在本实例中，切换标签时自然保留。
/// </summary>
public sealed partial class DocumentView : UserControl
{
    private const double MinInspectorWidth = 220;
    private const double MaxInspectorWidth = 640;

    private readonly Dictionary<InspectorPage, IInspectorPage> _pages = new();
    private DocumentTab? _tab;
    private InspectorPage _page = InspectorPage.ModelData;
    private bool _updatingTimeline;
    private bool _viewModeSyncing;
    private bool _disposed;

    private double _splitterStartX;
    private double _splitterStartWidth;
    private bool _splitterDragging;

    public DocumentView()
    {
        InitializeComponent();

        OrbitSegment.Content = Strings.Get("Camera_Orbit");
        FreeSegment.Content = Strings.Get("Camera_Free");
        FirstPersonSegment.Content = Strings.Get("Camera_FirstPerson");
        FrameText.Text = Strings.Get("Timeline_BonePose");

        ToolTipService.SetToolTip(OrbitSegment, Strings.Get("Camera_OrbitToolTip"));
        ToolTipService.SetToolTip(FreeSegment, Strings.Get("Camera_FreeToolTip"));
        ToolTipService.SetToolTip(FirstPersonSegment, Strings.Get("Camera_FirstPersonToolTip"));
        ToolTipService.SetToolTip(PlayButton, Strings.Get("Timeline_PlayPauseToolTip"));
        ToolTipService.SetToolTip(PreviousButton, Strings.Get("Timeline_PreviousFrame"));
        ToolTipService.SetToolTip(NextButton, Strings.Get("Timeline_NextFrame"));
    }

    /// <summary>语言热切换后刷新时间轴与信息面板的文案；页面实例会按当前语言重建。</summary>
    public void Relocalize()
    {
        OrbitSegment.Content = Strings.Get("Camera_Orbit");
        FreeSegment.Content = Strings.Get("Camera_Free");
        FirstPersonSegment.Content = Strings.Get("Camera_FirstPerson");

        ToolTipService.SetToolTip(OrbitSegment, Strings.Get("Camera_OrbitToolTip"));
        ToolTipService.SetToolTip(FreeSegment, Strings.Get("Camera_FreeToolTip"));
        ToolTipService.SetToolTip(FirstPersonSegment, Strings.Get("Camera_FirstPersonToolTip"));
        ToolTipService.SetToolTip(PlayButton, Strings.Get("Timeline_PlayPauseToolTip"));
        ToolTipService.SetToolTip(PreviousButton, Strings.Get("Timeline_PreviousFrame"));
        ToolTipService.SetToolTip(NextButton, Strings.Get("Timeline_NextFrame"));

        int selectedSequence = SequenceCombo.SelectedIndex;
        _updatingTimeline = true;
        try
        {
            BuildSequenceList();
            SequenceCombo.SelectedIndex = Math.Clamp(selectedSequence, 0, Math.Max(0, SequenceCombo.Items.Count - 1));
        }
        finally
        {
            _updatingTimeline = false;
        }

        Scene.Relocalize();
        _pages.Clear();
        InspectorHost.Content = null;
        ShowInspector(_page);
        UpdateFrameDisplay();
    }

    /// <summary>统计信息刷新，供窗口状态栏显示。</summary>
    public event EventHandler<SceneStatistics>? StatisticsUpdated;

    /// <summary>拖入 .mdl 文件时回传路径，由窗口新建标签页打开。</summary>
    public event EventHandler<IReadOnlyList<string>>? FilesDropped;

    /// <summary>撤销栈变化（执行、撤销、重做）时触发，供窗口更新按钮与标签标题。</summary>
    public event EventHandler? UndoChanged;

    public DocumentTab? Tab => _tab;

    /// <summary>加载文档并建立时间轴与信息面板。</summary>
    public void Load(DocumentTab tab)
    {
        ArgumentNullException.ThrowIfNull(tab);

        _tab = tab;
        StartupProbe.Mark("view-load-start");
        Scene.LoadDocument(tab.Document);
        StartupProbe.Mark("view-scene");
        Scene.FrameChanged += OnSceneFrameChanged;
        Scene.SequenceChanged += OnSceneSequenceChanged;
        Scene.StatisticsUpdated += OnSceneStatistics;
        Scene.PickChanged += OnScenePickChanged;
        Scene.CameraKindChanged += OnSceneCameraKindChanged;
        tab.Document.Changed += OnDocumentChanged;
        tab.Undo.Changed += OnUndoChanged;

        BuildSequenceList();

        _updatingTimeline = true;
        SequenceCombo.SelectedIndex = 0;
        FrameSlider.Maximum = 0;
        _updatingTimeline = false;

        FrameSlider.IsEnabled = false;
        ShowInspector(_page);
        StartupProbe.Mark("view-inspector");
        UpdateFrameDisplay();
        UpdateViewModeButton();
        StartupProbe.Mark("view-load-end");
    }

    /// <summary>应用全局显示选项（抗锯齿、帧率上限、三维视图统计信息）到本标签的三维视图。</summary>
    public void ApplySettings(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Scene.ApplyDisplaySettings(settings.SampleCount, settings.FrameRateLimit, settings.ShowSceneStats);
    }

    /// <summary>
    /// 应用全局设置的启动背景色。只在新标签打开时调用：之后的背景色由 Scene 页按标签单独调整，
    /// 修改全局默认值不会覆盖已打开标签的选择。
    /// </summary>
    public void ApplyStartupBackground(Vector4 color)
        => Scene.Settings = Scene.Settings with { Background = color };

    /// <summary>切换侧边面板的页；页面实例按需创建并缓存。</summary>
    public void ShowInspector(InspectorPage page)
    {
        _page = page;

        if (!_pages.TryGetValue(page, out var inspector))
        {
            var control = InspectorPageFactory.Create(page);
            inspector = (IInspectorPage)control;
            if (_tab is not null)
            {
                inspector.Bind(_tab, Scene);
            }
            _pages[page] = inspector;
        }

        InspectorTitle.Text = InspectorPageInfo.GetTitle(page);
        InspectorHost.Content = inspector;

        // 结构条目各自保留单独选中：切换信息页不清空，三维视图里的高亮与各页的
        // 下拉框选择、Show All 状态都保持不变。关掉某一类的显示时才由 Model Display 页清除。

        // 离开 Textures 页时关掉贴图覆盖层；进入时由该页顶部的 Model / Texture 模式控件决定。
        if (page != InspectorPage.Textures)
        {
            Scene.TextureViewActive = false;
        }

        inspector.Refresh();
    }

    private void RefreshActivePage()
    {
        if (_pages.TryGetValue(_page, out var inspector))
        {
            inspector.Refresh();
        }
    }

    public void PlayPause()
    {
        if (_tab is null)
        {
            return;
        }

        Scene.IsPlaying = !Scene.IsPlaying;
        UpdatePlayGlyph();
    }

    /// <summary>按帧步进；正数向后，负数向前。</summary>
    public void StepFrames(int delta)
    {
        if (_tab is null || Scene.SequenceIndex < 0)
        {
            return;
        }

        Scene.IsPlaying = false;
        Scene.Frame += delta;
        UpdateFrameDisplay();
    }

    /// <summary>把当前画面保存为 BMP，返回保存路径。</summary>
    public string TakeScreenshot()
    {
        if (_tab is null)
        {
            throw new InvalidOperationException(Strings.Get("Error_NoModelOpen"));
        }

        var directory = Path.GetDirectoryName(_tab.SourcePath);
        if (string.IsNullOrEmpty(directory))
        {
            directory = Environment.CurrentDirectory;
        }

        var baseName = Path.GetFileNameWithoutExtension(_tab.SourcePath);
        var path = Path.Combine(directory, $"{baseName}_{DateTime.Now:yyyyMMdd_HHmmss}.bmp");
        Scene.SaveScreenshot(path);
        return path;
    }

    /// <summary>释放三维资源；标签关闭时调用。</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_tab is not null)
        {
            _tab.Document.Changed -= OnDocumentChanged;
            _tab.Undo.Changed -= OnUndoChanged;
        }

        Scene.FrameChanged -= OnSceneFrameChanged;
        Scene.SequenceChanged -= OnSceneSequenceChanged;
        Scene.StatisticsUpdated -= OnSceneStatistics;
        Scene.PickChanged -= OnScenePickChanged;
        Scene.CameraKindChanged -= OnSceneCameraKindChanged;
        Scene.ReleaseResources();
        _pages.Clear();
        InspectorHost.Content = null;
    }

    private void BuildSequenceList()
    {
        SequenceCombo.Items.Clear();
        SequenceCombo.Items.Add(new ComboBoxItem { Content = Strings.Get("Timeline_BonePose") });
        if (_tab is null)
        {
            return;
        }

        foreach (var sequence in _tab.Document.Sequences)
        {
            SequenceCombo.Items.Add(new ComboBoxItem { Content = sequence.Name });
        }
    }

    private void OnSequenceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingTimeline || _tab is null)
        {
            return;
        }

        Scene.SequenceIndex = SequenceCombo.SelectedIndex - 1;
    }

    /// <summary>序列变化后让时间轴跟随；不改变播放状态，切换后继续播放。</summary>
    private void OnSceneSequenceChanged(object? sender, EventArgs e)
    {
        _updatingTimeline = true;
        SequenceCombo.SelectedIndex = Scene.SequenceIndex + 1;
        FrameSlider.Maximum = Math.Max(0, Scene.SequenceFrameCount - 1);
        FrameSlider.IsEnabled = Scene.SequenceIndex >= 0;
        _updatingTimeline = false;

        UpdateFrameDisplay();
        // Sequences 页自己监听序列变化；整页重建会让滚动位置跳回顶部。
        if (_page != InspectorPage.Sequences)
        {
            RefreshActivePage();
        }
    }

    private void OnSceneFrameChanged(object? sender, EventArgs e) => UpdateFrameDisplay();

    private void OnSceneStatistics(object? sender, SceneStatistics statistics)
        => StatisticsUpdated?.Invoke(this, statistics);

    /// <summary>
    /// 三维视图点选后只刷新真正受影响的 Structure 页；点到空白处且本页没有选中项时
    /// 不重建页面，避免单击视图就反复播放侧边栏控件动画。
    /// </summary>
    private void OnScenePickChanged(object? sender, ScenePickChanges changes)
    {
        ScenePickChanges relevant = _page switch
        {
            InspectorPage.Bones => ScenePickChanges.Bone,
            InspectorPage.BoneControllers => ScenePickChanges.BoneController,
            InspectorPage.Attachments => ScenePickChanges.Attachment,
            InspectorPage.Hitboxes => ScenePickChanges.Hitbox,
            _ => ScenePickChanges.None,
        };

        if ((changes & relevant) != 0)
        {
            RefreshActivePage();
        }
    }

    /// <summary>编辑命令完成后：按影响范围刷新三维视图，再回填当前信息页。</summary>
    private void OnDocumentChanged(object? sender, ModelChangedEventArgs e)
    {
        Scene.RefreshDocument(e.Kind, e.AffectedTextures);

        // 序列改名或改帧率后，时间轴的序列列表与 FPS 显示要跟着变。
        if ((e.Kind & ModelChangeKind.Sequences) != 0)
        {
            RefreshSequenceNames();
            UpdateFrameDisplay();
        }

        RefreshActivePage();
    }

    /// <summary>按文档里的序列名重建时间轴下拉框，并保留当前选中项。</summary>
    private void RefreshSequenceNames()
    {
        if (_tab is null)
        {
            return;
        }

        _updatingTimeline = true;
        try
        {
            BuildSequenceList();
            SequenceCombo.SelectedIndex = Math.Clamp(Scene.SequenceIndex + 1, 0, Math.Max(0, SequenceCombo.Items.Count - 1));
        }
        finally
        {
            _updatingTimeline = false;
        }
    }

    private void OnUndoChanged(object? sender, EventArgs e)
        => UndoChanged?.Invoke(this, EventArgs.Empty);

    private void UpdateFrameDisplay()
    {
        _updatingTimeline = true;
        FrameSlider.Value = Scene.Frame;
        FrameText.Text = Scene.SequenceIndex < 0
            ? Strings.Get("Timeline_BonePose")
            : Strings.Format(
                "Timeline_Frame",
                Scene.Frame.ToString("F1"),
                Math.Max(0, Scene.SequenceFrameCount - 1),
                Scene.SequenceFps.ToString("F0"));
        _updatingTimeline = false;
        UpdatePlayGlyph();
    }

    private void UpdatePlayGlyph()
    {
        if (PlayButton.Content is FontIcon icon)
        {
            icon.Glyph = Scene.IsPlaying ? "\uE769" : "\uE768";
        }
    }

    private void OnPlayPauseClick(object sender, RoutedEventArgs e) => PlayPause();

    /// <summary>
    /// 分段视角控件的点击：直接把相机切到该段对应的类型（轨道 / 自由 / 第一人称）。
    /// ToggleButton 互斥由 <see cref="UpdateViewModeButton"/> 统一回填，因此这里只处理选中段，
    /// 再次点击已选中的段不会关闭该模式。
    /// </summary>
    private void OnViewModeSegmentClick(object sender, RoutedEventArgs e)
    {
        if (_viewModeSyncing || _tab is null || sender is not ToggleButton segment)
        {
            return;
        }

        if (segment.Tag is not string tag || !Enum.TryParse(tag, out CameraKind kind))
        {
            UpdateViewModeButton();
            return;
        }

        if (Scene.Camera.Kind != kind)
        {
            Scene.SetCameraKind(kind);

            // 从第一人称（固定在原点）回到轨道时位置仍在模型内部，画面会是空的；
            // 这里回到本模型的默认取景，切回轨道就能直接看到模型。
            if (kind == CameraKind.Orbit)
            {
                Scene.ResetCamera();
            }

            // Cameras 页按类型显示不同的行（Center / Position、Navigation 提示），需要重建。
            RefreshActivePage();
        }

        UpdateViewModeButton();
    }

    private void OnSceneCameraKindChanged(object? sender, EventArgs e) => UpdateViewModeButton();

    /// <summary>让分段控件只高亮当前相机类型；切换过程中屏蔽重入。</summary>
    private void UpdateViewModeButton()
    {
        if (_tab is null)
        {
            return;
        }

        CameraKind kind = Scene.Camera.Kind;
        _viewModeSyncing = true;
        try
        {
            OrbitSegment.IsChecked = kind == CameraKind.Orbit;
            FreeSegment.IsChecked = kind == CameraKind.Free;
            FirstPersonSegment.IsChecked = kind == CameraKind.FirstPerson;
        }
        finally
        {
            _viewModeSyncing = false;
        }
    }

    private void OnPreviousFrameClick(object sender, RoutedEventArgs e) => StepFrames(-1);

    private void OnNextFrameClick(object sender, RoutedEventArgs e) => StepFrames(1);

    private void OnFrameSliderChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_updatingTimeline || Scene is null)
        {
            return;
        }

        Scene.Frame = (float)e.NewValue;
        UpdateFrameDisplay();
    }

    private void OnSplitterPressed(object sender, PointerRoutedEventArgs e)
    {
        _splitterStartX = e.GetCurrentPoint(this).Position.X;
        _splitterStartWidth = InspectorColumn.ActualWidth;
        _splitterDragging = InspectorSplitter.CapturePointer(e.Pointer);
    }

    private void OnSplitterMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_splitterDragging)
        {
            return;
        }

        double x = e.GetCurrentPoint(this).Position.X;
        // 信息面板在左侧，向右拖动即加宽。
        double width = Math.Clamp(_splitterStartWidth + (x - _splitterStartX), MinInspectorWidth, MaxInspectorWidth);
        InspectorColumn.Width = new GridLength(width);
    }

    private void OnSplitterReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_splitterDragging)
        {
            return;
        }

        _splitterDragging = false;
        InspectorSplitter.ReleasePointerCapture(e.Pointer);
    }

    private void OnViewDragOver(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        // 原生 Windows 拖放提示（"+ Copy"）。
        // 标记已处理：信息面板、三维视图与外层 Grid 都绑定了同一处理器，
        // 不拦截会让一次拖放沿冒泡路径重复触发。
        e.Handled = true;
        e.AcceptedOperation = DataPackageOperation.Copy;
    }

    private async void OnViewDrop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        e.Handled = true;
        var items = await e.DataView.GetStorageItemsAsync();
        var paths = items.OfType<StorageFile>()
            .Where(f => string.Equals(f.FileType, ".mdl", StringComparison.OrdinalIgnoreCase))
            .Select(f => f.Path)
            .ToList();

        if (paths.Count > 0)
        {
            FilesDropped?.Invoke(this, paths);
        }
    }
}

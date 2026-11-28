using System.IO;
using HalfLifeModelViewer.Rendering;
using HalfLifeModelViewer_Next.Models;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace HalfLifeModelViewer_Next.Controls;

/// <summary>右侧信息面板当前显示的页。</summary>
public enum InspectorPage
{
    /// <summary>模型总体信息。</summary>
    ModelInfo,

    /// <summary>显示辅助开关。</summary>
    DisplayOptions,
}

/// <summary>
/// 一个标签页的内容：渲染控制条 + 三维视图 + 右侧信息面板 + 时间轴。
/// 相机、序列、帧与渲染设置保存在本实例中，切换标签时自然保留。
/// </summary>
public sealed partial class DocumentView : UserControl
{
    private const double MinInspectorWidth = 200;
    private const double MaxInspectorWidth = 640;

    private DocumentTab? _tab;
    private InspectorPage _page = InspectorPage.ModelInfo;
    private bool _updatingTimeline;
    private bool _disposed;

    private double _splitterStartX;
    private double _splitterStartWidth;
    private bool _splitterDragging;

    public DocumentView()
    {
        InitializeComponent();
    }

    /// <summary>统计信息刷新，供窗口状态栏显示。</summary>
    public event EventHandler<SceneStatistics>? StatisticsUpdated;

    public DocumentTab? Tab => _tab;

    /// <summary>加载文档并建立时间轴与信息面板。</summary>
    public void Load(DocumentTab tab)
    {
        ArgumentNullException.ThrowIfNull(tab);

        _tab = tab;
        Scene.LoadDocument(tab.Document);
        Scene.FrameChanged += OnSceneFrameChanged;
        Scene.StatisticsUpdated += OnSceneStatistics;

        BuildSequenceList();

        _updatingTimeline = true;
        SequenceCombo.SelectedIndex = 0;
        RenderModeCombo.SelectedIndex = 0;
        FrameSlider.Maximum = 0;
        _updatingTimeline = false;

        FrameSlider.IsEnabled = false;
        BuildInspector();
        UpdateFrameDisplay();
    }

    /// <summary>切换右侧信息面板的页。</summary>
    public void ShowInspector(InspectorPage page)
    {
        _page = page;
        BuildInspector();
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
            throw new InvalidOperationException("没有打开的模型。");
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
        Scene.FrameChanged -= OnSceneFrameChanged;
        Scene.StatisticsUpdated -= OnSceneStatistics;
        Scene.ReleaseResources();
    }

    private void BuildSequenceList()
    {
        SequenceCombo.Items.Clear();
        SequenceCombo.Items.Add(new ComboBoxItem { Content = "骨骼姿态" });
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

        int index = SequenceCombo.SelectedIndex - 1;
        Scene.IsPlaying = false;
        Scene.SequenceIndex = index;

        _updatingTimeline = true;
        FrameSlider.Maximum = Math.Max(0, Scene.SequenceFrameCount - 1);
        FrameSlider.IsEnabled = index >= 0;
        _updatingTimeline = false;

        UpdateFrameDisplay();
    }

    private void OnSceneFrameChanged(object? sender, EventArgs e) => UpdateFrameDisplay();

    private void OnSceneStatistics(object? sender, SceneStatistics statistics)
        => StatisticsUpdated?.Invoke(this, statistics);

    private void UpdateFrameDisplay()
    {
        _updatingTimeline = true;
        FrameSlider.Value = Scene.Frame;
        FrameText.Text = Scene.SequenceIndex < 0
            ? "骨骼姿态"
            : $"帧 {Scene.Frame:F1} / {Math.Max(0, Scene.SequenceFrameCount - 1)} · {Scene.SequenceFps:F0} FPS";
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

    private void OnPreviousFrameClick(object sender, RoutedEventArgs e) => StepFrames(-1);

    private void OnNextFrameClick(object sender, RoutedEventArgs e) => StepFrames(1);

    private void OnBackFiveClick(object sender, RoutedEventArgs e) => StepFrames(-5);

    private void OnForwardFiveClick(object sender, RoutedEventArgs e) => StepFrames(5);

    private void OnFrameSliderChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_updatingTimeline)
        {
            return;
        }

        Scene.Frame = (float)e.NewValue;
        UpdateFrameDisplay();
    }

    private void OnRenderModeChanged(object sender, SelectionChangedEventArgs e)
    {
        var mode = RenderModeCombo.SelectedIndex switch
        {
            1 => RenderMode.SmoothShaded,
            2 => RenderMode.FlatShaded,
            3 => RenderMode.Wireframe,
            _ => RenderMode.TextureShaded,
        };

        Scene.Settings = Scene.Settings with { Mode = mode };
    }

    private void OnCullBackfacesChanged(object sender, RoutedEventArgs e)
        => Scene.Settings = Scene.Settings with { CullBackfaces = CullBackfacesCheck.IsChecked == true };

    private void OnWireframeOverlayChanged(object sender, RoutedEventArgs e)
        => Scene.Settings = Scene.Settings with { WireframeOverlay = WireframeOverlayCheck.IsChecked == true };

    private void OnResetCameraClick(object sender, RoutedEventArgs e) => Scene.ResetCamera();

    private void BuildInspector()
    {
        InspectorContent.Children.Clear();
        if (_tab is null)
        {
            InspectorContent.Children.Add(new TextBlock { Text = "没有打开的模型。", Opacity = 0.7 });
            return;
        }

        if (_page == InspectorPage.ModelInfo)
        {
            BuildModelInfo();
        }
        else
        {
            BuildDisplayOptions();
        }
    }

    private void BuildModelInfo()
    {
        var tab = _tab!;
        var document = tab.Document;

        AddSectionHeader("文件");
        AddRow("名称", tab.Title);
        AddRow("路径", tab.SourcePath);
        AddRow("大小", FormatFileSize(tab.SourcePath));

        AddSectionHeader("结构");
        AddRow("ID / 版本", $"{document.Header.Id} / {document.Header.Version}");
        AddRow("骨骼", document.Bones.Count.ToString());
        AddRow("骨骼控制器", document.BoneControllers.Count.ToString());
        AddRow("碰撞盒", document.Hitboxes.Count.ToString());
        AddRow("序列", document.Sequences.Count.ToString());
        AddRow("纹理", document.Textures.Count.ToString());
        AddRow("皮肤族", document.SkinFamilies.Count.ToString());
        AddRow("身体部件", document.BodyParts.Count.ToString());
        AddRow("附件", document.Attachments.Count.ToString());

        AddSectionHeader("诊断");
        if (tab.Diagnostics.Count == 0)
        {
            AddRow("状态", "无");
        }
        else
        {
            foreach (var diagnostic in tab.Diagnostics)
            {
                AddRow(diagnostic.Severity.ToString(), diagnostic.Message);
            }
        }
    }

    private void BuildDisplayOptions()
    {
        AddSectionHeader("骨骼与附件");
        AddToggle("骨骼", Scene.Settings.ShowBones, value => Scene.Settings = Scene.Settings with { ShowBones = value });
        AddToggle("附件", Scene.Settings.ShowAttachments, value => Scene.Settings = Scene.Settings with { ShowAttachments = value });
        AddToggle("视点", Scene.Settings.ShowEyePosition, value => Scene.Settings = Scene.Settings with { ShowEyePosition = value });
        AddToggle("法线", Scene.Settings.ShowNormals, value => Scene.Settings = Scene.Settings with { ShowNormals = value });

        AddSectionHeader("包围与碰撞");
        AddToggle("碰撞盒", Scene.Settings.ShowHitboxes, value => Scene.Settings = Scene.Settings with { ShowHitboxes = value });
        AddToggle("包围盒", Scene.Settings.ShowBoundingBox, value => Scene.Settings = Scene.Settings with { ShowBoundingBox = value });
        AddToggle("裁剪盒", Scene.Settings.ShowClippingBox, value => Scene.Settings = Scene.Settings with { ShowClippingBox = value });
        AddToggle("玩家碰撞盒", Scene.Settings.ShowPlayerHitbox, value => Scene.Settings = Scene.Settings with { ShowPlayerHitbox = value });

        AddSectionHeader("场景");
        AddToggle("坐标轴", Scene.Settings.ShowAxes, value => Scene.Settings = Scene.Settings with { ShowAxes = value });
        AddToggle("地面", Scene.Settings.ShowGround, value => Scene.Settings = Scene.Settings with { ShowGround = value });
        AddToggle("投影阴影", Scene.Settings.ShowShadows, value => Scene.Settings = Scene.Settings with { ShowShadows = value });
        AddToggle("镜像 X", Scene.Settings.MirrorX, value => Scene.Settings = Scene.Settings with { MirrorX = value });

        AddSectionHeader("参考覆盖");
        AddToggle("准星", Scene.Settings.ShowCrosshair, value => Scene.Settings = Scene.Settings with { ShowCrosshair = value });
        AddToggle("参考线", Scene.Settings.ShowReferenceLines, value => Scene.Settings = Scene.Settings with { ShowReferenceLines = value });
        AddToggle("越界区域", Scene.Settings.ShowOutOfBounds, value => Scene.Settings = Scene.Settings with { ShowOutOfBounds = value });
    }

    private void AddSectionHeader(string text)
    {
        InspectorContent.Children.Add(new TextBlock
        {
            Text = text,
            Margin = new Thickness(0, 8, 0, 2),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
        });
    }

    private void AddRow(string label, string value)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var labelText = new TextBlock
        {
            Text = label,
            FontSize = 12,
            Opacity = 0.65,
            TextWrapping = TextWrapping.Wrap,
        };
        var valueText = new TextBlock
        {
            Text = value,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
        };

        Grid.SetColumn(valueText, 1);
        grid.Children.Add(labelText);
        grid.Children.Add(valueText);
        InspectorContent.Children.Add(grid);
    }

    private void AddToggle(string header, bool value, Action<bool> changed)
    {
        var toggle = new ToggleSwitch
        {
            Header = header,
            IsOn = value,
            MinWidth = 0,
            Margin = new Thickness(0, -2, 0, -2),
        };

        // 先设置初值再订阅，避免构建面板时触发设置写入。
        toggle.Toggled += (_, _) => changed(toggle.IsOn);
        InspectorContent.Children.Add(toggle);
    }

    private static string FormatFileSize(string path)
    {
        try
        {
            var bytes = new FileInfo(path).Length;
            return bytes >= 1024 * 1024
                ? $"{bytes / 1024.0 / 1024.0:F2} MB"
                : $"{bytes / 1024.0:F1} KB";
        }
        catch (Exception)
        {
            return "未知";
        }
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
        double width = Math.Clamp(_splitterStartWidth - (x - _splitterStartX), MinInspectorWidth, MaxInspectorWidth);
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
}

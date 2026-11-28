using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using HalfLifeModelViewer.Core.Animation;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Core.Textures;
using HalfLifeModelViewer.Rendering;
using HalfLifeModelViewer_Next.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace HalfLifeModelViewer_Next.Controls;

/// <summary>
/// 三维视图宿主：把一个 <see cref="SwapChainPanel"/> 绑定到渲染层，并驱动逐帧绘制。
/// 没有加载模型时显示 WP3 的冒烟场景。
/// </summary>
public sealed partial class SceneView : UserControl
{
    private const float OrbitSpeedRadiansPerPixel = 0.008f;
    private const float ZoomStep = 1.15f;

    private readonly Stopwatch _clock = new();

    private SwapChainTarget? _target;
    private SmokeSceneRenderer? _smokeRenderer;
    private SceneRenderer? _modelRenderer;
    private SceneHelperRenderer? _helpers;
    private StudioModelDocument? _document;
    private TextureImage? _backgroundImage;    private RenderSettings _settings = RenderSettings.CreateDefault();
    private CameraState _camera = CameraState.CreateDefault();

    private bool _isInitialized;
    private bool _initializeRequested;
    private bool _isRendering;
    private bool _isDragging;
    private double _lastPointerX;
    private double _lastPointerY;

    private TimeSpan _fpsWindowStart;
    private int _framesInWindow;
    private float _framesPerSecond;

    public SceneView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;

        Panel.SizeChanged += OnPanelSizeChanged;
        Panel.CompositionScaleChanged += OnCompositionScaleChanged;
        InputSurface.PointerPressed += OnPointerPressed;
        InputSurface.PointerMoved += OnPointerMoved;
        InputSurface.PointerReleased += OnPointerReleased;
        InputSurface.PointerCaptureLost += OnPointerCaptureLost;
        InputSurface.PointerWheelChanged += OnPointerWheelChanged;
    }

    /// <summary>多重采样数；改变后需重新加载视图。</summary>
    public int SampleCount { get; set; } = 4;

    /// <summary>
    /// 垂直同步。合成交换链由 XAML 合成器按刷新率节奏呈现，
    /// 该值只影响 Present 的同步间隔提示。
    /// </summary>
    public bool Vsync
    {
        get => _target?.Vsync ?? true;
        set
        {
            if (_target is not null)
            {
                _target.Vsync = value;
            }
        }
    }

    public bool ShowReferenceGeometry
    {
        get => _smokeRenderer?.ShowReferenceGeometry ?? true;
        set
        {
            if (_smokeRenderer is not null)
            {
                _smokeRenderer.ShowReferenceGeometry = value;
            }
        }
    }

    public bool ShowTestCube
    {
        get => _smokeRenderer?.ShowTestCube ?? true;
        set
        {
            if (_smokeRenderer is not null)
            {
                _smokeRenderer.ShowTestCube = value;
            }
        }
    }

    public bool Wireframe
    {
        get => _settings.Mode == RenderMode.Wireframe;
        set => Settings = _settings with { Mode = value ? RenderMode.Wireframe : RenderMode.TextureShaded };
    }

    /// <summary>模型渲染设置；未加载模型时只影响冒烟场景的线框开关。</summary>
    public RenderSettings Settings
    {
        get => _settings;
        set
        {
            _settings = value;
            if (_smokeRenderer is not null)
            {
                _smokeRenderer.Wireframe = value.Mode == RenderMode.Wireframe;
            }
        }
    }

    /// <summary>当前文档；未加载模型时为 <see langword="null"/>。</summary>
    public StudioModelDocument? Document => _document;

    /// <summary>当前相机状态，供控制条与状态栏读取。</summary>
    public CameraState Camera => _camera;

    /// <summary>加载模型文档；渲染资源在视图初始化后创建。</summary>
    public void LoadDocument(StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        _document = document;
        if (!_isInitialized)
        {
            return;
        }

        CreateSceneRenderer();
    }

    /// <summary>切换皮肤族。</summary>
    public void SetSkin(int skinIndex) => _modelRenderer?.SetSkin(skinIndex);

    /// <summary>切换身体部件的子模型。</summary>
    public void SetBodyPartSubModel(int bodyPartIndex, int subModelIndex)
    {
        _modelRenderer?.SetBodyPartSubModel(bodyPartIndex, subModelIndex);
        _helpers?.SetBodyPartSubModel(bodyPartIndex, subModelIndex);
    }

    /// <summary>辅助对象渲染器；未加载模型时为 <see langword="null"/>。</summary>
    public SceneHelperRenderer? Helpers => _helpers;

    /// <summary>设置背景图；渲染资源就绪后生效。</summary>
    public void SetBackgroundImage(TextureImage? image)
    {
        _backgroundImage = image;
        _helpers?.SetBackgroundImage(image);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_isInitialized || _initializeRequested)
        {
            return;
        }

        // SwapChainPanel 在布局完成前绑定交换链会阻塞 UI 线程，因此推迟到下一次消息循环。
        _initializeRequested = true;
        if (!DispatcherQueue.TryEnqueue(InitializeAndStart))
        {
            InitializeAndStart();
        }
    }

    private void InitializeAndStart()
    {
        _initializeRequested = false;
        if (_isInitialized)
        {
            return;
        }

        try
        {
            InitializeGraphics();
        }
        catch (Exception ex)
        {
            StatsText.Text = $"图形初始化失败：{ex.Message}";
            return;
        }

        _clock.Restart();
        _fpsWindowStart = _clock.Elapsed;
        _framesInWindow = 0;
        CompositionTarget.Rendering += OnRendering;
        _isRendering = true;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => Shutdown();

    private void InitializeGraphics()
    {
        var device = GraphicsService.Current.Device;

        var (pixelWidth, pixelHeight) = GetPixelSize();
        _target = SwapChainTarget.Create(device, pixelWidth, pixelHeight, SampleCount);
        BindToPanel(_target);
        _target.SetCompositionScale(Panel.CompositionScaleX, Panel.CompositionScaleY);
        CreateSceneRenderer();
        _isInitialized = true;
    }

    /// <summary>按是否加载文档选择模型渲染器或冒烟场景。</summary>
    private void CreateSceneRenderer()
    {
        var device = GraphicsService.Current.Device;

        _modelRenderer?.Dispose();
        _modelRenderer = null;
        _helpers?.Dispose();
        _helpers = null;
        _smokeRenderer?.Dispose();
        _smokeRenderer = null;

        if (_document is not null)
        {
            _modelRenderer = new SceneRenderer(device, _document);
            _helpers = new SceneHelperRenderer(device, _document);
            _helpers.SetBackgroundImage(_backgroundImage);
            ApplyRestPose();
            return;
        }

        _smokeRenderer = new SmokeSceneRenderer(device)
        {
            Wireframe = _settings.Mode == RenderMode.Wireframe,
        };
    }

    /// <summary>没有动画输入时显示骨骼静止姿态，避免顶点停在原点。</summary>
    private void ApplyRestPose()
    {
        if (_document is null || _modelRenderer is null)
        {
            return;
        }

        var matrices = new Matrix4x4[_document.Bones.Count];
        BoneAnimator.Evaluate(_document, new PoseInputs { SequenceIndex = -1 }, matrices);
        _modelRenderer.SetPose(matrices);
        _helpers?.SetPose(matrices);
    }

    private (int Width, int Height) GetPixelSize()
    {
        var scaleX = Panel.CompositionScaleX > 0f ? Panel.CompositionScaleX : 1f;
        var scaleY = Panel.CompositionScaleY > 0f ? Panel.CompositionScaleY : 1f;
        var width = (int)MathF.Round((float)Panel.ActualWidth * scaleX);
        var height = (int)MathF.Round((float)Panel.ActualHeight * scaleY);
        return (Math.Max(1, width), Math.Max(1, height));
    }

    private void OnPanelSizeChanged(object sender, SizeChangedEventArgs e) => ResizeTarget();

    private void OnCompositionScaleChanged(SwapChainPanel sender, object args)
    {
        if (_target is null)
        {
            return;
        }

        _target.SetCompositionScale(Panel.CompositionScaleX, Panel.CompositionScaleY);
        ResizeTarget();
    }

    private void BindToPanel(SwapChainTarget target)
    {
        var hr = GetPanelNative().SetSwapChain(target.NativeSwapChain);
        if (hr < 0)
        {
            throw new InvalidOperationException($"把交换链绑定到 SwapChainPanel 失败（HRESULT 0x{hr:X8}）。");
        }
    }

    /// <summary>
    /// 取面板的 ISwapChainPanelNative。经典 COM 互操作：先 QI，再交给运行时创建 RCW，
    /// 避免手工函数指针调用。
    /// </summary>
    private ISwapChainPanelNative GetPanelNative()
    {
        var iid = typeof(ISwapChainPanelNative).GUID;
        var unknown = ((WinRT.IWinRTObject)Panel).NativeObject.ThisPtr;
        var hr = Marshal.QueryInterface(unknown, ref iid, out var nativePointer);
        if (hr < 0)
        {
            throw new InvalidOperationException($"SwapChainPanel 不支持 ISwapChainPanelNative（HRESULT 0x{hr:X8}）。");
        }

        try
        {
            return (ISwapChainPanelNative)Marshal.GetObjectForIUnknown(nativePointer);
        }
        finally
        {
            Marshal.Release(nativePointer);
        }
    }

    private void ResizeTarget()
    {
        if (_target is null)
        {
            return;
        }

        var (width, height) = GetPixelSize();
        _target.Resize(width, height);
    }

    private void OnRendering(object? sender, object e)
    {
        if (!_isRendering || _target is null)
        {
            return;
        }

        // 最小化或标签隐藏时停止渲染，避免无意义的 GPU 开销。
        if (Visibility != Visibility.Visible || Panel.ActualWidth <= 0 || Panel.ActualHeight <= 0)
        {
            return;
        }

        try
        {
            bool presented;
            if (_modelRenderer is not null)
            {
                var background = _settings.Background;
                _target.Clear(new Vortice.Mathematics.Color4(
                    background.X,
                    background.Y,
                    background.Z,
                    background.W));
                _helpers?.DrawBackground(_target, _settings);
                _helpers?.DrawGround(_target, _settings, _camera);
                _modelRenderer.Draw(_target, _settings, _camera);
                _helpers?.DrawOverlays(_target, _settings, _camera);
                presented = _target.Present();
            }
            else
            {
                presented = _smokeRenderer?.Render(_target, _camera) ?? true;
            }

            if (!presented)
            {
                StopRendering("图形设备已失效，请重新打开视图。");
                return;
            }
        }
        catch (Exception ex)
        {
            StopRendering($"渲染失败：{ex.Message}");
            return;
        }

        UpdateStatistics();
    }

    private void UpdateStatistics()
    {
        _framesInWindow++;
        var elapsed = _clock.Elapsed - _fpsWindowStart;
        if (elapsed < TimeSpan.FromMilliseconds(500))
        {
            return;
        }

        _framesPerSecond = (float)(_framesInWindow / elapsed.TotalSeconds);
        _framesInWindow = 0;
        _fpsWindowStart = _clock.Elapsed;

        var size = _target is null ? "—" : $"{_target.PixelWidth}×{_target.PixelHeight} MSAA {_target.SampleCount}x";
        var model = _modelRenderer is null ? string.Empty : $" · {_modelRenderer.TriangleCount} 三角形";
        StatsText.Text = $"{_framesPerSecond:F0} FPS · {size}{model}";
    }

    private void StopRendering(string message)
    {
        _isRendering = false;
        CompositionTarget.Rendering -= OnRendering;
        StatsText.Text = message;
    }

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(Panel);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        _isDragging = InputSurface.CapturePointer(e.Pointer);
        _lastPointerX = point.Position.X;
        _lastPointerY = point.Position.Y;
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_isDragging)
        {
            return;
        }

        var point = e.GetCurrentPoint(Panel);
        var deltaX = point.Position.X - _lastPointerX;
        var deltaY = point.Position.Y - _lastPointerY;
        _lastPointerX = point.Position.X;
        _lastPointerY = point.Position.Y;

        _camera = _camera.Orbit(
            (float)-deltaX * OrbitSpeedRadiansPerPixel,
            (float)deltaY * OrbitSpeedRadiansPerPixel);
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_isDragging)
        {
            return;
        }

        _isDragging = false;
        InputSurface.ReleasePointerCapture(e.Pointer);
    }

    private void OnPointerCaptureLost(object sender, PointerRoutedEventArgs e) => _isDragging = false;

    private void OnPointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        var delta = e.GetCurrentPoint(Panel).Properties.MouseWheelDelta;
        if (delta == 0)
        {
            return;
        }

        _camera = _camera.Zoom(delta > 0 ? ZoomStep : 1f / ZoomStep);
    }

    private void Shutdown()
    {
        _isRendering = false;
        CompositionTarget.Rendering -= OnRendering;
        _clock.Stop();

        // 解绑后 SwapChainPanel 才会释放对交换链与设备的引用。
        if (_target is not null)
        {
            try
            {
                GetPanelNative().SetSwapChain(0);
            }
            catch (Exception)
            {
                // 关闭阶段解绑失败不影响后续释放。
            }
        }

        _modelRenderer?.Dispose();
        _modelRenderer = null;

        _helpers?.Dispose();
        _helpers = null;

        _smokeRenderer?.Dispose();
        _smokeRenderer = null;

        _target?.Dispose();
        _target = null;

        _isInitialized = false;
    }
}

/// <summary>
/// SwapChainPanel 的原生绑定接口。WinUI 3 没有把它投影成 WinRT 类型，
/// 只能按经典 COM 接口查询。
/// </summary>
[ComImport]
[Guid("63aad0b8-7c24-40ff-85a8-640d944cc325")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ISwapChainPanelNative
{
    [PreserveSig]
    int SetSwapChain(nint swapChain);
}

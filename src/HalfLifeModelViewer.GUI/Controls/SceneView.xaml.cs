using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using HalfLifeModelViewer.Core.Animation;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Core.Textures;
using HalfLifeModelViewer.Rendering;
using HalfLifeModelViewer.GUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace HalfLifeModelViewer.GUI.Controls;

/// <summary>一次鼠标点选改变了哪些条目的选中状态；信息页只在自己关心的条目变化时刷新。</summary>
[Flags]
public enum ScenePickChanges
{
    /// <summary>选中状态没有变化。</summary>
    None = 0,

    /// <summary>骨骼的选中状态变了。</summary>
    Bone = 1,

    /// <summary>骨骼控制器的选中状态变了。</summary>
    BoneController = 2,

    /// <summary>附件的选中状态变了。</summary>
    Attachment = 4,

    /// <summary>碰撞盒的选中状态变了。</summary>
    Hitbox = 8,
}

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
    private TextureImage? _backgroundImage;
    private RenderSettings _settings = RenderSettings.CreateDefault();
    private int _topColor;
    private int _bottomColor;
    private CameraState _camera = CameraState.CreateDefault();
    private CameraState _defaultCamera = CameraState.CreateDefault();

    private Matrix4x4[] _boneMatrices = Array.Empty<Matrix4x4>();
    private int _sequenceIndex = -1;
    private int _skinIndex;
    private float _frame;
    private bool _isPlaying;
    private int _appliedSequence = int.MinValue;
    private float _appliedFrame = float.NaN;
    private int _lastReportedFrame = -1;
    private bool _showSceneStats = true;

    /// <summary>运行时控制器输入（0–255），只影响姿态、不写回模型；null 表示中性值。</summary>
    private readonly byte?[] _controllerInputs = new byte?[4];

    /// <summary>用户在 Bone Controllers 页设置的控制器值（Start–End 区间内的实际值）。</summary>
    private readonly float[] _controllerValues = new float[4];

    /// <summary>嘴部控制器值 0–64。</summary>
    private byte _mouthValue;

    private bool _isInitialized;
    private bool _initializeRequested;
    private bool _isRendering;
    private bool _isDragging;
    private bool _isPanning;
    private double _lastPointerX;
    private double _lastPointerY;
    private double _pressPointerX;
    private double _pressPointerY;
    private bool _pressWasLeftButton;
    private bool _pressMoved;

    private TimeSpan _fpsWindowStart;
    private TimeSpan _lastFrameTime;
    private int _framesInWindow;
    private float _framesPerSecond;
    private int _sampleCount = 4;
    private readonly FrameRateLimiter _limiter = new();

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

    /// <summary>语言热切换后刷新三维视图里的静态占位文案。</summary>
    public void Relocalize()
    {
        StatsText.Text = Strings.GetUid("Scene_Preparing");
    }

    /// <summary>
    /// 应用全局显示选项。抗锯齿变化会重建交换链；帧率上限在渲染循环中限制绘制频率。
    /// 视图尚未初始化时只记录数值，初始化时使用。
    /// </summary>
    public void ApplyDisplaySettings(int sampleCount, int frameRateLimit, bool showSceneStats)
    {
        int sanitizedSampleCount = sampleCount is 2 or 4 or 8 ? sampleCount : 1;
        bool recreate = sanitizedSampleCount != _sampleCount;

        _sampleCount = sanitizedSampleCount;
        _limiter.FrameRateLimit = Math.Max(0, frameRateLimit);
        _limiter.Reset(_clock.Elapsed);
        _showSceneStats = showSceneStats;
        UpdateSceneStatsVisibility();

        if (recreate && _isInitialized)
        {
            RecreateSwapChain();
        }
    }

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

    /// <summary>
    /// 是否允许在三维视图中用鼠标点选骨骼；默认关闭。四类开关互相独立，
    /// 只有打开的类型才会被射线命中，关闭的类型不会挡住其它条目。
    /// </summary>
    public bool CanPickBones { get; set; }

    /// <summary>是否允许在三维视图中用鼠标点选骨骼控制器；默认关闭。</summary>
    public bool CanPickBoneControllers { get; set; }

    /// <summary>是否允许在三维视图中用鼠标点选附件；默认关闭。</summary>
    public bool CanPickAttachments { get; set; }

    /// <summary>是否允许在三维视图中用鼠标点选碰撞盒；默认关闭。</summary>
    public bool CanPickHitboxes { get; set; }

    /// <summary>把四类开关合成点选过滤器；全关时不做拾取。</summary>
    private ScenePickKinds PickKinds
        => (CanPickBones ? ScenePickKinds.Bone : ScenePickKinds.None)
            | (CanPickBoneControllers ? ScenePickKinds.BoneController : ScenePickKinds.None)
            | (CanPickAttachments ? ScenePickKinds.Attachment : ScenePickKinds.None)
            | (CanPickHitboxes ? ScenePickKinds.Hitbox : ScenePickKinds.None);

    /// <summary>覆盖在三维视图上的贴图视图；倍率与 UV 选项由它自己保存。</summary>
    internal TextureView TextureView => TextureLayer;

    /// <summary>
    /// 贴图视图模式：Textures 页打开时为 true。三维视图只画背景，不画模型、地面与辅助对象。
    /// </summary>
    public bool TextureViewActive
    {
        get => _textureViewActive;
        set
        {
            if (_textureViewActive == value)
            {
                return;
            }

            _textureViewActive = value;
            TextureLayer.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            if (!value)
            {
                TextureLayer.Clear();
            }
        }
    }

    private bool _textureViewActive;

    /// <summary>当前相机状态，供控制条与状态栏读取。</summary>
    public CameraState Camera => _camera;

    /// <summary>整数帧号变化时触发，供时间轴跟随。</summary>
    public event EventHandler? FrameChanged;

    /// <summary>当前序列变化时触发，供各处序列列表保持同步。</summary>
    public event EventHandler? SequenceChanged;

    /// <summary>
    /// 三维点选改变了某些条目的选中状态时触发，参数说明变的是哪几类；
    /// 选中状态本身写在 <see cref="Settings"/> 里，信息页按需刷新时读取。
    /// 点到空白处且原本就没有选中项时不会触发，避免无意义地重建信息页控件。
    /// </summary>
    public event EventHandler<ScenePickChanges>? PickChanged;

    /// <summary>统计信息刷新时触发，约每秒两次。</summary>
    public event EventHandler<SceneStatistics>? StatisticsUpdated;

    /// <summary>相机类型（轨道 / 自由 / 第一人称）变化时触发，供控制条同步视角按钮的显示。</summary>
    public event EventHandler? CameraKindChanged;

    /// <summary>当前序列序号；-1 表示骨骼静止姿态。</summary>
    public int SequenceIndex
    {
        get => _sequenceIndex;
        set
        {
            int index = _document is null ? -1 : Math.Clamp(value, -1, _document.Sequences.Count - 1);
            if (_sequenceIndex == index)
            {
                return;
            }

            _sequenceIndex = index;
            _frame = 0f;
            ApplyPose(force: true);
            _lastReportedFrame = (int)_frame;
            SequenceChanged?.Invoke(this, EventArgs.Empty);
            FrameChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>当前帧号；小数部分参与插值。</summary>
    public float Frame
    {
        get => _frame;
        set
        {
            float frame = ClampFrame(value);
            if (MathF.Abs(_frame - frame) < 1e-5f)
            {
                return;
            }

            _frame = frame;
            ApplyPose(force: true);
            _lastReportedFrame = (int)_frame;
            FrameChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>是否正在播放当前序列；没有序列时开启播放会切到第一个序列。</summary>
    public bool IsPlaying
    {
        get => _isPlaying;
        set
        {
            if (value && _document is { Sequences.Count: > 0 } && _sequenceIndex < 0)
            {
                SequenceIndex = 0;
            }

            _isPlaying = value;
        }
    }

    /// <summary>播放倍率，1 为序列原始帧率。</summary>
    public float PlaybackSpeed { get; set; } = 1f;

    /// <summary>当前序列的帧率；没有序列时为 0。</summary>
    public float SequenceFps
    {
        get
        {
            if (_document is null || _sequenceIndex < 0 || _sequenceIndex >= _document.Sequences.Count)
            {
                return 0f;
            }

            float fps = _document.Sequences[_sequenceIndex].Fps;
            return fps > 0f ? fps : 30f;
        }
    }

    /// <summary>当前序列的帧数；没有序列时为 0。</summary>
    public int SequenceFrameCount
    {
        get
        {
            if (_document is null || _sequenceIndex < 0 || _sequenceIndex >= _document.Sequences.Count)
            {
                return 0;
            }

            return Math.Max(1, _document.Sequences[_sequenceIndex].FrameCount);
        }
    }

    /// <summary>加载模型文档；渲染资源在视图初始化后创建。</summary>
    public void LoadDocument(StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        _document = document;
        FrameCameraOnDocument(document);

        _boneMatrices = new Matrix4x4[Math.Max(1, document.Bones.Count)];
        _sequenceIndex = -1;
        _skinIndex = 0;
        _frame = 0f;
        _isPlaying = false;
        _appliedSequence = int.MinValue;
        _appliedFrame = float.NaN;

        if (!_isInitialized)
        {
            return;
        }

        CreateSceneRenderer();
    }

    /// <summary>
    /// 编辑命令改变模型后，按影响范围刷新渲染资源。纹理变化时像素（遮罩透明）与批次分类
    /// （铬面、加法、遮罩）都会变，所以先重传纹理再重建批次。皮肤与身体部件选择不受影响。
    /// </summary>
    public void RefreshDocument(ModelChangeKind kind, IReadOnlyCollection<int>? affectedTextures = null)
    {
        if (!_isInitialized || _modelRenderer is null)
        {
            return;
        }

        if ((kind & ModelChangeKind.Textures) != 0)
        {
            // 只改一张纹理时只重传那一张；未指明范围（例如调色板级变化）才全量重传。
            if (affectedTextures is null)
            {
                _modelRenderer.ReloadTextures();
            }
            else
            {
                _modelRenderer.ReloadTextures(affectedTextures);
            }
        }

        if ((kind & (ModelChangeKind.Geometry | ModelChangeKind.Textures)) != 0)
        {
            _modelRenderer.RebuildGeometry();
        }

        // 控制器的 Start/End/Index、骨骼轴的连接，以及骨骼的静止值/缩放都会改变姿态计算。
        if ((kind & (ModelChangeKind.BoneControllers | ModelChangeKind.Bones)) != 0)
        {
            ApplyPose(force: true);
        }
    }

    /// <summary>按玩家颜色重映射模型纹理，实时预览多人游戏中的上下颜色；只影响本标签的视图。</summary>
    public void SetColormap(int topColor, int bottomColor)
    {
        _topColor = topColor;
        _bottomColor = bottomColor;
        _modelRenderer?.SetColormap(topColor, bottomColor);
    }

    /// <summary>当前玩家颜色，供信息页回填。</summary>
    public (int TopColor, int BottomColor) Colormap => (_topColor, _bottomColor);

    /// <summary>把相机恢复到默认轨道视角。</summary>
    public void ResetCamera() => ApplyCamera(_defaultCamera);

    /// <summary>直接写入相机状态；供信息页回填预设或测试使用。</summary>
    public void SetCamera(CameraState camera) => ApplyCamera(camera);

    /// <summary>
    /// 切换相机类型：轨道 / 自由 / 第一人称。轨道与自由之间保持当前位置与视线方向；
    /// 第一人称固定到原点、面朝 +X。切换后重算一次模型偏移：第一人称不按序列包围盒
    /// 把脚底抬回地面，V 模型才能按自身原点显示在视点前方。
    /// </summary>
    public void SetCameraKind(CameraKind kind)
    {
        CameraKind previous = _camera.Kind;
        _camera = _camera.SetKind(kind);
        ApplyPose(force: true);
        if (_camera.Kind != previous)
        {
            CameraKindChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>写入相机状态，类型真的变了才通知控制条，避免重复刷新视角按钮。</summary>
    private void ApplyCamera(CameraState camera)
    {
        CameraKind previous = _camera.Kind;
        _camera = camera;
        if (_camera.Kind != previous)
        {
            CameraKindChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>切换透视 / 正交投影。</summary>
    public void SetProjection(ProjectionKind projection)
        => _camera = _camera with { Projection = projection };

    /// <summary>设置垂直视场角（度），超出范围时截断到 10–150 度。</summary>
    public void SetFieldOfViewDegrees(double degrees)
        => _camera = _camera with
        {
            FieldOfView = CameraState.ClampFieldOfView((float)(degrees * CameraState.DegreesToRadians)),
        };

    /// <summary>
    /// 把相机切到自由视角并放到模型的视点，朝向模型正前方（+X）。位置随序列包围盒的
    /// 离地偏移一起移动，与渲染出的模型保持一致。第一人称固定在世界原点，
    /// 因此这个“移到视点”的功能使用可移动的自由相机。
    /// </summary>
    public void SetCameraToEyePosition()
    {
        if (_document is null)
        {
            return;
        }

        // 先切类型并重算模型偏移：视点按自由相机的“脚底回地面”偏移计算，
        // 避免从第一人称（偏移为零）切过来时用到旧的偏移。
        SetCameraKind(CameraKind.Free);
        _camera = _camera.MoveTo(GetModelEyePosition()).LookTo(0f, 0f);
    }

    /// <summary>
    /// 模型的视点。位置优先用文件头视点，但多数 GoldSrc 模型把它写成 (0,0,0)，
    /// 此时退回头部骨骼的位置，再退回静止姿态包围盒顶部。朝向固定为模型正前方（+X）：
    /// GoldSrc 骨骼的局部轴不一定是“前方”（玩家模型的 Head 骨骼 X 轴朝上），不能拿来当视线。
    /// </summary>
    private Vector3 GetModelEyePosition()
    {
        var document = _document!;
        var offset = GetModelOffset();
        var (min, max) = ComputeRestPoseBounds(document);

        var eye = document.Header.EyePosition;
        if (eye.LengthSquared() > 1f && IsInsideBounds(eye, min, max))
        {
            return eye + offset;
        }

        var restPose = new Matrix4x4[Math.Max(1, document.Bones.Count)];
        BoneAnimator.Evaluate(document, new PoseInputs { SequenceIndex = -1 }, restPose);
        for (int i = 0; i < document.Bones.Count; i++)
        {
            if (document.Bones[i].Name.Contains("head", StringComparison.OrdinalIgnoreCase))
            {
                return Vector3.Transform(Vector3.Zero, restPose[i]) + offset;
            }
        }

        var center = (min + max) * 0.5f;
        return new Vector3(center.X, center.Y, max.Z - ((max.Z - min.Z) * 0.1f)) + offset;
    }

    private static bool IsInsideBounds(Vector3 point, Vector3 min, Vector3 max)
        => min.X <= max.X
            && point.X >= min.X - 1f && point.X <= max.X + 1f
            && point.Y >= min.Y - 1f && point.Y <= max.Y + 1f
            && point.Z >= min.Z - 1f && point.Z <= max.Z + 1f;

    /// <summary>
    /// 模型当前的世界偏移：序列动画把模型原点放在身体中心，
    /// 按序列包围盒把脚底抬回地面（与 <see cref="ApplyPose"/> 一致）。
    /// 第一人称是 V 模型视角，模型按自身原点绘制，不能做这个抬升。
    /// </summary>
    private Vector3 GetModelOffset()
    {
        // 第一人称是 V 模型视角，模型按自身原点绘制，不做离地抬升。
        if (_document is null
            || _camera.Kind == CameraKind.FirstPerson
            || _sequenceIndex < 0
            || _sequenceIndex >= _document.Sequences.Count)
        {
            return Vector3.Zero;
        }

        return GroundOffset.ForSequence(_document.Sequences[_sequenceIndex]);
    }

    /// <summary>
    /// 按模型静止姿态的顶点包围盒设置轨道中心与距离，使任意尺寸的模型都能完整入镜。
    /// </summary>
    private void FrameCameraOnDocument(StudioModelDocument document)
    {
        var (min, max) = ComputeRestPoseBounds(document);
        if (min.X > max.X)
        {
            _defaultCamera = CameraState.CreateDefault();
            _camera = _defaultCamera;
            return;
        }

        var center = (min + max) * 0.5f;
        float radius = Vector3.Distance(min, max) * 0.5f;
        float distance = Math.Clamp(
            radius / MathF.Tan(CameraState.CreateDefault().FieldOfView * 0.5f) * 1.35f,
            12f,
            8192f);

        _defaultCamera = CameraState.CreateDefault() with { OrbitCenter = center, Distance = distance };
        _camera = _defaultCamera;
    }

    /// <summary>
    /// 静止姿态下的顶点包围盒（模型空间）。顶点位置在骨骼局部空间，
    /// 需先用静止姿态矩阵变换到模型空间。没有顶点时返回 min.X &gt; max.X。
    /// </summary>
    private static (Vector3 Min, Vector3 Max) ComputeRestPoseBounds(StudioModelDocument document)
    {
        var restPose = new Matrix4x4[Math.Max(1, document.Bones.Count)];
        BoneAnimator.Evaluate(document, new PoseInputs { SequenceIndex = -1 }, restPose);

        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var bodyPart in document.BodyParts)
        {
            foreach (var subModel in bodyPart.SubModels)
            {
                foreach (var vertex in subModel.Vertices)
                {
                    int boneIndex = vertex.Bone?.Index ?? -1;
                    var matrix = (uint)boneIndex < (uint)restPose.Length
                        ? restPose[boneIndex]
                        : Matrix4x4.Identity;

                    var position = Vector3.Transform(vertex.Position, matrix);
                    min = Vector3.Min(min, position);
                    max = Vector3.Max(max, position);
                }
            }
        }

        return (min, max);
    }

    /// <summary>把当前后缓冲存为 BMP；失败时抛出异常。</summary>
    public void SaveScreenshot(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (_target is null)
        {
            throw new InvalidOperationException(Strings.Get("Scene_ViewNotInitialized"));
        }

        _target.SaveBackBuffer(path);
    }

    /// <summary>立即释放交换链与渲染资源；标签关闭时调用。</summary>
    public void ReleaseResources() => Shutdown();

    /// <summary>切换皮肤族。</summary>
    public void SetSkin(int skinIndex)
    {
        if (_document is null || _document.SkinFamilies.Count == 0)
        {
            _skinIndex = 0;
            _modelRenderer?.SetSkin(0);
            return;
        }

        _skinIndex = Math.Clamp(skinIndex, 0, _document.SkinFamilies.Count - 1);
        _modelRenderer?.SetSkin(_skinIndex);
    }

    /// <summary>当前皮肤族索引；没有皮肤族时为 0。</summary>
    public int SkinIndex => _skinIndex;

    /// <summary>读取某路用户控制器（0–3）当前值；未设置过时为 0，与参考查看器一致。</summary>
    public float GetControllerValue(int userIndex)
        => userIndex is >= 0 and <= 3 ? _controllerValues[userIndex] : 0f;

    /// <summary>嘴部控制器当前值（0–64）。</summary>
    public byte MouthValue => _mouthValue;

    /// <summary>
    /// 实时设置控制器值并重算姿态，不修改模型、不进入撤销栈。
    /// 0–3 是用户控制器（值在 Start–End 区间内），4 及以上写入嘴部（0–64）。
    /// </summary>
    public void SetControllerValue(int userIndex, float value)
    {
        if (_document is null)
        {
            return;
        }

        if (userIndex is >= 4)
        {
            _mouthValue = (byte)Math.Clamp((int)Math.Round(value), 0, 64);
            ApplyPose(force: true);
            return;
        }

        if (userIndex is < 0 or > 3)
        {
            return;
        }

        StudioBoneController? controller = _document.BoneControllers
            .FirstOrDefault(candidate => candidate.UserIndex == userIndex);
        if (controller is null)
        {
            return;
        }

        _controllerValues[userIndex] = value;
        _controllerInputs[userIndex] = ToControllerByte(controller, value);
        ApplyPose(force: true);
    }

    /// <summary>
    /// 把 Start–End 区间内的控制器值换算成 0–255 的原始输入，旋转控制器按参考实现做 360° 回绕。
    /// </summary>
    private static byte ToControllerByte(StudioBoneController controller, float value)
    {
        float start = controller.Start;
        float end = controller.End;
        StudioMotionFlags flags = (StudioMotionFlags)controller.Type;

        bool rotation = (flags & (StudioMotionFlags.XRotation | StudioMotionFlags.YRotation
            | StudioMotionFlags.ZRotation)) != 0;
        if (rotation)
        {
            if (end < start)
            {
                value = -value;
            }

            if (start + 359.0 >= end)
            {
                double middle = ((double)start + end) / 2.0;
                if (value > middle + 180.0)
                {
                    value -= 360f;
                }
                else if (value < middle - 180.0)
                {
                    value += 360f;
                }
            }
            else if (value > 360f)
            {
                value -= (int)(value / 360f) * 360f;
            }
            else if (value < 0f)
            {
                value += ((int)(value / -360f) + 1) * 360f;
            }
        }

        float span = end - start;
        if (!float.IsFinite(span) || MathF.Abs(span) < 1e-6f)
        {
            return 0;
        }

        int setting = (int)(255f * (value - start) / span);
        return (byte)Math.Clamp(setting, 0, 255);
    }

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
        if (_isInitialized)
        {
            // 切换标签后重新挂载：交换链仍保留上一帧，只需恢复渲染循环。
            ResumeRendering();
            return;
        }

        if (_initializeRequested)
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

        StartupProbe.Mark("scene-init");
        try
        {
            InitializeGraphics();
            StartupProbe.Mark("scene-graphics");
        }
        catch (Exception ex)
        {
            StatsPanel.Visibility = Visibility.Visible;
            StatsText.Text = Strings.Format("Scene_GraphicsInitFailed", ex.Message);
            return;
        }

        _clock.Restart();
        _fpsWindowStart = _clock.Elapsed;
        _lastFrameTime = _clock.Elapsed;
        _limiter.Reset(_lastFrameTime);
        _framesInWindow = 0;
        CompositionTarget.Rendering += OnRendering;
        _isRendering = true;
        UpdateSceneStatsVisibility();

        // 在首次合成前先画一帧，避免交换链尚未呈现内容时闪出空白背景。
        RenderFrame();
        StartupProbe.Mark("scene-first-render");
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => PauseRendering();

    /// <summary>
    /// 标签切走时只暂停渲染循环，不释放交换链与渲染资源。
    /// 交换链保留最后一帧，重新切回时不会出现空白帧，也不必重建资源。
    /// </summary>
    private void PauseRendering()
    {
        _isRendering = false;
        CompositionTarget.Rendering -= OnRendering;
    }

    /// <summary>标签切回时恢复渲染循环，并立即补一帧保证画面已就绪。</summary>
    private void ResumeRendering()
    {
        if (!_isInitialized || _target is null || _isRendering)
        {
            return;
        }

        _lastFrameTime = _clock.Elapsed;
        _limiter.Reset(_lastFrameTime);
        _fpsWindowStart = _lastFrameTime;
        _framesInWindow = 0;

        CompositionTarget.Rendering -= OnRendering;
        CompositionTarget.Rendering += OnRendering;
        _isRendering = true;

        RenderFrame();
    }

    private void InitializeGraphics()
    {
        var device = GraphicsService.Current.Device;
        StartupProbe.Mark("d3d-device");

        var (pixelWidth, pixelHeight) = GetPixelSize();
        _target = SwapChainTarget.Create(device, pixelWidth, pixelHeight, _sampleCount);
        BindToPanel(_target);
        _target.SetCompositionScale(Panel.CompositionScaleX, Panel.CompositionScaleY);
        StartupProbe.Mark("d3d-swapchain");
        CreateSceneRenderer();
        StartupProbe.Mark("d3d-renderers");
        _isInitialized = true;
    }

    /// <summary>抗锯齿设置变化后重建交换链与渲染目标，渲染资源本身保持不变。</summary>
    private void RecreateSwapChain()
    {
        if (_target is null)
        {
            return;
        }

        try
        {
            SetPanelSwapChain(0);
        }
        catch (Exception)
        {
            // 解绑失败时旧交换链仍会被释放，忽略即可。
        }

        _target.Dispose();
        _target = null;

        var (pixelWidth, pixelHeight) = GetPixelSize();
        _target = SwapChainTarget.Create(GraphicsService.Current.Device, pixelWidth, pixelHeight, _sampleCount);
        BindToPanel(_target);
        _target.SetCompositionScale(Panel.CompositionScaleX, Panel.CompositionScaleY);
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
            _modelRenderer.SetSkin(_skinIndex);
            _helpers = new SceneHelperRenderer(device, _document);
            _helpers.SetBackgroundImage(_backgroundImage);
            _modelRenderer.SetColormap(_topColor, _bottomColor);
            ApplyPose(force: true);
            return;
        }

        _smokeRenderer = new SmokeSceneRenderer(device)
        {
            Wireframe = _settings.Mode == RenderMode.Wireframe,
        };
    }

    /// <summary>按当前序列与帧计算骨骼矩阵；帧未变化时跳过。</summary>
    private void ApplyPose(bool force)
    {
        if (_document is null || _modelRenderer is null)
        {
            return;
        }

        if (!force
            && _appliedSequence == _sequenceIndex
            && MathF.Abs(_appliedFrame - _frame) < 1e-4f)
        {
            return;
        }

        if (_boneMatrices.Length < _document.Bones.Count)
        {
            _boneMatrices = new Matrix4x4[Math.Max(1, _document.Bones.Count)];
        }

        BoneAnimator.Evaluate(
            _document,
            new PoseInputs
            {
                SequenceIndex = _sequenceIndex,
                Frame = _frame,
                Controller0 = _controllerInputs[0],
                Controller1 = _controllerInputs[1],
                Controller2 = _controllerInputs[2],
                Controller3 = _controllerInputs[3],
                Mouth = _mouthValue,
            },
            _boneMatrices);
        _modelRenderer.SetPose(_boneMatrices);
        _helpers?.SetPose(_boneMatrices);

        // 序列动画把模型原点放在身体中心，按序列包围盒把脚底抬回地面，
        // 与参考查看器 SetOrigin({0,0,-BBMin.z}) 一致。
        var offset = GetModelOffset();
        _modelRenderer.SetModelOffset(offset);
        _helpers?.SetModelOffset(offset);

        _appliedSequence = _sequenceIndex;
        _appliedFrame = _frame;
    }

    private float ClampFrame(float frame)
    {
        if (_document is null || _sequenceIndex < 0 || _sequenceIndex >= _document.Sequences.Count)
        {
            return 0f;
        }

        float max = Math.Max(0f, _document.Sequences[_sequenceIndex].FrameCount - 1);
        return Math.Clamp(frame, 0f, max);
    }

    /// <summary>按经过时间推进帧号；末帧之后回绕到首帧，直到暂停。</summary>
    private void AdvancePlayback(TimeSpan elapsed)
    {
        if (!_isPlaying || _document is null || _sequenceIndex < 0 || _sequenceIndex >= _document.Sequences.Count)
        {
            return;
        }

        var sequence = _document.Sequences[_sequenceIndex];
        float fps = sequence.Fps > 0f ? sequence.Fps : 30f;
        float lastFrame = Math.Max(0f, sequence.FrameCount - 1);

        _frame += (float)elapsed.TotalSeconds * fps * PlaybackSpeed;
        if (_frame > lastFrame)
        {
            _frame = lastFrame > 0f ? _frame % lastFrame : 0f;
        }

        ApplyPose(force: false);

        int currentFrame = (int)_frame;
        if (currentFrame != _lastReportedFrame)
        {
            _lastReportedFrame = currentFrame;
            FrameChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private (int Width, int Height) GetPixelSize()
    {
        var scaleX = Panel.CompositionScaleX > 0f ? Panel.CompositionScaleX : 1f;
        var scaleY = Panel.CompositionScaleY > 0f ? Panel.CompositionScaleY : 1f;
        var width = (int)MathF.Round((float)Panel.ActualWidth * scaleX);
        var height = (int)MathF.Round((float)Panel.ActualHeight * scaleY);
        return (Math.Max(1, width), Math.Max(1, height));
    }

    private void OnPanelSizeChanged(object sender, SizeChangedEventArgs e)
    {
        ResizeTarget();

        // 尺寸变化会重建后缓冲；立即补一帧，避免合成器先显示空白缓冲。
        if (_isInitialized && _isRendering)
        {
            RenderFrame();
        }
    }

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
        var hr = SetPanelSwapChain(target.NativeSwapChain);
        if (hr < 0)
        {
            throw new InvalidOperationException(Strings.Format("Scene_SwapChainBindFailed", hr.ToString("X8")));
        }
    }

    /// <summary>
    /// 通过 ISwapChainPanelNative::SetSwapChain 绑定交换链。WinUI 3 没有把该接口投影成
    /// WinRT 类型；Native AOT 不支持把经典 [ComImport] 接口强转到 WinRT 对象上，所以这里
    /// 先手工 QI，再按原生的 IUnknown 派生接口布局调用第 4 个虚表槽（索引 3）。
    /// </summary>
    private unsafe int SetPanelSwapChain(nint swapChain)
    {
        Guid iid = new("63aad0b8-7c24-40ff-85a8-640d944cc325");
        var unknown = ((WinRT.IWinRTObject)Panel).NativeObject.ThisPtr;
        // .NET 10 起 QueryInterface 的 IID 参数是 in Guid，传 ref 会触发 CS9191（本项目按错误处理）。
        var hr = Marshal.QueryInterface(unknown, in iid, out var nativePointer);
        if (hr < 0)
        {
            return hr;
        }

        try
        {
            nint* vtable = *(nint**)nativePointer;
            var setSwapChain = (delegate* unmanaged[Stdcall]<nint, nint, int>)vtable[3];
            return setSwapChain(nativePointer, swapChain);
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
            _lastFrameTime = _clock.Elapsed;
            _limiter.Reset(_lastFrameTime);
            return;
        }

        var now = _clock.Elapsed;

        // 帧率上限按累计时间判断：合成节拍（如 165 Hz）与目标间隔（144 FPS 约 6.944 ms）
        // 不完全对齐时，“据上次呈现是否够一个间隔”会把略早到达的节拍整帧丢掉。
        if (!_limiter.ShouldRender(now))
        {
            // 跳过本帧绘制；不更新 _lastFrameTime，让播放时长在下一帧累积。
            return;
        }

        var elapsed = now - _lastFrameTime;
        _lastFrameTime = now;

        AdvancePlayback(elapsed);

        RenderFrame();
        if (!_isRendering)
        {
            return;
        }

        UpdateStatistics();
    }

    /// <summary>绘制并呈现一帧；失败时停止渲染。</summary>
    private void RenderFrame()
    {
        if (_target is null)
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
                _helpers?.DrawBackground(_target);
                if (!_textureViewActive)
                {
                    _helpers?.DrawGround(_target, _settings, _camera);
                    _modelRenderer.Draw(_target, _settings, _camera);
                    _helpers?.DrawOverlays(_target, _settings, _camera);
                }

                presented = _target.Present();
            }
            else
            {
                presented = _smokeRenderer?.Render(_target, _camera) ?? true;
            }

            if (!presented)
            {
                StopRendering(Strings.Get("Scene_DeviceInvalid"));
            }
        }
        catch (Exception ex)
        {
            StopRendering(Strings.Format("Scene_RenderingFailed", ex.Message));
        }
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

        var antialiasing = _target is null
            ? Strings.Get("Scene_MsaaDash")
            : (_target.SampleCount > 1
                ? Strings.Format("Scene_MsaaValue", _target.SampleCount)
                : Strings.Get("Scene_MsaaOff"));
        var size = _target is null
            ? "—"
            : Strings.Format("Scene_Resolution", _target.PixelWidth, _target.PixelHeight, antialiasing);
        var model = _modelRenderer is null
            ? string.Empty
            : Strings.Format("Scene_Triangles", _modelRenderer.TriangleCount);
        StatsText.Text = Strings.Format("Scene_Stats", _framesPerSecond.ToString("F0"), size, model);

        var sequenceName = _document is not null && _sequenceIndex >= 0
            ? _document.Sequences[_sequenceIndex].Name
            : Strings.Get("Timeline_BonePose");
        StatisticsUpdated?.Invoke(this, new SceneStatistics(
            _framesPerSecond,
            _modelRenderer?.TriangleCount ?? 0,
            _camera.Distance,
            _sequenceIndex,
            sequenceName,
            _frame,
            SequenceFrameCount,
            _target?.PixelWidth ?? 0,
            _target?.PixelHeight ?? 0));
    }

    private void StopRendering(string message)
    {
        _isRendering = false;
        CompositionTarget.Rendering -= OnRendering;
        StatsPanel.Visibility = Visibility.Visible;
        StatsText.Text = message;
    }

    /// <summary>按全局设置显示或隐藏左上角统计信息；错误消息会临时强制显示。</summary>
    private void UpdateSceneStatsVisibility()
        => StatsPanel.Visibility = _showSceneStats ? Visibility.Visible : Visibility.Collapsed;

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(Panel);
        bool pan = point.Properties.IsRightButtonPressed;
        if (!pan && !point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        _isDragging = InputSurface.CapturePointer(e.Pointer);
        _isPanning = pan;
        _lastPointerX = point.Position.X;
        _lastPointerY = point.Position.Y;
        _pressPointerX = point.Position.X;
        _pressPointerY = point.Position.Y;
        _pressWasLeftButton = point.Properties.IsLeftButtonPressed;
        _pressMoved = false;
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

        if (!_pressMoved)
        {
            // 拖动超过 3 像素就不再当作点击，避免旋转视角时误触发点选。
            double offsetX = point.Position.X - _pressPointerX;
            double offsetY = point.Position.Y - _pressPointerY;
            _pressMoved = (offsetX * offsetX) + (offsetY * offsetY) > 9.0;
        }

        if (_isPanning)
        {
            // 平移量与视口在该距离下的世界尺度一致：拖动一像素对应屏幕上相同位移。
            // 正交投影没有透视缩放，改用正交视口高度换算。
            float worldPerPixel = _camera.Projection == ProjectionKind.Orthographic
                ? MathF.Max(1f, _camera.Distance * 0.6f) / MathF.Max(1f, (float)Panel.ActualHeight)
                : 2f * _camera.Distance
                    * MathF.Tan(_camera.FieldOfView * 0.5f)
                    / MathF.Max(1f, (float)Panel.ActualHeight);
            _camera = _camera.Pan(
                (float)-deltaX * worldPerPixel,
                (float)deltaY * worldPerPixel);
            return;
        }

        // 偏航角向 +Y 增大时相机向右移动，画面向左移动；取负后拖动方向与画面移动方向一致。
        // 轨道相机的俯仰是“相机绕到中心上方”，自由/第一人称的俯仰是“抬头”，两者方向相反。
        float pitchSign = _camera.Kind == CameraKind.Orbit ? 1f : -1f;
        _camera = _camera.Look(
            (float)-deltaX * OrbitSpeedRadiansPerPixel,
            (float)deltaY * OrbitSpeedRadiansPerPixel * pitchSign);
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_isDragging)
        {
            return;
        }

        bool pick = _pressWasLeftButton && !_isPanning && !_pressMoved;
        var position = e.GetCurrentPoint(Panel).Position;

        _isDragging = false;
        _isPanning = false;
        _pressWasLeftButton = false;
        InputSurface.ReleasePointerCapture(e.Pointer);

        if (pick)
        {
            PickAt(new Vector2((float)position.X, (float)position.Y));
        }
    }

    private void OnPointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        _isDragging = false;
        _isPanning = false;
        _pressWasLeftButton = false;
        _pressMoved = false;
    }

    private void OnPointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        var delta = e.GetCurrentPoint(Panel).Properties.MouseWheelDelta;
        if (delta == 0)
        {
            return;
        }

        // 滚轮向上拉近、向下拉远。
        _camera = _camera.Zoom(delta > 0 ? 1f / ZoomStep : ZoomStep);
    }

    /// <summary>
    /// 在鼠标位置做一次三维点选并更新选中状态：优先点状条目（骨骼、控制器、附件），
    /// 没点中再试碰撞盒；点到空白处清空全部选中。
    /// </summary>
    private void PickAt(Vector2 position)
    {
        if (_document is null || _modelRenderer is null || _textureViewActive)
        {
            return;
        }

        var kinds = PickKinds;
        if (kinds == ScenePickKinds.None)
        {
            return;
        }

        var (width, height) = GetPixelSize();
        float scaleX = Panel.CompositionScaleX > 0f ? Panel.CompositionScaleX : 1f;
        float scaleY = Panel.CompositionScaleY > 0f ? Panel.CompositionScaleY : 1f;
        var pixel = new Vector2((float)position.X * scaleX, (float)position.Y * scaleY);

        var viewProjection = _camera.CreateViewMatrix()
            * _camera.CreateProjectionMatrix((float)width / height);
        if (!Matrix4x4.Invert(viewProjection, out var inverse))
        {
            return;
        }

        // 反投影出近、远两点：把鼠标像素换成 NDC，再乘逆矩阵并做透视除法。
        float ndcX = ((pixel.X / width) * 2f) - 1f;
        float ndcY = 1f - ((pixel.Y / height) * 2f);
        var near = Vector4.Transform(new Vector4(ndcX, ndcY, 0f, 1f), inverse);
        var far = Vector4.Transform(new Vector4(ndcX, ndcY, 1f, 1f), inverse);
        if (MathF.Abs(near.W) < 1e-6f || MathF.Abs(far.W) < 1e-6f)
        {
            return;
        }

        var origin = new Vector3(near.X, near.Y, near.Z) / near.W;
        var end = new Vector3(far.X, far.Y, far.Z) / far.W;
        var ray = end - origin;
        if (ray.LengthSquared() < 1e-8f)
        {
            return;
        }

        // 渲染顺序是“先加模型偏移、再镜像”，辅助对象也一样；把射线换到同一空间，
        // 点选结果就与画面上看到的位置一致。
        var mirror = HelperGeometry.CreateMirror(_settings.MirrorX, _settings.MirrorY, _settings.MirrorZ);
        var localOrigin = Vector3.Transform(origin, mirror);
        var localDirection = Vector3.TransformNormal(ray, mirror);

        var hit = ScenePicker.Pick(
            _document,
            _boneMatrices,
            GetModelOffset(),
            localOrigin,
            localDirection,
            viewProjection,
            pixel,
            width,
            height,
            kinds);

        ApplyPick(hit);
    }

    /// <summary>
    /// 把点选结果写进渲染设置：四类选中先全部清空，再设被点中的那一项。
    /// 选中状态没有变化时不写设置、也不通知信息页，避免单击视图时反复重建侧边栏控件。
    /// </summary>
    private void ApplyPick(ScenePickHit? hit)
    {
        var settings = _settings with
        {
            SelectedBone = null,
            SelectedBoneController = null,
            SelectedAttachment = null,
            SelectedHitbox = null,
        };

        settings = hit switch
        {
            { Kind: ScenePickKind.Bone } value => settings with { SelectedBone = value.Index },
            { Kind: ScenePickKind.BoneController } value => settings with { SelectedBoneController = value.Index },
            { Kind: ScenePickKind.Attachment } value => settings with { SelectedAttachment = value.Index },
            { Kind: ScenePickKind.Hitbox } value => settings with { SelectedHitbox = value.Index },
            _ => settings,
        };

        var changes = ScenePickChanges.None;
        if (settings.SelectedBone != _settings.SelectedBone)
        {
            changes |= ScenePickChanges.Bone;
        }

        if (settings.SelectedBoneController != _settings.SelectedBoneController)
        {
            changes |= ScenePickChanges.BoneController;
        }

        if (settings.SelectedAttachment != _settings.SelectedAttachment)
        {
            changes |= ScenePickChanges.Attachment;
        }

        if (settings.SelectedHitbox != _settings.SelectedHitbox)
        {
            changes |= ScenePickChanges.Hitbox;
        }

        if (changes == ScenePickChanges.None)
        {
            return;
        }

        Settings = settings;
        PickChanged?.Invoke(this, changes);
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
                SetPanelSwapChain(0);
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

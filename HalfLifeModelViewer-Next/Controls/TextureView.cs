using System.Numerics;
using System.Runtime.InteropServices.WindowsRuntime;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Rendering;
using HalfLifeModelViewer_Next.Controls.Inspectors;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Devices.Input;
using Windows.Foundation;

namespace HalfLifeModelViewer_Next.Controls;

/// <summary>
/// 贴图视图：覆盖在三维视图上的贴图画面。与参考项目一致：贴图默认居中，
/// 左键拖动平移，右键拖动或滚轮缩放，可选叠加 UV 线框。
/// 倍率与 UV 选项保存在本实例中，切换纹理时保留；位图在 CPU 上合成，不占用 GPU 资源。
/// </summary>
internal sealed class TextureView : UserControl
{
    public const double ScaleMinimum = 0.1;
    public const double ScaleMaximum = 20;

    private const double WheelZoomFactor = 1.25;

    // 右键拖动缩放：每 20 像素改变 0.1 倍率，与参考项目一致。
    private const double DragZoomPerPixel = 0.005;

    private readonly ScrollViewer _scroll;
    private readonly Grid _canvas;
    private readonly Image _image;

    private StudioTexture? _texture;
    private IReadOnlyList<(StudioSubModel SubModel, StudioMesh Mesh)> _meshes = [];
    private bool _centerPending;
    private bool _dragging;
    private bool _zooming;
    private Point _dragStart;
    private double _panOffsetX;
    private double _panOffsetY;
    private double _dragScaleFactor;
    private Point? _scrollTarget;

    public TextureView()
    {
        _image = new Image
        {
            Stretch = Stretch.Fill,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

        // 画布不小于视口：图片小于视口时居中；大于视口时画布等于图片，可以拖动到边缘。
        _canvas = new Grid();
        _canvas.Children.Add(_image);

        // 指针事件在画布上处理并标记已处理，内层 ScrollViewer 与三维视图都不会再响应。
        _canvas.PointerWheelChanged += OnWheel;
        _canvas.PointerPressed += OnPointerPressed;
        _canvas.PointerMoved += OnPointerMoved;
        _canvas.PointerReleased += OnPointerReleased;
        _canvas.PointerCaptureLost += (_, _) => _dragging = false;

        _scroll = new ScrollViewer
        {
            Content = _canvas,
            Background = new SolidColorBrush(Colors.Transparent),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollMode = ScrollMode.Enabled,
            VerticalScrollMode = ScrollMode.Enabled,
        };
        _scroll.SizeChanged += OnSizeChanged;

        Content = _scroll;
    }

    /// <summary>当前显示倍率。名字避开 <see cref="UIElement.ScaleFactor"/>。</summary>
    public double ScaleFactor { get; private set; } = 1;

    /// <summary>倍率变化（滚轮、右键拖动）时触发，供信息页同步滑块。</summary>
    public event EventHandler? ScaleChanged;

    public bool ShowUv { get; set; }
    public bool OverlayUv { get; set; }
    public bool AntiAlias { get; set; }

    /// <summary>当前显示的纹理；离开 Textures 页被清空后为 <see langword="null"/>。</summary>
    public StudioTexture? Texture => _texture;

    /// <summary>只显示第几个网格的 UV；-1 为全部。</summary>
    public int MeshIndex { get; set; } = -1;

    /// <summary>玩家颜色，用于合成位图。</summary>
    public int TopColor { get; set; }

    public int BottomColor { get; set; }

    /// <summary>显示一张纹理，并把画面重新居中。</summary>
    public void Show(StudioTexture texture, IReadOnlyList<(StudioSubModel SubModel, StudioMesh Mesh)> meshes)
    {
        _texture = texture;
        _meshes = meshes;
        if (MeshIndex >= meshes.Count)
        {
            MeshIndex = -1;
        }

        _centerPending = true;
        RenderPreview();
        TryCenter();
    }

    /// <summary>清空画面并释放位图。</summary>
    public void Clear()
    {
        _texture = null;
        _image.Source = null;
    }

    /// <summary>按当前倍率、颜色与 UV 选项重新生成位图。</summary>
    public void RenderPreview()
    {
        if (_texture is not { } texture)
        {
            return;
        }

        List<Vector2>? triangles = ShowUv && _meshes.Count > 0 ? CollectTriangles() : null;
        int raster = TexturePreview.GetRasterScale(ScaleFactor, texture.Width, texture.Height);
        var bitmap = TexturePreview.Compose(texture, TopColor, BottomColor, triangles, OverlayUv, AntiAlias, raster);

        var source = new WriteableBitmap(bitmap.Width, bitmap.Height);
        using (var stream = source.PixelBuffer.AsStream())
        {
            stream.Write(bitmap.Pixels);
        }

        _image.Source = source;
        _image.Width = texture.Width * ScaleFactor;
        _image.Height = texture.Height * ScaleFactor;
        UpdateCanvasSize();
    }

    /// <summary>
    /// 缩放到指定倍率，并保持 <paramref name="anchor"/>（视口坐标）处的纹素位置不动；
    /// anchor 为 null 时以视口中心为锚点。
    /// </summary>
    public void Zoom(double scale, Point? anchor)
    {
        if (_scroll is null || scale == ScaleFactor)
        {
            return;
        }

        var anchorPoint = anchor ?? new Point(_scroll.ViewportWidth / 2, _scroll.ViewportHeight / 2);
        double textureX = (_scroll.HorizontalOffset + anchorPoint.X) / ScaleFactor;
        double textureY = (_scroll.VerticalOffset + anchorPoint.Y) / ScaleFactor;

        ScaleFactor = Math.Clamp(scale, ScaleMinimum, ScaleMaximum);
        ScaleChanged?.Invoke(this, EventArgs.Empty);
        RenderPreview();
        _scroll.UpdateLayout();
        ScrollTo(textureX * ScaleFactor - anchorPoint.X, textureY * ScaleFactor - anchorPoint.Y);
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        _scroll.UpdateLayout();
        UpdateCanvasSize();
        if (_centerPending)
        {
            TryCenter();
        }
    }

    /// <summary>视图已有尺寸时居中；尚未布局时留待尺寸变化后再居中。</summary>
    private void TryCenter()
    {
        if (_scroll.ViewportWidth <= 0 || _scroll.ViewportHeight <= 0)
        {
            return;
        }

        _centerPending = false;
        ScrollTo(
            (_scroll.ExtentWidth - _scroll.ViewportWidth) / 2,
            (_scroll.ExtentHeight - _scroll.ViewportHeight) / 2);
    }

    /// <summary>滚轮缩放：保持光标下的纹素位置不动。</summary>
    private void OnWheel(object sender, PointerRoutedEventArgs e)
    {
        if (_texture is null)
        {
            return;
        }

        int delta = e.GetCurrentPoint(_scroll).Properties.MouseWheelDelta;
        e.Handled = true;
        if (delta == 0)
        {
            return;
        }

        double factor = delta > 0 ? WheelZoomFactor : 1 / WheelZoomFactor;
        Zoom(ScaleFactor * factor, e.GetCurrentPoint(_scroll).Position);
    }

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(_scroll);
        bool zoom = point.Properties.IsRightButtonPressed;
        if (!zoom && !(point.Properties.IsLeftButtonPressed && CanPan()))
        {
            return;
        }

        _zooming = zoom;
        _dragging = true;
        _dragStart = point.Position;
        _panOffsetX = _scroll.HorizontalOffset;
        _panOffsetY = _scroll.VerticalOffset;
        _dragScaleFactor = ScaleFactor;
        _canvas.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        Point position = e.GetCurrentPoint(_scroll).Position;
        if (_zooming)
        {
            Zoom(_dragScaleFactor + (_dragStart.Y - position.Y) * DragZoomPerPixel, _dragStart);
        }
        else
        {
            ScrollTo(_panOffsetX - (position.X - _dragStart.X), _panOffsetY - (position.Y - _dragStart.Y));
        }

        e.Handled = true;
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        _zooming = false;
        _canvas.ReleasePointerCapture(e.Pointer);
        e.Handled = true;
    }

    private bool CanPan()
        => _canvas.Width > _scroll.ViewportWidth + 0.5
            || _canvas.Height > _scroll.ViewportHeight + 0.5;

    private void UpdateCanvasSize()
    {
        // 未显示纹理时 Image 的宽高尚未设置（NaN），按 0 处理。
        double width = double.IsNaN(_image.Width) ? 0 : _image.Width;
        double height = double.IsNaN(_image.Height) ? 0 : _image.Height;
        _canvas.Width = Math.Max(_scroll.ViewportWidth, width);
        _canvas.Height = Math.Max(_scroll.ViewportHeight, height);
    }

    /// <summary>按画布尺寸限制偏移后滚动；布局尚未完成导致本次未生效时，在下一帧重试一次。</summary>
    private void ScrollTo(double x, double y)
    {
        var target = new Point(
            Math.Clamp(x, 0, Math.Max(0, _canvas.Width - _scroll.ViewportWidth)),
            Math.Clamp(y, 0, Math.Max(0, _canvas.Height - _scroll.ViewportHeight)));

        if (!_scroll.ChangeView(target.X, target.Y, null, true))
        {
            _scrollTarget = target;
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                if (_scrollTarget is { } pending)
                {
                    _scrollTarget = null;
                    _scroll.ChangeView(pending.X, pending.Y, null, true);
                }
            });
        }
    }

    /// <summary>收集选中网格（-1 为全部）的三角形顶点，纹素坐标，每三个一点。</summary>
    private List<Vector2> CollectTriangles()
    {
        var triangles = new List<Vector2>();
        for (int m = 0; m < _meshes.Count; m++)
        {
            if (MeshIndex >= 0 && m != MeshIndex)
            {
                continue;
            }

            (StudioSubModel subModel, StudioMesh mesh) = _meshes[m];
            var decoded = TriangleDecoder.Decode(subModel, mesh);
            for (int i = 0; i < decoded.Indices.Length; i++)
            {
                triangles.Add(decoded.Vertices[decoded.Indices[i]].TexCoord);
            }
        }

        return triangles;
    }
}

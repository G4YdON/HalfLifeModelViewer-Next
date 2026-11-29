using System.Numerics;
using System.Runtime.InteropServices.WindowsRuntime;
using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Rendering;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Devices.Input;
using Windows.Foundation;
using Windows.System;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>
/// Texture 页：列表、属性、标志编辑、玩家颜色、UV 线框选项与底部的贴图预览。
/// 预览倍率、UV 开关是本页的视图状态；标志与名称修改通过撤销栈进入文档。
/// </summary>
internal sealed class TexturesPage : InspectorPageBase
{
    private const double ScaleMinimum = 0.1;
    private const double ScaleMaximum = 20;
    private const double ScaleStep = 0.1;
    private const double PreviewHeight = 280;
    private const double WheelZoomFactor = 1.25;

    private ComboBox? _textures;
    private int _detailStart;
    private int _selected;
    private double _scale = 1;
    private bool _showUv;
    private bool _overlayUv;
    private bool _antiAlias;
    private int _meshIndex = -1;
    private int _top;
    private int _bottom;
    private TextBlock _colormapValue = new();
    private IReadOnlyList<(StudioSubModel SubModel, StudioMesh Mesh)> _meshes = [];

    private Image? _previewImage;
    private Slider? _scaleSlider;
    private ScrollViewer? _previewScroll;
    private Grid? _previewCanvas;
    private bool _syncingScale;
    private bool _centerPending;
    private bool _panning;
    private Point _panStart;
    private double _panOffsetX;
    private double _panOffsetY;
    private Point? _scrollTarget;

    public override void Refresh()
    {
        ClearContent();
        _textures = null;
        _previewImage = null;
        _scaleSlider = null;
        _previewScroll = null;
        _previewCanvas = null;
        _panning = false;
        _scrollTarget = null;
        if (Tab is null)
        {
            AddRow("Status", "No model open");
            return;
        }

        var textures = Tab.Document.Textures;
        if (textures.Count == 0)
        {
            AddRow("Status", "Model has no textures");
            return;
        }

        // 重建页面时保留当前选择，避免每次编辑后跳回第一张纹理。
        _selected = Math.Clamp(_selected, 0, textures.Count - 1);
        _textures = AddCombo("Texture", combo =>
        {
            for (int i = 0; i < textures.Count; i++)
            {
                combo.Items.Add($"{i}: {textures[i].Name}");
            }
            combo.SelectedIndex = _selected;
            combo.SelectionChanged += (_, _) =>
            {
                _selected = combo.SelectedIndex;
                ShowTexture();
            };
        });
        _detailStart = Root.Children.Count;
        ShowTexture();
    }

    private void ShowTexture()
    {
        if (_textures is null || Tab is null || _textures.SelectedIndex < 0)
        {
            return;
        }

        var texture = Tab.Document.Textures[_selected];
        _meshes = FindMeshes(texture.Index);
        if (_meshIndex >= _meshes.Count)
        {
            _meshIndex = -1;
        }

        while (Root.Children.Count > _detailStart)
        {
            Root.Children.RemoveAt(Root.Children.Count - 1);
        }

        AddSection("Properties");
        AddNameEditor(texture);
        AddRow("Dimensions", $"{texture.Width} × {texture.Height}");
        AddRow("Source", texture.IsExternal ? "External T.mdl" : "Main File");
        AddRow("Flags", InspectorFormat.TextureFlags(texture.Flags));
        AddRow("Pixel Count", texture.Pixels.Length.ToString());
        AddRow("Palette Bytes", texture.Palette.Length.ToString());

        AddSection("Skin Family Reference");
        int count = 0;
        foreach (var family in Tab.Document.SkinFamilies)
        {
            if (family.TextureIndices.Contains(texture.Index) && count++ < 8)
            {
                AddRow($"Skin #{family.Index}", "References this texture");
            }
        }
        if (count == 0)
        {
            AddRow("Status", "No skin family references this texture");
        }

        AddSection("Flags");
        AddCheck("Chrome", texture.Flags.HasFlag(StudioTextureFlags.Chrome), v => SetFlag(StudioTextureFlags.Chrome, v));
        AddCheck("Additive", texture.Flags.HasFlag(StudioTextureFlags.Additive), v => SetFlag(StudioTextureFlags.Additive, v));
        AddCheck("Transparent", texture.Flags.HasFlag(StudioTextureFlags.Masked), v => SetFlag(StudioTextureFlags.Masked, v));
        AddCheck("Flat Shade", texture.Flags.HasFlag(StudioTextureFlags.FlatShade), v => SetFlag(StudioTextureFlags.FlatShade, v));
        AddCheck("Fullbright", texture.Flags.HasFlag(StudioTextureFlags.FullBright), v => SetFlag(StudioTextureFlags.FullBright, v));
        AddCheck("Mipmaps", texture.Flags.HasFlag(StudioTextureFlags.Mipmaps), v => SetFlag(StudioTextureFlags.Mipmaps, v));

        AddSection("Colormap");
        (_top, _bottom) = Scene?.Colormap ?? (0, 0);
        AddSliderRow("Top Color", 0, 255, _top, v => v.ToString("0"), OnTopColorChanged);
        AddSliderRow("Bottom Color", 0, 255, _bottom, v => v.ToString("0"), OnBottomColorChanged);
        _colormapValue = AddRow("Colormap value", FormatColormap(_top, _bottom));

        AddSection("Preview");
        _scaleSlider = AddSliderRow("Texture Scale", ScaleMinimum, ScaleMaximum, _scale, FormatScale, v =>
        {
            if (!_syncingScale)
            {
                ZoomPreview(v, null);
            }
        });
        AddCheck("Show UV Map", _showUv, v =>
        {
            _showUv = v;
            RenderPreview();
        });
        AddCheck("Overlay UV Map", _overlayUv, v =>
        {
            _overlayUv = v;
            RenderPreview();
        });
        AddCheck("Anti-Alias Lines", _antiAlias, v =>
        {
            _antiAlias = v;
            RenderPreview();
        });
        AddMeshCombo();
        AddPreview();
    }

    private void AddNameEditor(StudioTexture texture)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelColumnWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new TextBlock
        {
            Text = "Name",
            FontSize = 12,
            Opacity = 0.65,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var box = new TextBox { Text = texture.Name, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Stretch };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Enter)
            {
                box.Text = CommitName(texture, box.Text);
                e.Handled = true;
            }
        };
        box.LostFocus += (_, _) => box.Text = CommitName(texture, box.Text);
        Grid.SetColumn(box, 1);
        grid.Children.Add(box);
        Root.Children.Add(grid);
    }

    /// <summary>提交名称修改；名称无效或未变化时返回原名称，让输入框回退。</summary>
    private string CommitName(StudioTexture texture, string text)
    {
        if (Tab is null || text == texture.Name)
        {
            return texture.Name;
        }

        if (!RenameTextureCommand.IsValidName(Tab.Document, _selected, text))
        {
            return texture.Name;
        }

        Tab.Undo.Execute(new RenameTextureCommand(_selected, text));
        return text;
    }

    private void SetFlag(StudioTextureFlags flag, bool value)
    {
        if (Tab is null)
        {
            return;
        }

        var texture = Tab.Document.Textures[_selected];
        StudioTextureFlags flags = value ? texture.Flags | flag : texture.Flags & ~flag;

        // Chrome、Additive 与遮罩透明互斥：开启其中一个时关闭另外两个。
        if (value)
        {
            if (flag == StudioTextureFlags.Masked)
            {
                flags &= ~(StudioTextureFlags.Chrome | StudioTextureFlags.Additive);
            }
            else if (flag is StudioTextureFlags.Chrome or StudioTextureFlags.Additive)
            {
                flags &= ~StudioTextureFlags.Masked;
            }
        }

        Tab.Undo.Execute(new SetTextureFlagsCommand(_selected, flags));
    }

    private void OnTopColorChanged(double value)
    {
        _top = (int)value;
        ApplyColormap();
    }

    private void OnBottomColorChanged(double value)
    {
        _bottom = (int)value;
        ApplyColormap();
    }

    /// <summary>颜色只影响本标签的视图：重映射三维视图的纹理，并刷新预览。</summary>
    private void ApplyColormap()
    {
        Scene?.SetColormap(_top, _bottom);
        _colormapValue.Text = FormatColormap(_top, _bottom);
        RenderPreview();
    }

    // 游戏内 topcolor/bottomcolor 用一个 16 位值保存：低 8 位为上颜色，高 8 位为下颜色。
    private static string FormatColormap(int top, int bottom)
        => ((top & 0xFF) | ((bottom & 0xFF) << 8)).ToString();

    private static string FormatScale(double scale) => $"{scale:0.##} ×";

    /// <summary>一行“标签 + 当前值”，下面是滑块；拖动时值文本随滑块更新。</summary>
    private Slider AddSliderRow(
        string label, double minimum, double maximum, double value, Func<double, string> format, Action<double> onChanged)
    {
        TextBlock valueText = AddRow(label, format(value));

        var slider = new Slider
        {
            Minimum = minimum,
            Maximum = maximum,
            StepFrequency = ScaleStep,
            Value = value,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        slider.ValueChanged += (_, e) =>
        {
            valueText.Text = format(e.NewValue);
            if (!Updating)
            {
                onChanged(e.NewValue);
            }
        };
        Root.Children.Add(slider);
        return slider;
    }

    private void AddMeshCombo()
    {
        AddCombo("Mesh", combo =>
        {
            if (_meshes.Count == 0)
            {
                combo.Items.Add("(no mesh uses this texture)");
                combo.SelectedIndex = 0;
                combo.IsEnabled = false;
                return;
            }

            for (int i = 0; i < _meshes.Count; i++)
            {
                combo.Items.Add($"Mesh {i + 1}");
            }

            // 多于一个网格时提供 “All”；只有一个网格时它等同于 “All”，直接选中它。
            bool hasAll = _meshes.Count > 1;
            int allIndex = _meshes.Count;
            if (hasAll)
            {
                combo.Items.Add("All");
            }

            combo.SelectedIndex = _meshIndex >= 0 && _meshIndex < _meshes.Count ? _meshIndex : (hasAll ? allIndex : 0);
            combo.SelectionChanged += (_, _) =>
            {
                _meshIndex = hasAll && combo.SelectedIndex == allIndex ? -1 : combo.SelectedIndex;
                RenderPreview();
            };
        });
    }

    private void AddPreview()
    {
        var image = new Image
        {
            Stretch = Stretch.Fill,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

        // 画布不小于视口：图片小于视口时居中；大于视口时画布等于图片，可以滚动到边缘。
        var canvas = new Grid();
        canvas.Children.Add(image);

        // 指针事件在画布上处理并标记已处理，内层 ScrollViewer 与外层页面都不会再滚动。
        canvas.PointerWheelChanged += OnPreviewWheel;
        canvas.PointerPressed += OnPreviewPointerPressed;
        canvas.PointerMoved += OnPreviewPointerMoved;
        canvas.PointerReleased += OnPreviewPointerReleased;
        canvas.PointerCaptureLost += (_, _) => _panning = false;

        var scroll = new ScrollViewer
        {
            Height = PreviewHeight,
            Content = canvas,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollMode = ScrollMode.Enabled,
            VerticalScrollMode = ScrollMode.Enabled,
        };
        scroll.SizeChanged += OnPreviewSizeChanged;

        Root.Children.Add(new Border
        {
            Child = scroll,
            BorderThickness = new Thickness(1),
            BorderBrush = (Brush)Application.Current.Resources["DividerStrokeColorDefaultBrush"],
            CornerRadius = new CornerRadius(4),
        });
        _previewImage = image;
        _previewCanvas = canvas;
        _previewScroll = scroll;
        _centerPending = true;
        RenderPreview();
    }

    private void OnPreviewSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_previewScroll is null)
        {
            return;
        }

        _previewScroll.UpdateLayout();
        UpdateCanvasSize();
        if (_centerPending)
        {
            _centerPending = false;
            CenterPreview();
        }
    }

    /// <summary>滚轮缩放：保持光标下的纹素位置不动。</summary>
    private void OnPreviewWheel(object sender, PointerRoutedEventArgs e)
    {
        var scroll = _previewScroll;
        if (scroll is null || Tab is null)
        {
            return;
        }

        int delta = e.GetCurrentPoint(scroll).Properties.MouseWheelDelta;
        e.Handled = true;
        if (delta == 0)
        {
            return;
        }

        double factor = delta > 0 ? WheelZoomFactor : 1 / WheelZoomFactor;
        ZoomPreview(Math.Clamp(_scale * factor, ScaleMinimum, ScaleMaximum), e.GetCurrentPoint(scroll).Position);
    }

    private void OnPreviewPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var scroll = _previewScroll;
        if (scroll is null || !e.Pointer.PointerDeviceType.Equals(PointerDeviceType.Mouse) || !CanPan())
        {
            return;
        }

        _panning = true;
        _panStart = e.GetCurrentPoint(scroll).Position;
        _panOffsetX = scroll.HorizontalOffset;
        _panOffsetY = scroll.VerticalOffset;
        _previewCanvas?.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void OnPreviewPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_panning || _previewScroll is null)
        {
            return;
        }

        Point position = e.GetCurrentPoint(_previewScroll).Position;
        ScrollPreviewTo(_panOffsetX - (position.X - _panStart.X), _panOffsetY - (position.Y - _panStart.Y));
        e.Handled = true;
    }

    private void OnPreviewPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_panning)
        {
            return;
        }

        _panning = false;
        _previewCanvas?.ReleasePointerCapture(e.Pointer);
        e.Handled = true;
    }

    private bool CanPan()
        => _previewCanvas is not null
            && _previewScroll is not null
            && (_previewCanvas.Width > _previewScroll.ViewportWidth + 0.5
                || _previewCanvas.Height > _previewScroll.ViewportHeight + 0.5);

    /// <summary>
    /// 缩放到指定倍率，并保持 <paramref name="anchor"/>（视口坐标）处的纹素位置不动；
    /// anchor 为 null 时以视口中心为锚点。
    /// </summary>
    private void ZoomPreview(double scale, Point? anchor)
    {
        var scroll = _previewScroll;
        if (scroll is null || scale == _scale)
        {
            return;
        }

        var anchorPoint = anchor ?? new Point(scroll.ViewportWidth / 2, scroll.ViewportHeight / 2);
        double textureX = (scroll.HorizontalOffset + anchorPoint.X) / _scale;
        double textureY = (scroll.VerticalOffset + anchorPoint.Y) / _scale;

        SetScale(scale);
        scroll.UpdateLayout();
        ScrollPreviewTo(textureX * scale - anchorPoint.X, textureY * scale - anchorPoint.Y);
    }

    private void SetScale(double scale)
    {
        _scale = scale;

        // 同步滑块时不再回调缩放，避免重复生成位图。
        _syncingScale = true;
        try
        {
            if (_scaleSlider is not null)
            {
                _scaleSlider.Value = scale;
            }
        }
        finally
        {
            _syncingScale = false;
        }

        RenderPreview();
    }

    private void CenterPreview()
    {
        var scroll = _previewScroll;
        if (scroll is null)
        {
            return;
        }

        ScrollPreviewTo(
            (scroll.ExtentWidth - scroll.ViewportWidth) / 2,
            (scroll.ExtentHeight - scroll.ViewportHeight) / 2);
    }

    /// <summary>按画布尺寸限制偏移后滚动；布局尚未完成导致本次未生效时，在下一帧重试一次。</summary>
    private void ScrollPreviewTo(double x, double y)
    {
        var scroll = _previewScroll;
        var canvas = _previewCanvas;
        if (scroll is null || canvas is null)
        {
            return;
        }

        var target = new Point(
            Math.Clamp(x, 0, Math.Max(0, canvas.Width - scroll.ViewportWidth)),
            Math.Clamp(y, 0, Math.Max(0, canvas.Height - scroll.ViewportHeight)));

        if (!scroll.ChangeView(target.X, target.Y, null, true))
        {
            _scrollTarget = target;
            scroll.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                if (_scrollTarget is { } pending && ReferenceEquals(scroll, _previewScroll))
                {
                    _scrollTarget = null;
                    scroll.ChangeView(pending.X, pending.Y, null, true);
                }
            });
        }
    }

    /// <summary>按当前倍率、颜色与 UV 开关重新生成预览位图。</summary>
    private void RenderPreview()
    {
        if (_previewImage is null || Tab is null)
        {
            return;
        }

        var texture = Tab.Document.Textures[_selected];
        List<Vector2>? triangles = _showUv && _meshes.Count > 0 ? CollectTriangles() : null;
        int raster = TexturePreview.GetRasterScale(_scale, texture.Width, texture.Height);
        var bitmap = TexturePreview.Compose(texture, _top, _bottom, triangles, _overlayUv, _antiAlias, raster);

        var source = new WriteableBitmap(bitmap.Width, bitmap.Height);
        using (var stream = source.PixelBuffer.AsStream())
        {
            stream.Write(bitmap.Pixels);
        }

        _previewImage.Source = source;
        _previewImage.Width = texture.Width * _scale;
        _previewImage.Height = texture.Height * _scale;
        UpdateCanvasSize();
    }

    private void UpdateCanvasSize()
    {
        if (_previewCanvas is null || _previewScroll is null || _previewImage is null)
        {
            return;
        }

        _previewCanvas.Width = Math.Max(_previewScroll.ViewportWidth, _previewImage.Width);
        _previewCanvas.Height = Math.Max(_previewScroll.ViewportHeight, _previewImage.Height);
    }

    /// <summary>收集选中网格（-1 为全部）的三角形顶点，纹素坐标，每三个一点。</summary>
    private List<Vector2> CollectTriangles()
    {
        var triangles = new List<Vector2>();
        for (int m = 0; m < _meshes.Count; m++)
        {
            if (_meshIndex >= 0 && m != _meshIndex)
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

    /// <summary>
    /// 找出引用该纹理的网格。皮肤引用按第一个皮肤族解析，与当前选择的皮肤无关。
    /// </summary>
    private IReadOnlyList<(StudioSubModel SubModel, StudioMesh Mesh)> FindMeshes(int textureIndex)
    {
        ArgumentNullException.ThrowIfNull(Tab);
        var document = Tab.Document;
        StudioSkinFamily? family = document.SkinFamilies.Count > 0 ? document.SkinFamilies[0] : null;

        var result = new List<(StudioSubModel, StudioMesh)>();
        foreach (var bodyPart in document.BodyParts)
        {
            foreach (var subModel in bodyPart.SubModels)
            {
                foreach (var mesh in subModel.Meshes)
                {
                    int index = mesh.SkinRef;
                    if (family is not null && (uint)index < (uint)family.TextureIndices.Count)
                    {
                        index = family.TextureIndices[index];
                    }

                    if (index == textureIndex)
                    {
                        result.Add((subModel, mesh));
                    }
                }
            }
        }

        return result;
    }
}

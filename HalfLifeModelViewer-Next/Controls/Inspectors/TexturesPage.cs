using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer_Next.Models;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>
/// Texture 页：列表、名称、属性摘要、标志编辑、玩家颜色，以及贴图视图的倍率与 UV 选项。
/// 贴图画在三维视图上的 <see cref="TextureView"/> 里（与参考项目一致），倍率与 UV 开关由它保存；
/// 标志与名称修改通过撤销栈进入文档。
/// </summary>
internal sealed class TexturesPage : InspectorPageBase
{
    private const double SliderLabelWidth = 120;

    // 控件默认高度 44，会占掉不少纵向空间；滑块本体只有 20 高。
    private const double SliderHeight = 32;

    private ComboBox? _textures;
    private int _detailStart;
    private int _selected;
    private IReadOnlyList<(StudioSubModel SubModel, StudioMesh Mesh)> _meshes = [];
    private Slider? _scaleSlider;
    private bool _syncingScale;

    private TextureView? View => Scene?.TextureView;

    public override void Bind(DocumentTab tab, SceneView scene)
    {
        base.Bind(tab, scene);
        scene.TextureView.ScaleChanged += (_, _) => SyncScaleSlider();
    }

    public override void Refresh()
    {
        ClearContent();
        _textures = null;
        _scaleSlider = null;
        _syncingScale = false;
        if (Tab is null)
        {
            View?.Clear();
            AddRow("Status", "No model open");
            return;
        }

        var textures = Tab.Document.Textures;
        if (textures.Count == 0)
        {
            View?.Clear();
            AddRow("Status", "Model has no textures");
            return;
        }

        // 重建页面时保留当前选择，避免每次编辑后跳回第一张纹理。
        _selected = Math.Clamp(_selected, 0, textures.Count - 1);
        _textures = AddInlineCombo("Texture", combo =>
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
        var view = View;

        while (Root.Children.Count > _detailStart)
        {
            Root.Children.RemoveAt(Root.Children.Count - 1);
        }

        AddNameEditor(texture);
        AddSummary(
            ("Dimensions", $"{texture.Width} × {texture.Height}"),
            ("Source", texture.IsExternal ? "External T.mdl" : "Main File"),
            ("Flags", InspectorFormat.TextureFlags(texture.Flags)),
            ("Pixels", texture.Pixels.Length.ToString()),
            ("Palette", $"{texture.Palette.Length} B"),
            ("Skins", FormatSkinFamilies(texture.Index)));

        AddChecks(CreateTwoColumnGrid(3),
            ("Chrome", texture.Flags.HasFlag(StudioTextureFlags.Chrome), v => SetFlag(StudioTextureFlags.Chrome, v)),
            ("Additive", texture.Flags.HasFlag(StudioTextureFlags.Additive), v => SetFlag(StudioTextureFlags.Additive, v)),
            ("Transparent", texture.Flags.HasFlag(StudioTextureFlags.Masked), v => SetFlag(StudioTextureFlags.Masked, v)),
            ("Flat Shade", texture.Flags.HasFlag(StudioTextureFlags.FlatShade), v => SetFlag(StudioTextureFlags.FlatShade, v)),
            ("Fullbright", texture.Flags.HasFlag(StudioTextureFlags.FullBright), v => SetFlag(StudioTextureFlags.FullBright, v)),
            ("Mipmaps", texture.Flags.HasFlag(StudioTextureFlags.Mipmaps), v => SetFlag(StudioTextureFlags.Mipmaps, v)));

        (int top, int bottom) = Scene?.Colormap ?? (0, 0);
        if (view is not null)
        {
            view.TopColor = top;
            view.BottomColor = bottom;
            view.Show(texture, _meshes);
        }

        AddColormapSliders(top, bottom);

        _scaleSlider = AddSliderRow("Texture Scale", TextureView.ScaleMinimum, TextureView.ScaleMaximum, view?.ScaleFactor ?? 1, FormatScale, v =>
        {
            if (!_syncingScale)
            {
                view?.Zoom(v, null);
            }
        });
        AddUvOptions(view);
    }

    /// <summary>引用该纹理的皮肤族编号；没有时为 None。</summary>
    private string FormatSkinFamilies(int textureIndex)
    {
        ArgumentNullException.ThrowIfNull(Tab);
        var indices = Tab.Document.SkinFamilies
            .Where(family => family.TextureIndices.Contains(textureIndex))
            .Select(family => $"#{family.Index}");
        string text = string.Join(", ", indices);
        return text.Length == 0 ? "None" : text;
    }

    /// <summary>
    /// 一段自动换行的“标签 值”文本，宽度够时一行放两组。
    /// 标签淡色，并与值之间用不换行空格连接，避免标签落在行尾、值落到下一行。
    /// </summary>
    private TextBlock AddSummary(params (string Label, string Value)[] items)
    {
        Brush dim = TextSecondaryBrush;
        var text = new TextBlock
        {
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 18,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        };
        for (int i = 0; i < items.Length; i++)
        {
            if (i > 0)
            {
                text.Inlines.Add(new Run { Text = "   ", Foreground = dim });
            }
            text.Inlines.Add(new Run { Text = items[i].Label + "\u00A0", Foreground = dim });
            text.Inlines.Add(new Run { Text = items[i].Value });
        }

        Root.Children.Add(text);
        return text;
    }

    /// <summary>两列等宽的网格，行距、列距与页面一致。</summary>
    private static Grid CreateTwoColumnGrid(int rows)
    {
        var grid = new Grid { ColumnSpacing = 8, RowSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < rows; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition());
        }
        return grid;
    }

    /// <summary>把复选框按一行两个放入网格后加入页面。</summary>
    private void AddChecks(Grid grid, params (string Label, bool Value, Action<bool> Changed)[] checks)
    {
        for (int i = 0; i < checks.Length; i++)
        {
            CheckBox check = CreateCheck(checks[i].Label, checks[i].Value, checks[i].Changed);
            Grid.SetColumn(check, i % 2);
            Grid.SetRow(check, i / 2);
            grid.Children.Add(check);
        }
        Root.Children.Add(grid);
    }

    private void AddUvOptions(TextureView? view)
    {
        var grid = CreateTwoColumnGrid(2);
        AddChecks(grid,
            ("Show UV Map", view?.ShowUv ?? false, v => SetUvOption(view, () => view!.ShowUv = v)),
            ("Overlay UV Map", view?.OverlayUv ?? false, v => SetUvOption(view, () => view!.OverlayUv = v)),
            ("Anti-Alias Lines", view?.AntiAlias ?? false, v => SetUvOption(view, () => view!.AntiAlias = v)));

        // 第四格放 Mesh 下拉框。
        var mesh = new StackPanel();
        mesh.Children.Add(new TextBlock
        {
            Text = "Mesh",
            FontSize = 12,
            Opacity = 0.65,
            Margin = new Thickness(0, 6, 0, 2),
        });
        mesh.Children.Add(FillMeshCombo(view));
        Grid.SetColumn(mesh, 1);
        Grid.SetRow(mesh, 1);
        grid.Children.Add(mesh);
    }

    private static void SetUvOption(TextureView? view, Action apply)
    {
        if (view is null)
        {
            return;
        }

        apply();
        view.RenderPreview();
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

    private static string FormatScale(double scale) => $"{scale:0.##} ×";

    private void SyncScaleSlider()
    {
        if (_syncingScale || _scaleSlider is null || View is null)
        {
            return;
        }

        _syncingScale = true;
        try
        {
            _scaleSlider.Value = View.ScaleFactor;
        }
        finally
        {
            _syncingScale = false;
        }
    }

    /// <summary>Top/Bottom Color 两个滑块并排：第一行是“标签 当前值”，第二行是滑块。</summary>
    private void AddColormapSliders(int top, int bottom)
    {
        var grid = CreateTwoColumnGrid(2);
        (TextBlock topLabel, Slider topSlider) = CreateSlider("Top Color", 0, 255, top, v => v.ToString("0"), OnTopColorChanged);
        (TextBlock bottomLabel, Slider bottomSlider) = CreateSlider("Bottom Color", 0, 255, bottom, v => v.ToString("0"), OnBottomColorChanged);
        grid.Children.Add(topLabel);
        grid.Children.Add(topSlider);
        Grid.SetRow(topSlider, 1);
        Grid.SetColumn(bottomLabel, 1);
        grid.Children.Add(bottomLabel);
        Grid.SetColumn(bottomSlider, 1);
        Grid.SetRow(bottomSlider, 1);
        grid.Children.Add(bottomSlider);
        Root.Children.Add(grid);
    }

    private void OnTopColorChanged(double value)
    {
        if (View is not null)
        {
            View.TopColor = (int)value;
        }

        ApplyColormap();
    }

    private void OnBottomColorChanged(double value)
    {
        if (View is not null)
        {
            View.BottomColor = (int)value;
        }

        ApplyColormap();
    }

    /// <summary>颜色只影响本标签的视图：重映射三维视图的纹理，并刷新贴图视图。</summary>
    private void ApplyColormap()
    {
        if (Scene is null || View is null)
        {
            return;
        }

        Scene.SetColormap(View.TopColor, View.BottomColor);
        View.RenderPreview();
    }

    /// <summary>一行内放“标签 当前值”与滑块；拖动时值文本随滑块更新。</summary>
    private Slider AddSliderRow(
        string label, double minimum, double maximum, double value, Func<double, string> format, Action<double> onChanged)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SliderLabelWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        (TextBlock labelValue, Slider slider) = CreateSlider(label, minimum, maximum, value, format, onChanged);
        grid.Children.Add(labelValue);
        Grid.SetColumn(slider, 1);
        grid.Children.Add(slider);
        Root.Children.Add(grid);
        return slider;
    }

    /// <summary>滑块与随动的“标签 当前值”文本；调用方决定如何摆放。</summary>
    private (TextBlock Label, Slider Slider) CreateSlider(
        string label, double minimum, double maximum, double value, Func<double, string> format, Action<double> onChanged)
    {
        var labelValue = new TextBlock
        {
            Text = $"{label} {format(value)}",
            FontSize = 12,
            Opacity = 0.65,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var slider = new Slider
        {
            Minimum = minimum,
            Maximum = maximum,
            StepFrequency = 0.1,
            Value = value,
            Height = SliderHeight,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        slider.ValueChanged += (_, e) =>
        {
            labelValue.Text = $"{label} {format(e.NewValue)}";
            if (!Updating)
            {
                onChanged(e.NewValue);
            }
        };
        return (labelValue, slider);
    }

    /// <summary>标签与下拉框并排的一行，标签列宽与键值行一致。</summary>
    private ComboBox AddInlineCombo(string label, Action<ComboBox> initialized)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelColumnWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 12,
            Opacity = 0.65,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var combo = CreateCombo();
        initialized(combo);
        Grid.SetColumn(combo, 1);
        grid.Children.Add(combo);
        Root.Children.Add(grid);
        return combo;
    }

    /// <summary>填充 Mesh 下拉框；页面刷新时保留当前选择。</summary>
    private ComboBox FillMeshCombo(TextureView? view)
    {
        var combo = CreateCombo();
        int meshIndex = view?.MeshIndex ?? -1;
        if (_meshes.Count == 0)
        {
            combo.Items.Add("(none)");
            combo.SelectedIndex = 0;
            combo.IsEnabled = false;
            return combo;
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

        combo.SelectedIndex = meshIndex >= 0 && meshIndex < _meshes.Count ? meshIndex : (hasAll ? allIndex : 0);
        combo.SelectionChanged += (_, _) =>
        {
            if (view is null)
            {
                return;
            }

            view.MeshIndex = hasAll && combo.SelectedIndex == allIndex ? -1 : combo.SelectedIndex;
            view.RenderPreview();
        };
        return combo;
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

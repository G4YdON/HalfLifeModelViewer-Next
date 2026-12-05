using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Core.Textures;
using HalfLifeModelViewer.GUI.Models;
using HalfLifeModelViewer.GUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.System;
using WinRT.Interop;

namespace HalfLifeModelViewer.GUI.Controls.Inspectors;

/// <summary>
/// Texture 页：顶部的 Model / Texture 显示模式切换、列表、名称、属性摘要、标志编辑、
/// 玩家颜色、BMP 导入/导出，以及贴图视图的倍率与 UV 选项。贴图画在三维视图上的
/// <see cref="TextureView"/> 里（与参考项目一致），倍率与 UV 开关由它保存；
/// 标志、名称与导入通过撤销栈进入文档。
/// </summary>
internal sealed class TexturesPage : InspectorPageBase
{
    private const double SliderLabelWidth = 120;

    // 控件默认高度 44，会占掉不少纵向空间；滑块本体只有 20 高。
    private const double SliderHeight = 32;

    // 显示模式：Model 看三维模型本体，Texture 看贴图覆盖层（默认，与之前一致）。
    private const int ModelDisplayMode = 0;
    private const int TextureDisplayMode = 1;

    private ComboBox? _textures;
    private int _detailStart;
    private int _selected;
    private int _displayMode = TextureDisplayMode;
    private IReadOnlyList<(StudioSubModel SubModel, StudioMesh Mesh)> _meshes = [];
    private Slider? _scaleSlider;
    private bool _syncingScale;

    // 就地回填所需的控件引用：文档变化时只改这些控件的值，不重建页面。
    private readonly Dictionary<StudioTextureFlags, CheckBox> _flagChecks = [];
    private TextBlock? _flagsValue;
    private TextBox? _nameBox;
    private bool _syncingCombo;
    private int _builtCount = -1;
    private string _builtName = string.Empty;
    private int _builtWidth;
    private int _builtHeight;
    private ReadOnlyMemory<byte> _builtPixels;
    private ReadOnlyMemory<byte> _builtPalette;
    private string _builtSkins = string.Empty;

    private TextureView? View => Scene?.TextureView;

    public override void Bind(DocumentTab tab, SceneView scene)
    {
        base.Bind(tab, scene);
        scene.TextureView.ScaleChanged += (_, _) => SyncScaleSlider();
    }

    public override void Refresh()
    {
        // 三维视图显示模型还是贴图由本页的模式控件决定；离开本页时由 DocumentView 关闭。
        ApplyDisplayMode();

        // 尽量就地回填：整页重建会重新加载每个复选框，勾选一个标志时其余标志的
        // 勾选动画也会跟着重播一遍，贴图视图还会被重置回居中位置。
        if (SyncInPlace())
        {
            return;
        }

        Build();
    }

    private void Build()
    {
        ClearContent();
        _textures = null;
        _scaleSlider = null;
        _syncingScale = false;
        _flagChecks.Clear();
        _flagsValue = null;
        _nameBox = null;
        _builtCount = -1;
        _builtName = string.Empty;
        _builtWidth = 0;
        _builtHeight = 0;
        _builtPixels = default;
        _builtPalette = default;
        _builtSkins = string.Empty;
        if (Tab is null)
        {
            View?.Clear();
            AddRow(Strings.Get("Common_Status"), Strings.Get("Common_NoModelOpen"));
            return;
        }

        var textures = Tab.Document.Textures;
        if (textures.Count == 0)
        {
            View?.Clear();
            AddRow(Strings.Get("Common_Status"), Strings.Get("Texture_NoTextures"));
            return;
        }

        // 顶部：切换三维视图显示模型还是贴图。
        AddDisplayModeSelector();

        // 重建页面时保留当前选择，避免每次编辑后跳回第一张纹理。
        _selected = Math.Clamp(_selected, 0, textures.Count - 1);
        _textures = AddInlineCombo(Strings.Get("Texture_Selector"), combo =>
        {
            for (int i = 0; i < textures.Count; i++)
            {
                combo.Items.Add($"{i}: {textures[i].Name}");
            }
            combo.SelectedIndex = _selected;
            combo.SelectionChanged += (_, _) => OnTextureSelected(combo);
        });
        _detailStart = Root.Children.Count;
        ShowTexture();
    }

    /// <summary>页面顶部的显示模式控件：Model（三维模型）与 Texture（贴图覆盖层）。</summary>
    private void AddDisplayModeSelector()
    {
        var selector = new SegmentedControl(Strings.Get("Texture_ModeModel"), Strings.Get("Texture_ModeTexture"))
        {
            Margin = new Thickness(0, 0, 0, 4),
        };

        // 与信息栏同宽：两段等分整行，而不是按文字宽度挤在左边。
        selector.StretchToWidth();
        selector.Select(_displayMode);
        selector.SelectionChanged += (_, _) =>
        {
            if (Updating || selector.SelectedIndex < 0)
            {
                return;
            }

            _displayMode = selector.SelectedIndex;
            ApplyDisplayMode();
        };

        Root.Children.Add(selector);
    }

    /// <summary>
    /// 按当前显示模式切换三维视图：Model 显示模型本体，Texture 显示贴图覆盖层。
    /// 贴图覆盖层被清空后（切到 Model、离开本页）再由这里重新填上当前纹理。
    /// </summary>
    private void ApplyDisplayMode()
    {
        bool textureMode = _displayMode != ModelDisplayMode;
        if (Scene is not null)
        {
            Scene.TextureViewActive = textureMode;
        }

        if (textureMode)
        {
            ShowSelectedTexture();
        }
    }

    /// <summary>在贴图视图里显示当前选中的纹理；已经显示同一张时不重复居中。</summary>
    private void ShowSelectedTexture()
    {
        if (Tab is null || View is null)
        {
            return;
        }

        var textures = Tab.Document.Textures;
        if (_selected < 0 || _selected >= textures.Count)
        {
            return;
        }

        var texture = textures[_selected];
        if (ReferenceEquals(View.Texture, texture))
        {
            return;
        }

        _meshes = FindMeshes(texture.Index);
        (int top, int bottom) = Scene?.Colormap ?? (View.TopColor, View.BottomColor);
        View.TopColor = top;
        View.BottomColor = bottom;
        View.Show(texture, _meshes);
    }

    private void OnTextureSelected(ComboBox combo)
    {
        // 就地改写列表项文字时会短暂重置选择，这里忽略这类通知。
        if (_syncingCombo || combo.SelectedIndex < 0)
        {
            return;
        }

        _selected = combo.SelectedIndex;
        ShowTexture();
    }

    /// <summary>
    /// 文档变化后按现有控件就地回填。只有页面结构本身变了（纹理数量、皮肤族引用）
    /// 才需要重建，其余情况都走这里。
    /// </summary>
    private bool SyncInPlace()
    {
        if (Tab is null || _textures is null || View is null || _flagsValue is null || _nameBox is null || _flagChecks.Count == 0)
        {
            return false;
        }

        var textures = Tab.Document.Textures;
        if (_selected < 0 || _selected >= textures.Count || _builtCount != textures.Count || _textures.Items.Count != textures.Count)
        {
            return false;
        }

        var texture = textures[_selected];

        // 导入纹理可能改尺寸或替换像素/调色板：就地回填会留下旧预览与旧尺寸，必须重建。
        if (texture.Width != _builtWidth || texture.Height != _builtHeight
            || !texture.Pixels.Equals(_builtPixels) || !texture.Palette.Equals(_builtPalette))
        {
            return false;
        }

        string skins = FormatSkinFamilies(texture.Index);
        if (skins != _builtSkins)
        {
            // 皮肤族引用变了，行文本需要重新排布。
            return false;
        }

        SyncName(texture);
        SyncFlags(texture);

        // 离开 Textures 页或切到 Model 模式时贴图视图会被清空，回到贴图模式时要重新显示。
        ShowSelectedTexture();

        return true;
    }

    /// <summary>同步纹理名：列表项文字与名称输入框。名称没变时不动输入框，保留尚未提交的编辑。</summary>
    private void SyncName(StudioTexture texture)
    {
        if (texture.Name == _builtName)
        {
            return;
        }

        _builtName = texture.Name;

        if (_textures is not null && _selected < _textures.Items.Count)
        {
            string item = $"{_selected}: {texture.Name}";
            if (!Equals(_textures.Items[_selected], item))
            {
                int index = _textures.SelectedIndex;
                _syncingCombo = true;
                try
                {
                    _textures.Items[_selected] = item;
                    if (_textures.SelectedIndex != index)
                    {
                        _textures.SelectedIndex = index;
                    }
                }
                finally
                {
                    _syncingCombo = false;
                }
            }
        }

        if (_nameBox is not null && _nameBox.FocusState == FocusState.Unfocused)
        {
            _nameBox.Text = texture.Name;
        }
    }

    /// <summary>同步标志摘要与各复选框。程序赋值不会触发 Click，因此不会反向执行命令。</summary>
    private void SyncFlags(StudioTexture texture)
    {
        if (_flagsValue is not null)
        {
            string summary = InspectorFormat.TextureFlags(texture.Flags);
            if (_flagsValue.Text != summary)
            {
                _flagsValue.Text = summary;
            }
        }

        foreach ((StudioTextureFlags flag, CheckBox check) in _flagChecks)
        {
            bool value = texture.Flags.HasFlag(flag);
            if (check.IsChecked != value)
            {
                check.IsChecked = value;
            }
        }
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

        _flagChecks.Clear();
        _builtCount = Tab.Document.Textures.Count;
        _builtName = texture.Name;
        _builtWidth = texture.Width;
        _builtHeight = texture.Height;
        _builtPixels = texture.Pixels;
        _builtPalette = texture.Palette;
        _builtSkins = FormatSkinFamilies(texture.Index);

        _nameBox = AddNameEditor(texture);
        AddTextureFileButtons();

        // 每种信息独占一行，标签列与其它信息页对齐。
        AddRow(Strings.Get("Texture_Dimensions"), $"{texture.Width} × {texture.Height}");
        AddRow(Strings.Get("Texture_Source"), texture.IsExternal ? Strings.Get("Texture_External") : Strings.Get("Texture_MainFile"));
        _flagsValue = AddRow(Strings.Get("Common_Flags"), InspectorFormat.TextureFlags(texture.Flags));
        AddRow(Strings.Get("Texture_Pixels"), texture.Pixels.Length.ToString());
        AddRow(Strings.Get("Texture_Palette"), $"{texture.Palette.Length} B");
        AddRow(Strings.Get("Texture_Skins"), _builtSkins);

        AddFlagChecks(texture, CreateTwoColumnGrid(3));

        (int top, int bottom) = Scene?.Colormap ?? (0, 0);
        if (view is not null)
        {
            view.TopColor = top;
            view.BottomColor = bottom;
            view.Show(texture, _meshes);
        }

        AddColormapSliders(top, bottom);

        _scaleSlider = AddSliderRow(Strings.Get("Texture_Scale"), TextureView.ScaleMinimum, TextureView.ScaleMaximum, view?.ScaleFactor ?? 1, FormatScale, v =>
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
        return text.Length == 0 ? Strings.Get("Common_None") : text;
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

    /// <summary>把标志复选框按一行两个放入网格后加入页面，并记录引用供就地回填。</summary>
    private void AddFlagChecks(StudioTexture texture, Grid grid)
    {
        (StudioTextureFlags Flag, string Label)[] checks =
        [
            (StudioTextureFlags.Chrome, Strings.Get("TextureFlag_Chrome")),
            (StudioTextureFlags.Additive, Strings.Get("TextureFlag_Additive")),
            (StudioTextureFlags.Masked, Strings.Get("TextureFlag_Transparent")),
            (StudioTextureFlags.FlatShade, Strings.Get("TextureFlag_FlatShade")),
            (StudioTextureFlags.FullBright, Strings.Get("TextureFlag_Fullbright")),
            (StudioTextureFlags.Mipmaps, Strings.Get("TextureFlag_Mipmaps")),
        ];

        for (int i = 0; i < checks.Length; i++)
        {
            (StudioTextureFlags flag, string label) = checks[i];
            CheckBox check = CreateCheck(label, texture.Flags.HasFlag(flag), v => SetFlag(flag, v));
            Grid.SetColumn(check, i % 2);
            Grid.SetRow(check, i / 2);
            grid.Children.Add(check);
            _flagChecks[flag] = check;
        }

        Root.Children.Add(grid);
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
            (Strings.Get("Texture_ShowUv"), view?.ShowUv ?? false, v => SetUvOption(view, () => view!.ShowUv = v)),
            (Strings.Get("Texture_OverlayUv"), view?.OverlayUv ?? false, v => SetUvOption(view, () => view!.OverlayUv = v)),
            (Strings.Get("Texture_AntiAlias"), view?.AntiAlias ?? false, v => SetUvOption(view, () => view!.AntiAlias = v)));

        // 第四格放 Mesh 下拉框。
        var mesh = new StackPanel();
        mesh.Children.Add(new TextBlock
        {
            Text = Strings.Get("Texture_Mesh"),
            FontSize = BodyFontSize,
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

    /// <summary>纹理名输入框；返回引用，供就地回填时判断是否需要改写文本。</summary>
    private TextBox AddNameEditor(StudioTexture texture)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelColumnWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new TextBlock
        {
            Text = Strings.Get("Common_Name"),
            FontSize = BodyFontSize,
            Opacity = 0.65,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var box = new TextBox { Text = texture.Name, FontSize = BodyFontSize, HorizontalAlignment = HorizontalAlignment.Stretch };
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
        return box;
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

    /// <summary>导入/导出按钮：单张与批量。文件选择器需要主窗口的 HWND。</summary>
    private void AddTextureFileButtons()
    {
        var grid = CreateTwoColumnGrid(2);
        (string Label, Func<Task> Action)[] actions =
        [
            (Strings.Get("Texture_Import"), ImportTextureAsync),
            (Strings.Get("Texture_Export"), ExportTextureAsync),
            (Strings.Get("Texture_ImportAll"), ImportAllTexturesAsync),
            (Strings.Get("Texture_ExportAll"), ExportAllTexturesAsync),
        ];

        for (int i = 0; i < actions.Length; i++)
        {
            var button = new Button
            {
                Content = actions[i].Label,
                FontSize = BodyFontSize,
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            // for 循环变量只有一份，先复制到局部变量再捕获，否则回调里会越界。
            Func<Task> action = actions[i].Action;
            button.Click += async (_, _) => await action();
            Grid.SetColumn(button, i % 2);
            Grid.SetRow(button, i / 2);
            grid.Children.Add(button);
        }

        Root.Children.Add(grid);
    }

    private async Task ImportTextureAsync()
    {
        if (Tab is null || App.Shell is null)
        {
            return;
        }

        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add(".bmp");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.Shell));

        StorageFile? file = await PickAsync(() => picker.PickSingleFileAsync().AsTask());
        if (file is null)
        {
            return;
        }

        try
        {
            ImportTextureFile(file.Path, _selected);
            Report(Strings.Format("Texture_ImportedFile", _selected, Path.GetFileName(file.Path)));
        }
        catch (Exception ex) when (IsTextureIoError(ex))
        {
            Report(Strings.Format("Texture_ImportFailed", ex.Message), 8000);
        }
    }

    private async Task ExportTextureAsync()
    {
        if (Tab is null || App.Shell is null)
        {
            return;
        }

        var texture = Tab.Document.Textures[_selected];
        var picker = new FileSavePicker { SuggestedFileName = FileNameFor(texture) };
        picker.FileTypeChoices.Add(Strings.Get("Texture_BmpImage"), new List<string> { ".bmp" });
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.Shell));

        StorageFile? file = await PickAsync(() => picker.PickSaveFileAsync().AsTask());
        if (file is null)
        {
            return;
        }

        try
        {
            BmpFile.Save(file.Path, ToBitmap(texture));
            Report(Strings.Format("Texture_ExportedFile", Path.GetFileName(file.Path)));
        }
        catch (Exception ex) when (IsTextureIoError(ex))
        {
            Report(Strings.Format("Texture_ExportFailed", ex.Message), 8000);
        }
    }

    private async Task ImportAllTexturesAsync()
    {
        if (Tab is null || App.Shell is null)
        {
            return;
        }

        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.Shell));

        StorageFolder? folder = await PickAsync(() => picker.PickSingleFolderAsync().AsTask());
        if (folder is null || string.IsNullOrEmpty(folder.Path))
        {
            return;
        }

        // 按“纹理名”查找同名 BMP；扩展名大小写不敏感。只导入找到的文件，其余保持原样。
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in Directory.EnumerateFiles(folder.Path, "*.bmp"))
        {
            files[Path.GetFileNameWithoutExtension(path)] = path;
        }

        int imported = 0;
        var failures = new List<string>();

        for (int i = 0; i < Tab.Document.Textures.Count; i++)
        {
            string name = Tab.Document.Textures[i].Name;
            if (!files.TryGetValue(name, out string? path))
            {
                continue;
            }

            try
            {
                ImportTextureFile(path, i);
                imported++;
            }
            catch (Exception ex) when (IsTextureIoError(ex))
            {
                failures.Add(Strings.Format("Texture_ImportFailureItem", i, Path.GetFileName(path), ex.Message));
            }
        }

        if (failures.Count > 0)
        {
            Report(
                Strings.Format("Texture_ImportedMany", imported, failures.Count, failures[0]), 8000);
        }
        else
        {
            Report(Strings.Format("Texture_ImportedFrom", imported, Path.GetFileName(folder.Path)));
        }
    }

    private async Task ExportAllTexturesAsync()
    {
        if (Tab is null || App.Shell is null)
        {
            return;
        }

        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.Shell));

        StorageFolder? folder = await PickAsync(() => picker.PickSingleFolderAsync().AsTask());
        if (folder is null || string.IsNullOrEmpty(folder.Path))
        {
            return;
        }

        int exported = 0;
        var failures = new List<string>();

        foreach (StudioTexture texture in Tab.Document.Textures)
        {
            try
            {
                string path = Path.Combine(folder.Path, FileNameFor(texture) + ".bmp");
                BmpFile.Save(path, ToBitmap(texture));
                exported++;
            }
            catch (Exception ex) when (IsTextureIoError(ex))
            {
                failures.Add(Strings.Format("Texture_ExportFailureItem", texture.Index, ex.Message));
            }
        }

        if (failures.Count > 0)
        {
            Report(Strings.Format("Texture_ExportedMany", exported, failures.Count, failures[0]), 8000);
        }
        else
        {
            Report(Strings.Format("Texture_ExportedTo", exported, Path.GetFileName(folder.Path)));
        }
    }

    /// <summary>读取一张 BMP 并作为纹理导入；尺寸变化与多皮肤族冲突时抛出说明性异常。</summary>
    private void ImportTextureFile(string path, int textureIndex)
    {
        if (Tab is null)
        {
            throw new InvalidOperationException(Strings.Get("Error_NoModelOpen"));
        }

        IndexedBitmap image = BmpFile.Load(path);
        StudioTexture texture = Tab.Document.Textures[textureIndex];

        if ((image.Width != texture.Width || image.Height != texture.Height)
            && !ImportTextureCommand.CanResize(Tab.Document, textureIndex))
        {
            throw new InvalidOperationException(
                Strings.Format("Texture_Conflict", texture.Name, texture.Width, texture.Height));
        }

        Tab.Undo.Execute(new ImportTextureCommand(textureIndex, image));
    }

    private static IndexedBitmap ToBitmap(StudioTexture texture)
    {
        int pixelCount = texture.Width * texture.Height;
        if (texture.Width <= 0 || texture.Height <= 0
            || texture.Pixels.Length < pixelCount
            || texture.Palette.Length < IndexedBitmap.PaletteSize)
        {
            throw new InvalidOperationException(Strings.Format("Texture_Incomplete", texture.Index));
        }

        return new IndexedBitmap(
            texture.Width,
            texture.Height,
            texture.Pixels.Span[..pixelCount].ToArray(),
            texture.Palette.Span[..IndexedBitmap.PaletteSize].ToArray());
    }

    private static string FileNameFor(StudioTexture texture)
    {
        string name = string.IsNullOrWhiteSpace(texture.Name) ? $"texture_{texture.Index}" : texture.Name;
        foreach (char invalid in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(invalid, '_');
        }

        return name;
    }

    /// <summary>打开文件选择器；对话框本身失败时给出提示而不是抛到 UI 线程。</summary>
    private static async Task<T?> PickAsync<T>(Func<Task<T>> pick)
        where T : class
    {
        try
        {
            return await pick();
        }
        catch (Exception ex)
        {
            Report(Strings.Format("Texture_FileDialogFailed", ex.Message), 8000);
            return null;
        }
    }

    private static bool IsTextureIoError(Exception ex)
        => ex is IOException or InvalidDataException or InvalidOperationException
            or ArgumentException or UnauthorizedAccessException;

    private static void Report(string message, int holdMilliseconds = 5000)
        => App.Shell?.ReportStatus(message, holdMilliseconds);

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
        (TextBlock topLabel, Slider topSlider) = CreateSlider(Strings.Get("Texture_TopColor"), 0, 255, top, v => v.ToString("0"), OnTopColorChanged);
        (TextBlock bottomLabel, Slider bottomSlider) = CreateSlider(Strings.Get("Texture_BottomColor"), 0, 255, bottom, v => v.ToString("0"), OnBottomColorChanged);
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
            FontSize = BodyFontSize,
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
            FontSize = BodyFontSize,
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
            combo.Items.Add(Strings.Get("Texture_MeshNone"));
            combo.SelectedIndex = 0;
            combo.IsEnabled = false;
            return combo;
        }

        for (int i = 0; i < _meshes.Count; i++)
        {
            combo.Items.Add(Strings.Format("Texture_MeshItem", i + 1));
        }

        // 多于一个网格时提供 “All”；只有一个网格时它等同于 “All”，直接选中它。
        bool hasAll = _meshes.Count > 1;
        int allIndex = _meshes.Count;
        if (hasAll)
        {
            combo.Items.Add(Strings.Get("Texture_All"));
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

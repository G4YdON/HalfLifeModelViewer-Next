using System.Globalization;
using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Rendering;
using HalfLifeModelViewer.GUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer.GUI.Controls.Inspectors;

/// <summary>
/// Hitbox 列表：显示全部或单独选中一个，查看 Bone、最小/最大与 QC 串，并编辑 Hitgroup。
/// 详情区只构建一次：没有选中条目时控件仍然显示，只是空白并禁用，
/// 与 Attachments / Bone Controllers 页的布局一致。文档变化时只回填数值。
/// </summary>
internal sealed partial class HitboxesPage : InspectorPageBase
{
    private CheckBox? _showAll;
    private CheckBox? _selectable;
    private ComboBox? _hitboxes;
    private int _builtSelection = -1;
    private bool _syncing;

    private TextBlock? _indexText;
    private TextBlock? _boneText;
    private NumberBox? _hitgroup;
    private TextBlock? _hitgroupName;
    private TextBlock? _minimumText;
    private TextBlock? _maximumText;
    private TextBlock? _qcText;

    public override void Refresh()
    {
        if (Tab is null)
        {
            Rebuild(Strings.Get("Common_NoModelOpen"));
            return;
        }

        var hitboxes = Tab.Document.Hitboxes;
        if (hitboxes.Count == 0)
        {
            Rebuild(Strings.Get("Hitboxes_NoHitboxes"));
            return;
        }

        var settings = Scene?.Settings ?? RenderSettings.CreateDefault();

        if (_showAll is null || _hitboxes is null || _hitboxes.Items.Count != hitboxes.Count + 1)
        {
            Build(hitboxes, settings);
        }

        SyncSettings(settings);
        SyncValues();
    }

    private void Build(IReadOnlyList<StudioHitbox> hitboxes, RenderSettings settings)
    {
        ClearContent();
        _builtSelection = -1;
        _indexText = null;
        _boneText = null;
        _hitgroup = null;
        _hitgroupName = null;
        _minimumText = null;
        _maximumText = null;
        _qcText = null;

        _showAll = CreateCheck(Strings.Get("Common_ShowAll"), settings.ShowHitboxes, v => Write(s => s with { ShowHitboxes = v }));

        _selectable = CreateCheck(Strings.Get("Common_Selectable"), Scene?.CanPickHitboxes == true, v =>
        {
            if (Scene is not null)
            {
                Scene.CanPickHitboxes = v;
            }
        });
        AddCheckRow(_showAll, _selectable);

        var names = new string[hitboxes.Count];
        for (int i = 0; i < hitboxes.Count; i++)
        {
            names[i] = $"{i}: {BoneName(hitboxes[i])}";
        }

        _hitboxes = AddEntrySelector(Strings.Get("Hitboxes_Selector"), names, settings.SelectedHitbox, index =>
        {
            Write(s => s with { SelectedHitbox = index });
            SyncDetails(index);
        });

        // 详情区固定构建一次：没有选中条目时显示空白并禁用，而不是换成一行提示。
        AddSection(Strings.Get("Common_Properties"));
        _indexText = AddRow(Strings.Get("Common_Index"), string.Empty);
        _boneText = AddRow(Strings.Get("Common_Bone"), string.Empty);
        AddHitgroupEditor();
        _hitgroupName = AddRow(Strings.Get("Hitboxes_HitgroupName"), string.Empty);
        _minimumText = AddRow(Strings.Get("Hitboxes_Minimum"), string.Empty);
        _maximumText = AddRow(Strings.Get("Hitboxes_Maximum"), string.Empty);

        AddSection(Strings.Get("Common_QC"));
        _qcText = AddRow(Strings.Get("Common_QCString"), string.Empty);

        SyncDetails(settings.SelectedHitbox);
    }

    /// <summary>Hitgroup 编辑行：标签列 + 数值框，写法与 Sequences 页的事件字段一致。</summary>
    private void AddHitgroupEditor()
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelColumnWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new TextBlock
        {
            Text = Strings.Get("Hitboxes_Hitgroup"),
            FontSize = BodyFontSize,
            Opacity = 0.65,
            VerticalAlignment = VerticalAlignment.Center,
        });

        _hitgroup = new NumberBox
        {
            FontSize = BodyFontSize,
            Minimum = 0,
            Maximum = int.MaxValue,
            SmallChange = 1,
            LargeChange = 10,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Value = 0,
        };
        _hitgroup.ValueChanged += (_, _) => CommitHitgroup();
        Grid.SetColumn(_hitgroup, 1);
        grid.Children.Add(_hitgroup);

        Root.Children.Add(grid);
    }

    /// <summary>回填选中项与详情；没有选中条目时清空并禁用详情控件。</summary>
    private void SyncDetails(int? index)
    {
        var hitboxes = Tab?.Document.Hitboxes;
        bool enabled = hitboxes is not null
            && index is int value
            && (uint)value < (uint)hitboxes.Count;

        _builtSelection = enabled ? index!.Value : -1;

        SetDetailsEnabled(enabled);

        _syncing = true;
        try
        {
            if (!enabled)
            {
                _indexText!.Text = string.Empty;
                _boneText!.Text = string.Empty;
                _hitgroup!.Value = 0;
                _hitgroupName!.Text = string.Empty;
                _minimumText!.Text = string.Empty;
                _maximumText!.Text = string.Empty;
                _qcText!.Text = string.Empty;
                return;
            }

            StudioHitbox hitbox = hitboxes![_builtSelection];
            _indexText!.Text = hitbox.Index.ToString(CultureInfo.InvariantCulture);
            _boneText!.Text = BoneName(hitbox);
            _hitgroup!.Value = hitbox.Group;
            _hitgroupName!.Text = InspectorFormat.HitgroupName(hitbox.Group);
            _minimumText!.Text = InspectorFormat.Vector(hitbox.Min);
            _maximumText!.Text = InspectorFormat.Vector(hitbox.Max);
            _qcText!.Text = InspectorFormat.HitboxQc(hitbox);
        }
        finally
        {
            _syncing = false;
        }
    }

    private void SetDetailsEnabled(bool enabled)
    {
        if (_indexText is null || _boneText is null || _hitgroup is null || _hitgroupName is null
            || _minimumText is null || _maximumText is null || _qcText is null)
        {
            return;
        }

        // TextBlock 没有 IsEnabled，用透明度表现禁用状态；数值框保持真正的禁用。
        double opacity = enabled ? 1 : 0.4;
        _indexText.Opacity = opacity;
        _boneText.Opacity = opacity;
        _hitgroupName.Opacity = opacity;
        _minimumText.Opacity = opacity;
        _maximumText.Opacity = opacity;
        _qcText.Opacity = opacity;
        _hitgroup.IsEnabled = enabled;
    }

    /// <summary>回填 Show All、选中项；选中项变化时重建详情内容。</summary>
    private void SyncSettings(RenderSettings settings)
    {
        if (_showAll is not null && _showAll.IsChecked != settings.ShowHitboxes)
        {
            _showAll.IsChecked = settings.ShowHitboxes;
        }

        bool selectable = Scene?.CanPickHitboxes == true;
        if (_selectable is not null && _selectable.IsChecked != selectable)
        {
            _selectable.IsChecked = selectable;
        }

        if (_hitboxes is null)
        {
            return;
        }

        int wanted = settings.SelectedHitbox is int selected && selected >= 0 && selected < _hitboxes.Items.Count - 1
            ? selected + 1
            : 0;

        if (_hitboxes.SelectedIndex != wanted)
        {
            // 程序改动下拉框时基类回调会再写一次设置；用 Updating 挡掉，之后手动回填详情。
            EnterUpdating();
            _syncing = true;
            try
            {
                _hitboxes.SelectedIndex = wanted;
            }
            finally
            {
                _syncing = false;
                LeaveUpdating();
            }

            SyncDetails(settings.SelectedHitbox);
        }
    }

    /// <summary>文档变化后回填当前详情，避免编辑 Hitgroup 后文本与 QC 串过期。</summary>
    private void SyncValues()
    {
        if (Tab is null || _builtSelection < 0)
        {
            return;
        }

        var hitboxes = Tab.Document.Hitboxes;
        if ((uint)_builtSelection >= (uint)hitboxes.Count)
        {
            return;
        }

        StudioHitbox hitbox = hitboxes[_builtSelection];

        if (_hitgroupName is not null)
        {
            string name = InspectorFormat.HitgroupName(hitbox.Group);
            if (_hitgroupName.Text != name)
            {
                _hitgroupName.Text = name;
            }
        }

        if (_qcText is not null)
        {
            string qc = InspectorFormat.HitboxQc(hitbox);
            if (_qcText.Text != qc)
            {
                _qcText.Text = qc;
            }
        }

        if (_hitgroup is not null && _hitgroup.FocusState == FocusState.Unfocused && _hitgroup.Value != hitbox.Group)
        {
            _syncing = true;
            try
            {
                _hitgroup.Value = hitbox.Group;
            }
            finally
            {
                _syncing = false;
            }
        }
    }

    /// <summary>把数值框的值提交成一条撤销命令；无效或未变化时退回文档里的值。</summary>
    private void CommitHitgroup()
    {
        if (_syncing || Updating || _hitgroup is null || Tab is null || _builtSelection < 0)
        {
            return;
        }

        var hitboxes = Tab.Document.Hitboxes;
        if ((uint)_builtSelection >= (uint)hitboxes.Count)
        {
            return;
        }

        StudioHitbox hitbox = hitboxes[_builtSelection];
        double raw = _hitgroup.Value;

        if (double.IsNaN(raw) || raw < 0)
        {
            SyncValues();
            return;
        }

        int group = (int)Math.Round(raw);

        // 取整后可能与输入框里的值不同（例如输入 2.5），先让控件显示取整后的值。
        if (_hitgroup.Value != group)
        {
            _syncing = true;
            try
            {
                _hitgroup.Value = group;
            }
            finally
            {
                _syncing = false;
            }
        }

        if (group == hitbox.Group)
        {
            return;
        }

        Tab.Undo.Execute(new SetHitboxGroupCommand(_builtSelection, group));
    }

    private static string BoneName(StudioHitbox hitbox)
        => hitbox.Bone?.Name ?? hitbox.BoneIndex.ToString(CultureInfo.InvariantCulture);

    private void Rebuild(string message)
    {
        ClearContent();
        _showAll = null;
        _selectable = null;
        _hitboxes = null;
        _builtSelection = -1;
        _indexText = null;
        _boneText = null;
        _hitgroup = null;
        _hitgroupName = null;
        _minimumText = null;
        _maximumText = null;
        _qcText = null;
        AddRow(Strings.Get("Common_Status"), message);
    }

    private void Write(Func<RenderSettings, RenderSettings> update)
    {
        if (!Updating && Scene is not null)
        {
            Scene.Settings = update(Scene.Settings);
        }
    }
}

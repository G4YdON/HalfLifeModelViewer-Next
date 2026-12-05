using System.Globalization;
using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Rendering;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>
/// Hitbox 列表：显示全部或单独选中一个，查看 Bone、最小/最大与 QC 串，并编辑 Hitgroup。
/// 页面结构只构建一次，文档变化时只回填数值，避免输入框失焦或滚动位置跳动。
/// </summary>
internal sealed class HitboxesPage : InspectorPageBase
{
    private CheckBox? _showAll;
    private CheckBox? _selectable;
    private ComboBox? _hitboxes;
    private int _detailStart;
    private int _builtSelection = -1;

    private NumberBox? _hitgroup;
    private TextBlock? _hitgroupName;
    private TextBlock? _qcText;
    private bool _syncing;

    public override void Refresh()
    {
        if (Tab is null)
        {
            Rebuild("No model open");
            return;
        }

        var hitboxes = Tab.Document.Hitboxes;
        if (hitboxes.Count == 0)
        {
            Rebuild("Model has no hitboxes");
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
        _detailStart = 0;
        _builtSelection = -1;
        _hitgroup = null;
        _hitgroupName = null;
        _qcText = null;

        _showAll = AddCheck("Show All", settings.ShowHitboxes, v => Write(s => s with { ShowHitboxes = v }));

        _selectable = AddCheck("Selectable", Scene?.CanPickHitboxes == true, v =>
        {
            if (Scene is not null)
            {
                Scene.CanPickHitboxes = v;
            }
        });

        var names = new string[hitboxes.Count];
        for (int i = 0; i < hitboxes.Count; i++)
        {
            names[i] = $"#{i}: {BoneName(hitboxes[i])}";
        }

        _hitboxes = AddEntrySelector("Hitbox", names, settings.SelectedHitbox, index =>
        {
            Write(s => s with { SelectedHitbox = index });
            ShowHitbox(index);
        });

        _detailStart = Root.Children.Count;
        ShowHitbox(settings.SelectedHitbox);
    }

    /// <summary>重建详情区；只在切换选中项或页面重建时调用。</summary>
    private void ShowHitbox(int? index)
    {
        while (Root.Children.Count > _detailStart)
        {
            Root.Children.RemoveAt(Root.Children.Count - 1);
        }

        _hitgroup = null;
        _hitgroupName = null;
        _qcText = null;
        _builtSelection = -1;

        if (Tab is null)
        {
            return;
        }

        var hitboxes = Tab.Document.Hitboxes;
        if (index is not int value || (uint)value >= (uint)hitboxes.Count)
        {
            AddRow("Status", "Select a hitbox to inspect");
            return;
        }

        _builtSelection = value;
        var hitbox = hitboxes[value];

        AddSection("Properties");
        AddRow("Index", hitbox.Index.ToString(CultureInfo.InvariantCulture));
        AddRow("Bone", BoneName(hitbox));
        AddHitgroupEditor(hitbox);
        _hitgroupName = AddRow("Hitgroup Name", InspectorFormat.HitgroupName(hitbox.Group));
        AddRow("Minimum", InspectorFormat.Vector(hitbox.Min));
        AddRow("Maximum", InspectorFormat.Vector(hitbox.Max));

        AddSection("QC");
        _qcText = AddRow("QC String", InspectorFormat.HitboxQc(hitbox));
    }

    /// <summary>Hitgroup 编辑行：标签列 + 数值框，写法与 Sequences 页的事件字段一致。</summary>
    private void AddHitgroupEditor(StudioHitbox hitbox)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelColumnWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new TextBlock
        {
            Text = "Hitgroup",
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
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Value = hitbox.Group,
        };
        _hitgroup.ValueChanged += (_, _) => CommitHitgroup();
        Grid.SetColumn(_hitgroup, 1);
        grid.Children.Add(_hitgroup);

        Root.Children.Add(grid);
    }

    /// <summary>回填 Show All、选中项与详情里的可编辑/联动字段。</summary>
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
            // 程序改动下拉框时基类回调会再写一次设置；用 Updating 挡掉，之后手动重建详情区。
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

            ShowHitbox(settings.SelectedHitbox);
        }
    }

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

        var hitbox = hitboxes[_builtSelection];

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
        _hitboxes = null;
        _detailStart = 0;
        _builtSelection = -1;
        _hitgroup = null;
        _hitgroupName = null;
        _qcText = null;
        AddRow("Status", message);
    }

    private void Write(Func<RenderSettings, RenderSettings> update)
    {
        if (!Updating && Scene is not null)
        {
            Scene.Settings = update(Scene.Settings);
        }
    }
}

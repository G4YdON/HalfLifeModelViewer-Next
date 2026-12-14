using System.Globalization;
using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.GUI.Models;
using HalfLifeModelViewer.GUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.System;

namespace HalfLifeModelViewer.GUI.Controls.Inspectors;

/// <summary>
/// Sequence 页：Sequence 选择、属性编辑（名称、FPS、循环、Activity、ActivityWeight、线性移动、
/// 两条混合轴）、只读信息与 Events 编辑（增删、帧号、事件编号、选项）。
/// 属性修改通过撤销栈进入文档；保存时由 <c>StudioModelWriter</c> 就地写回主文件的序列表项。
/// 页面只构建一次，文档变化时就地回填，避免编辑器失去焦点或滚动位置跳回顶部。
/// </summary>
internal sealed partial class SequencesPage : InspectorPageBase
{
    /// <summary>混合轴下拉框的固定条目；与 <see cref="StudioMotionFlags"/> 的单轴位一一对应。</summary>
    private static readonly (int Type, string Label)[] BlendAxisOptions =
    [
        (0, Strings.Get("Sequence_BlendNone")),
        ((int)StudioMotionFlags.X, "X (1)"),
        ((int)StudioMotionFlags.Y, "Y (2)"),
        ((int)StudioMotionFlags.Z, "Z (4)"),
        ((int)StudioMotionFlags.XRotation, "XR (8)"),
        ((int)StudioMotionFlags.YRotation, "YR (16)"),
        ((int)StudioMotionFlags.ZRotation, "ZR (32)"),
    ];

    private ComboBox? _sequences;

    private TextBox? _nameBox;
    private NumberBox? _fpsBox;
    private CheckBox? _loopingBox;
    private ComboBox? _activityCombo;
    private NumberBox? _activityWeightBox;
    private NumberBox? _moveX;
    private NumberBox? _moveY;
    private NumberBox? _moveZ;
    private ComboBox? _blend0Axis;
    private NumberBox? _blend0Start;
    private NumberBox? _blend0End;
    private ComboBox? _blend1Axis;
    private NumberBox? _blend1Start;
    private NumberBox? _blend1End;
    private StackPanel? _infoHost;

    private ComboBox? _events;
    private Button? _addEvent;
    private Button? _removeEvent;
    private NumberBox? _eventFrame;
    private NumberBox? _eventId;
    private TextBox? _eventOptions;

    private int _selectedEvent = -1;
    private bool _syncing;

    public override void Bind(DocumentTab tab, SceneView scene)
    {
        base.Bind(tab, scene);
        scene.SequenceChanged += OnSceneSequenceChanged;
    }

    /// <summary>时间轴等入口切换序列后，让本页下拉框与详情跟随。</summary>
    private void OnSceneSequenceChanged(object? sender, EventArgs e)
    {
        SyncSequenceCombo();
        _selectedEvent = -1;
        FillDetails();
    }

    public override void Refresh()
    {
        if (Tab is null)
        {
            ShowStatus(Strings.Get("Common_NoModelOpen"));
            return;
        }

        var sequences = Tab.Document.Sequences;
        if (sequences.Count == 0)
        {
            ShowStatus(Strings.Get("Sequence_NoSequences"));
            return;
        }

        if (_sequences is null || _infoHost is null || _events is null || _eventFrame is null)
        {
            BuildPage(sequences);
        }

        SyncSequenceCombo();
        FillDetails();
    }

    /// <summary>页面结构只建一次；重建会让输入框丢焦点、滚动位置回到顶部。</summary>
    private void BuildPage(IReadOnlyList<StudioSequence> sequences)
    {
        ClearContent();
        _selectedEvent = -1;

        AddSection(Strings.Get("Sequence_Section"));
        // 条目与时间轴下拉框一一对应：首项为骨骼静止姿态，其后按顺序列出序列，并带索引号。
        _sequences = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = BodyFontSize };
        AddSequenceItems(_sequences, sequences);

        _sequences.SelectionChanged += (_, _) =>
        {
            if (_syncing || _sequences.SelectedIndex < 0)
            {
                return;
            }

            if (Scene is not null)
            {
                Scene.SequenceIndex = _sequences.SelectedIndex - 1;
            }

            FillDetails();
        };
        Root.Children.Add(_sequences);

        AddSection(Strings.Get("Sequence_Properties"));
        _nameBox = AddNameEditor();

        NumberBox[] numbers = AddNumberBoxRow(
            Commit,
            (Strings.Get("Sequence_Fps"), 0, 100000, 1),
            (Strings.Get("Sequence_ActivityWeight"), int.MinValue, int.MaxValue, 1));
        _fpsBox = numbers[0];
        _activityWeightBox = numbers[1];
        AutomationProperties.SetName(_fpsBox, Strings.Get("Sequence_SequenceFps"));
        AutomationProperties.SetName(_activityWeightBox, Strings.Get("Sequence_ActivityWeight"));

        _loopingBox = AddCheck(Strings.Get("Sequence_Looping"), false, _ => Commit());

        _activityCombo = AddCombo(Strings.Get("Sequence_Activity"), combo =>
        {
            // 参考项目允许直接输入 ACT_数字，因此用可编辑下拉框。
            combo.IsEditable = true;

            for (int activity = 0; activity <= ActivityCatalog.Count; activity++)
            {
                combo.Items.Add(ActivityCatalog.Format(activity));
            }

            combo.SelectionChanged += (_, _) => Commit();
            combo.TextSubmitted += (_, _) => Commit();
            combo.LostFocus += (_, _) => Commit();
        });
        AutomationProperties.SetName(_activityCombo, Strings.Get("Sequence_Activity"));

        NumberBox[] movement = AddNumberBoxRow(
            Commit,
            (Strings.Get("Sequence_LinearX"), -float.MaxValue, float.MaxValue, 1),
            (Strings.Get("Sequence_LinearY"), -float.MaxValue, float.MaxValue, 1),
            (Strings.Get("Sequence_LinearZ"), -float.MaxValue, float.MaxValue, 1));
        _moveX = movement[0];
        _moveY = movement[1];
        _moveZ = movement[2];

        AddSection(Strings.Get("Sequence_Blends"));
        _blend0Axis = AddBlendAxis(
            Strings.Get("Sequence_Blend1Axis"),
            Strings.Get("Sequence_Blend1Start"),
            Strings.Get("Sequence_Blend1End"),
            out _blend0Start,
            out _blend0End);
        _blend1Axis = AddBlendAxis(
            Strings.Get("Sequence_Blend2Axis"),
            Strings.Get("Sequence_Blend2Start"),
            Strings.Get("Sequence_Blend2End"),
            out _blend1Start,
            out _blend1End);

        AddSection(Strings.Get("Sequence_Info"));
        _infoHost = new StackPanel { Spacing = 6 };
        Root.Children.Add(_infoHost);

        AddSection(Strings.Get("Sequence_Events"));
        Root.Children.Add(BuildEventHeader());

        var grid = new Grid { ColumnSpacing = 8, RowSpacing = 6 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelColumnWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int i = 0; i < 3; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        _eventFrame = new NumberBox
        {
            FontSize = BodyFontSize,
            Minimum = 0,
            Maximum = 0,
            SmallChange = 1,
            LargeChange = 10,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        _eventFrame.ValueChanged += (_, e) => CommitEvent();
        AutomationProperties.SetName(_eventFrame, Strings.Get("Sequence_EventFrame"));

        _eventId = new NumberBox
        {
            FontSize = BodyFontSize,
            Minimum = int.MinValue,
            Maximum = int.MaxValue,
            SmallChange = 1,
            LargeChange = 100,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        _eventId.ValueChanged += (_, e) => CommitEvent();
        AutomationProperties.SetName(_eventId, Strings.Get("Sequence_EventId"));

        _eventOptions = new TextBox
        {
            FontSize = BodyFontSize,
            MaxLength = SequenceEventEdit.MaxOptionsBytes,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        _eventOptions.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Enter)
            {
                CommitEvent();
                e.Handled = true;
            }
        };
        _eventOptions.LostFocus += (_, _) => CommitEvent();
        AutomationProperties.SetName(_eventOptions, Strings.Get("Sequence_EventOptions"));

        AddEditorRow(grid, 0, Strings.Get("Sequence_Frame"), _eventFrame);
        AddEditorRow(grid, 1, Strings.Get("Sequence_Id"), _eventId);
        AddEditorRow(grid, 2, Strings.Get("Sequence_Options"), _eventOptions);
        Root.Children.Add(grid);
    }

    /// <summary>名称输入框；回车或失焦时提交，非法名称回退到文件里的原值。</summary>
    private TextBox AddNameEditor()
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

        var box = new TextBox
        {
            FontSize = BodyFontSize,
            MaxLength = SetSequencePropertiesCommand.MaxNameBytes,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        AutomationProperties.SetName(box, Strings.Get("Sequence_SequenceName"));
        box.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Enter)
            {
                CommitName();
                e.Handled = true;
            }
        };
        box.LostFocus += (_, _) => CommitName();

        Grid.SetColumn(box, 1);
        grid.Children.Add(box);
        Root.Children.Add(grid);
        return box;
    }

    /// <summary>一条混合轴：轴类型下拉框 + 起点/终点数值框。</summary>
    private ComboBox AddBlendAxis(string label, string startLabel, string endLabel, out NumberBox start, out NumberBox end)
    {
        ComboBox axis = AddCombo(label, combo =>
        {
            foreach ((_, string text) in BlendAxisOptions)
            {
                combo.Items.Add(text);
            }

            combo.SelectionChanged += (_, _) => Commit();
        });
        AutomationProperties.SetName(axis, label);

        NumberBox[] range = AddNumberBoxRow(
            Commit,
            (startLabel, -float.MaxValue, float.MaxValue, 0.1),
            (endLabel, -float.MaxValue, float.MaxValue, 0.1));
        start = range[0];
        end = range[1];
        return axis;
    }

    /// <summary>Events 标题下的“事件下拉框 + 添加 + 删除”一行，与参考项目的布局一致。</summary>
    private Grid BuildEventHeader()
    {
        var grid = new Grid { ColumnSpacing = 6 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _events = new ComboBox { FontSize = BodyFontSize, HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(_events, Strings.Get("Sequence_Event"));
        _events.SelectionChanged += (_, _) =>
        {
            if (_syncing || _events.SelectedIndex < 0)
            {
                return;
            }

            _selectedEvent = _events.SelectedIndex;
            FillEventEditors();
        };
        grid.Children.Add(_events);

        _addEvent = CreateEventButton("AddEventButton", "\uE710", Strings.Get("Sequence_AddEvent"), AddEvent);
        Grid.SetColumn(_addEvent, 1);
        grid.Children.Add(_addEvent);

        _removeEvent = CreateEventButton("RemoveEventButton", "\uE74D", Strings.Get("Sequence_RemoveEvent"), RemoveEvent);
        Grid.SetColumn(_removeEvent, 2);
        grid.Children.Add(_removeEvent);

        return grid;
    }

    private static Button CreateEventButton(string automationId, string glyph, string tooltip, Action onClick)
    {
        var button = new Button
        {
            Content = new FontIcon { Glyph = glyph, FontSize = 14 },
            Padding = new Thickness(8, 4, 8, 4),
            MinWidth = 34,
            VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTipService.SetToolTip(button, tooltip);
        // 图标按钮没有文字，给无障碍与自动化一个名称。
        AutomationProperties.SetAutomationId(button, automationId);
        AutomationProperties.SetName(button, tooltip);
        button.Click += (_, _) => onClick();
        return button;
    }

    private static void AddEditorRow(Grid grid, int row, string label, FrameworkElement editor)
    {
        var labelText = new TextBlock
        {
            Text = label,
            FontSize = BodyFontSize,
            Opacity = 0.65,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetRow(labelText, row);
        Grid.SetColumn(labelText, 0);
        grid.Children.Add(labelText);

        Grid.SetRow(editor, row);
        Grid.SetColumn(editor, 1);
        grid.Children.Add(editor);
    }

    private void ShowStatus(string message)
    {
        ClearContent();
        _sequences = null;
        _nameBox = null;
        _fpsBox = null;
        _loopingBox = null;
        _activityCombo = null;
        _activityWeightBox = null;
        _moveX = null;
        _moveY = null;
        _moveZ = null;
        _blend0Axis = null;
        _blend0Start = null;
        _blend0End = null;
        _blend1Axis = null;
        _blend1Start = null;
        _blend1End = null;
        _infoHost = null;
        _events = null;
        _addEvent = null;
        _removeEvent = null;
        _eventFrame = null;
        _eventId = null;
        _eventOptions = null;
        _selectedEvent = -1;
        AddRow(Strings.Get("Common_Status"), message);
    }

    /// <summary>按骨骼静止姿态 + 序列顺序重建下拉框条目。</summary>
    private static void AddSequenceItems(ComboBox combo, IReadOnlyList<StudioSequence> sequences)
    {
        combo.Items.Clear();
        combo.Items.Add(Strings.Get("Timeline_BonePose"));
        for (int i = 0; i < sequences.Count; i++)
        {
            combo.Items.Add($"{i}: {sequences[i].Name}");
        }
    }

    private void SyncSequenceCombo()
    {
        if (_sequences is null || Scene is null)
        {
            return;
        }

        int index = Math.Clamp(Scene.SequenceIndex + 1, 0, _sequences.Items.Count - 1);
        if (_sequences.SelectedIndex == index)
        {
            return;
        }

        _syncing = true;
        try
        {
            _sequences.SelectedIndex = index;
        }
        finally
        {
            _syncing = false;
        }
    }

    /// <summary>序列改名后重建下拉框文字；选中项保持不变。</summary>
    private void SyncSequenceNames(IReadOnlyList<StudioSequence> sequences)
    {
        if (_sequences is null)
        {
            return;
        }

        bool changed = _sequences.Items.Count != sequences.Count + 1;
        for (int i = 0; !changed && i < sequences.Count; i++)
        {
            changed = !string.Equals(_sequences.Items[i + 1] as string, $"{i}: {sequences[i].Name}", StringComparison.Ordinal);
        }

        if (!changed)
        {
            return;
        }

        _syncing = true;
        try
        {
            AddSequenceItems(_sequences, sequences);
            _sequences.SelectedIndex = Math.Clamp((Scene?.SequenceIndex ?? -1) + 1, 0, _sequences.Items.Count - 1);
        }
        finally
        {
            _syncing = false;
        }
    }

    /// <summary>把当前序列的可编辑属性回填到控件，并重建只读信息。</summary>
    private void FillDetails()
    {
        if (_infoHost is null || Tab is null)
        {
            return;
        }

        var sequences = Tab.Document.Sequences;
        int index = Scene?.SequenceIndex ?? -1;
        StudioSequence? sequence = index >= 0 && index < sequences.Count ? sequences[index] : null;

        SyncSequenceNames(sequences);
        SyncSequenceCombo();
        SyncEditors(sequence);
        FillInfo(sequence);
        FillEvents();
    }

    /// <summary>回填可编辑属性；没有选中序列时整组禁用并清空。</summary>
    private void SyncEditors(StudioSequence? sequence)
    {
        if (_nameBox is null || _fpsBox is null || _loopingBox is null || _activityCombo is null
            || _activityWeightBox is null || _moveX is null || _moveY is null || _moveZ is null)
        {
            return;
        }

        bool enabled = sequence is not null;
        SetEditorsEnabled(enabled);

        _syncing = true;
        try
        {
            if (sequence is null)
            {
                _nameBox.Text = string.Empty;
                _fpsBox.Value = 0;
                _activityWeightBox.Value = 0;
                _loopingBox.IsChecked = false;
                _activityCombo.SelectedIndex = -1;
                _activityCombo.Text = string.Empty;
                _moveX.Value = 0;
                _moveY.Value = 0;
                _moveZ.Value = 0;
                SyncBlend(0, default, enabled: false);
                SyncBlend(1, default, enabled: false);
                return;
            }

            if (_nameBox.Text != sequence.Name)
            {
                _nameBox.Text = sequence.Name;
            }

            SetValue(_fpsBox, sequence.Fps);
            SetValue(_activityWeightBox, sequence.ActivityWeight);
            _loopingBox.IsChecked = (sequence.Flags & StudioSequenceFlags.Looping) != 0;
            SyncActivity(sequence.Activity);
            SetValue(_moveX, sequence.LinearMovement.X);
            SetValue(_moveY, sequence.LinearMovement.Y);
            SetValue(_moveZ, sequence.LinearMovement.Z);

            SyncBlend(0, sequence.Blends.ElementAtOrDefault(0), enabled && sequence.BlendCount >= 1);
            SyncBlend(1, sequence.Blends.ElementAtOrDefault(1), enabled && sequence.BlendCount >= 2);
        }
        finally
        {
            _syncing = false;
        }
    }

    private void SetEditorsEnabled(bool enabled)
    {
        _nameBox!.IsEnabled = enabled;
        _fpsBox!.IsEnabled = enabled;
        _loopingBox!.IsEnabled = enabled;
        _activityCombo!.IsEnabled = enabled;
        _activityWeightBox!.IsEnabled = enabled;
        _moveX!.IsEnabled = enabled;
        _moveY!.IsEnabled = enabled;
        _moveZ!.IsEnabled = enabled;
    }

    /// <summary>只在数值确实变化时赋值，避免控件闪动；回填期间由 <see cref="_syncing"/> 挡住提交。</summary>
    private static void SetValue(NumberBox box, float value)
    {
        if ((float)box.Value != value)
        {
            box.Value = value;
        }
    }

    private static void SetValue(NumberBox box, int value)
    {
        if (box.Value != value)
        {
            box.Value = value;
        }
    }

    /// <summary>Activity 下拉框：内置值选中对应条目，表外值临时加一条 <c>ACT_数字</c>。</summary>
    private void SyncActivity(int activity)
    {
        if (_activityCombo is null)
        {
            return;
        }

        int builtinCount = ActivityCatalog.Count + 1;
        while (_activityCombo.Items.Count > builtinCount)
        {
            _activityCombo.Items.RemoveAt(_activityCombo.Items.Count - 1);
        }

        int index;
        if (activity >= 0 && activity < builtinCount)
        {
            index = activity;
        }
        else
        {
            _activityCombo.Items.Add(ActivityCatalog.Format(activity));
            index = _activityCombo.Items.Count - 1;
        }

        if (_activityCombo.SelectedIndex != index)
        {
            _activityCombo.SelectedIndex = index;
        }
    }

    /// <summary>回填一条混合轴：轴类型选中对应条目，表外位组合临时加一条十六进制条目。</summary>
    private void SyncBlend(int blend, StudioSequenceBlend value, bool enabled)
    {
        ComboBox? axis = blend == 0 ? _blend0Axis : _blend1Axis;
        NumberBox? start = blend == 0 ? _blend0Start : _blend1Start;
        NumberBox? end = blend == 0 ? _blend0End : _blend1End;

        if (axis is null || start is null || end is null)
        {
            return;
        }

        axis.IsEnabled = enabled;
        start.IsEnabled = enabled;
        end.IsEnabled = enabled;

        if (!enabled)
        {
            return;
        }

        while (axis.Items.Count > BlendAxisOptions.Length)
        {
            axis.Items.RemoveAt(axis.Items.Count - 1);
        }

        int index = Array.FindIndex(BlendAxisOptions, option => option.Type == value.Type);
        if (index < 0)
        {
            axis.Items.Add($"0x{value.Type:X4}");
            index = axis.Items.Count - 1;
        }

        if (axis.SelectedIndex != index)
        {
            axis.SelectedIndex = index;
        }

        SetValue(start, value.Start);
        SetValue(end, value.End);
    }

    /// <summary>只读信息：帧数、时长、运动、包围盒、混合数量与节点信息等。</summary>
    private void FillInfo(StudioSequence? sequence)
    {
        if (_infoHost is null)
        {
            return;
        }

        _infoHost.Children.Clear();

        if (sequence is null)
        {
            AddRowTo(_infoHost, Strings.Get("Common_Status"), Strings.Get("Sequence_NoSequenceSelected"));
            return;
        }

        AddRowTo(_infoHost, Strings.Get("Sequence_Frames"), sequence.FrameCount.ToString(CultureInfo.InvariantCulture));
        AddRowTo(
            _infoHost,
            Strings.Get("Sequence_Duration"),
            InspectorFormat.Duration(sequence.FrameCount, sequence.Fps),
            sequence.Fps > 0f
                ? (sequence.FrameCount / sequence.Fps).ToString("0.###", CultureInfo.InvariantCulture)
                : null);
        AddRowTo(_infoHost, Strings.Get("Sequence_MotionType"), InspectorFormat.MotionAxes(sequence.MotionType));
        AddRowTo(_infoHost, Strings.Get("Sequence_MotionBone"), sequence.MotionBone.ToString(CultureInfo.InvariantCulture));
        AddRowTo(_infoHost, Strings.Get("Sequence_BoundingBoxMin"), InspectorFormat.Vector(sequence.BoundsMin));
        AddRowTo(_infoHost, Strings.Get("Sequence_BoundingBoxMax"), InspectorFormat.Vector(sequence.BoundsMax));
        AddRowTo(_infoHost, Strings.Get("Sequence_SequenceGroup"), sequence.SequenceGroup.ToString(CultureInfo.InvariantCulture));
        AddRowTo(_infoHost, Strings.Get("Sequence_Blends"), sequence.BlendCount.ToString(CultureInfo.InvariantCulture));
        AddRowTo(_infoHost, Strings.Get("Sequence_BlendParent"), sequence.BlendParent.ToString(CultureInfo.InvariantCulture));
        AddRowTo(_infoHost, Strings.Get("Sequence_NextSequence"), sequence.NextSequence.ToString(CultureInfo.InvariantCulture));
        AddRowTo(_infoHost, Strings.Get("Sequence_EntryExitNode"), $"{sequence.EntryNode} / {sequence.ExitNode}");
        AddRowTo(_infoHost, Strings.Get("Sequence_NodeFlags"), sequence.NodeFlags.ToString(CultureInfo.InvariantCulture));

        if (sequence.Pivots.Count > 0)
        {
            AddRowTo(
                _infoHost,
                Strings.Get("Sequence_Pivots"),
                string.Join(
                    "\n",
                    sequence.Pivots.Select(pivot =>
                        Strings.Format(
                            "Sequence_PivotItem",
                            InspectorFormat.Vector(pivot.Origin),
                            pivot.Start,
                            pivot.End))));
        }
    }

    /// <summary>提交名称修改；非法（过长、无法写入字段或重名）时回退到原值。</summary>
    private void CommitName()
    {
        if (_syncing || Updating || Tab is null || _nameBox is null)
        {
            return;
        }

        int index = Scene?.SequenceIndex ?? -1;
        var sequences = Tab.Document.Sequences;
        if (index < 0 || index >= sequences.Count)
        {
            return;
        }

        string text = _nameBox.Text;
        if (text == sequences[index].Name)
        {
            return;
        }

        if (!SetSequencePropertiesCommand.IsValidName(Tab.Document, index, text))
        {
            _nameBox.Text = sequences[index].Name;
            return;
        }

        Commit();
    }

    /// <summary>把编辑控件里的值提交成一条撤销命令；数值无效或没有变化时不做任何事。</summary>
    private void Commit()
    {
        if (_syncing || Updating || Tab is null)
        {
            return;
        }

        int index = Scene?.SequenceIndex ?? -1;
        var sequences = Tab.Document.Sequences;
        if (index < 0 || index >= sequences.Count)
        {
            return;
        }

        if (!TryReadEditors(index, out SequenceState state))
        {
            // 输入不合法：退回文档里的值，避免留下无效状态。
            FillDetails();
            return;
        }

        if (SequenceState.From(sequences[index]) == state)
        {
            return;
        }

        Tab.Undo.Execute(new SetSequencePropertiesCommand(index, state));
    }

    /// <summary>从控件读出完整属性快照；任一字段不合法时返回 false。</summary>
    private bool TryReadEditors(int index, out SequenceState state)
    {
        state = default;

        if (Tab is null || _nameBox is null || _fpsBox is null || _loopingBox is null
            || _activityCombo is null || _activityWeightBox is null
            || _moveX is null || _moveY is null || _moveZ is null
            || _blend0Axis is null || _blend0Start is null || _blend0End is null
            || _blend1Axis is null || _blend1Start is null || _blend1End is null)
        {
            return false;
        }

        string name = _nameBox.Text;
        if (!SetSequencePropertiesCommand.IsValidName(Tab.Document, index, name))
        {
            return false;
        }

        double fps = _fpsBox.Value;
        if (!double.IsFinite(fps) || fps <= 0 || !SetSequencePropertiesCommand.IsValidFps((float)fps))
        {
            return false;
        }

        if (!TryReadActivity(out int activity))
        {
            return false;
        }

        double weight = _activityWeightBox.Value;
        if (!double.IsFinite(weight) || weight < int.MinValue || weight > int.MaxValue)
        {
            return false;
        }

        if (!TryGetFloat(_moveX, out float x) || !TryGetFloat(_moveY, out float y) || !TryGetFloat(_moveZ, out float z))
        {
            return false;
        }

        StudioSequence sequence = Tab.Document.Sequences[index];
        if (!TryReadBlend(sequence, 0, out StudioSequenceBlend blend0)
            || !TryReadBlend(sequence, 1, out StudioSequenceBlend blend1))
        {
            return false;
        }

        state = new SequenceState(
            name,
            (float)fps,
            _loopingBox.IsChecked == true,
            activity,
            (int)Math.Round(weight),
            new System.Numerics.Vector3(x, y, z),
            blend0,
            blend1);
        return true;
    }

    /// <summary>Activity 以文本为准：自定义 <c>ACT_数字</c> 或列表条目都能解析。</summary>
    private bool TryReadActivity(out int activity)
    {
        if (_activityCombo is null)
        {
            activity = 0;
            return false;
        }

        if (ActivityCatalog.TryParse(_activityCombo.Text, out activity))
        {
            return true;
        }

        // 编辑框文本被清空时退回当前选中条目（条目文本同样是可解析的）。
        return _activityCombo.SelectedItem is string selected
            && ActivityCatalog.TryParse(selected, out activity);
    }

    private bool TryReadBlend(StudioSequence sequence, int blend, out StudioSequenceBlend value)
    {
        // 文件里只声明了一条混合轴时，第二条槽位不参与编辑，原样保留。
        if (blend >= sequence.BlendCount)
        {
            value = sequence.Blends.ElementAtOrDefault(blend);
            return true;
        }

        value = default;

        ComboBox? axis = blend == 0 ? _blend0Axis : _blend1Axis;
        NumberBox? start = blend == 0 ? _blend0Start : _blend1Start;
        NumberBox? end = blend == 0 ? _blend0End : _blend1End;

        if (axis is null || start is null || end is null
            || !TryGetFloat(start, out float from) || !TryGetFloat(end, out float to)
            || !TryParseBlendAxis(axis, out int type))
        {
            return false;
        }

        value = new StudioSequenceBlend(type, from, to);
        return true;
    }

    /// <summary>轴类型条目格式为 <c>名称 (位值)</c>，表外组合为 <c>0xNNNN</c>。</summary>
    private static bool TryParseBlendAxis(ComboBox combo, out int type)
    {
        type = 0;

        if (combo.SelectedIndex >= 0 && combo.SelectedIndex < BlendAxisOptions.Length)
        {
            type = BlendAxisOptions[combo.SelectedIndex].Type;
            return true;
        }

        var text = combo.SelectedItem as string;
        return text is not null
            && text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out type);
    }

    private static bool TryGetFloat(NumberBox box, out float value)
    {
        double number = box.Value;
        if (!double.IsFinite(number) || !float.IsFinite((float)number))
        {
            value = 0;
            return false;
        }

        value = (float)number;
        return true;
    }

    /// <summary>回填事件下拉框与编辑器：没有事件时整块禁用，有事件时选中当前条目。</summary>
    private void FillEvents()
    {
        if (_events is null || Tab is null)
        {
            return;
        }

        int index = Scene?.SequenceIndex ?? -1;
        var sequences = Tab.Document.Sequences;
        IReadOnlyList<StudioSequenceEvent> events = index >= 0 && index < sequences.Count
            ? sequences[index].Events
            : Array.Empty<StudioSequenceEvent>();

        bool hasEvents = events.Count > 0;

        _syncing = true;
        try
        {
            if (_events.Items.Count != events.Count)
            {
                _events.Items.Clear();
                for (int i = 0; i < events.Count; i++)
                {
                    _events.Items.Add(Strings.Format("Sequence_EventItem", i + 1));
                }
            }

            if (!hasEvents)
            {
                _selectedEvent = -1;
            }
            else if (_selectedEvent < 0 || _selectedEvent >= events.Count)
            {
                _selectedEvent = 0;
            }

            _events.SelectedIndex = hasEvents ? _selectedEvent : -1;
            _events.IsEnabled = hasEvents;

            // 调整上限会截断当前值并触发 ValueChanged，必须在同步标记内完成。
            if (_eventFrame is not null)
            {
                _eventFrame.Maximum = index >= 0 && index < sequences.Count
                    ? Math.Max(0, sequences[index].FrameCount - 1)
                    : 0;
            }
        }
        finally
        {
            _syncing = false;
        }

        // 没有选中序列时不能添加事件，也没有可删的条目。
        if (_addEvent is not null)
        {
            _addEvent.IsEnabled = index >= 0 && index < sequences.Count;
        }

        if (_removeEvent is not null)
        {
            _removeEvent.IsEnabled = hasEvents;
        }

        if (_eventFrame is not null)
        {
            _eventFrame.IsEnabled = hasEvents;
        }

        if (_eventId is not null)
        {
            _eventId.IsEnabled = hasEvents;
        }

        if (_eventOptions is not null)
        {
            _eventOptions.IsEnabled = hasEvents;
        }

        FillEventEditors();
    }

    /// <summary>把选中的事件写进编辑器；正在输入的控件不回填，避免覆盖没提交的文本。</summary>
    private void FillEventEditors()
    {
        if (_eventFrame is null || _eventId is null || _eventOptions is null || Tab is null)
        {
            return;
        }

        StudioSequenceEvent? item = SelectedEvent(out _);

        _syncing = true;
        try
        {
            if (_eventFrame.FocusState == FocusState.Unfocused)
            {
                _eventFrame.Value = item?.Frame ?? 0;
            }

            if (_eventId.FocusState == FocusState.Unfocused)
            {
                _eventId.Value = item?.Event ?? 0;
            }

            if (_eventOptions.FocusState == FocusState.Unfocused && _eventOptions.Text != (item?.Options ?? string.Empty))
            {
                _eventOptions.Text = item?.Options ?? string.Empty;
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    /// <summary>当前选中的事件；序列或事件无效时返回 null。</summary>
    private StudioSequenceEvent? SelectedEvent(out StudioSequence? sequence)
    {
        sequence = null;
        if (Tab is null || Scene is null)
        {
            return null;
        }

        int sequenceIndex = Scene.SequenceIndex;
        var sequences = Tab.Document.Sequences;
        if (sequenceIndex < 0 || sequenceIndex >= sequences.Count)
        {
            return null;
        }

        sequence = sequences[sequenceIndex];
        return _selectedEvent >= 0 && _selectedEvent < sequence.Events.Count
            ? sequence.Events[_selectedEvent]
            : null;
    }

    /// <summary>把编辑器的值提交为一条撤销命令；无效输入退回文档里的值，值未变化不提交。</summary>
    private void CommitEvent()
    {
        if (_syncing || _eventFrame is null || _eventId is null || _eventOptions is null)
        {
            return;
        }

        int sequenceIndex = Scene?.SequenceIndex ?? -1;
        StudioSequenceEvent? current = SelectedEvent(out StudioSequence? sequence);
        if (current is null || sequence is null || sequenceIndex < 0)
        {
            return;
        }

        int frame = (int)Math.Round(_eventFrame.Value);
        int eventId = (int)Math.Round(_eventId.Value);
        string options = _eventOptions.Text;

        if (double.IsNaN(_eventFrame.Value) || double.IsNaN(_eventId.Value)
            || !SequenceEventEdit.IsValidFrame(sequence, frame)
            || !SequenceEventEdit.IsValidOptions(options))
        {
            FillEventEditors();
            return;
        }

        // 帧号/编号取整后可能与输入框里的值不同（例如输入 3.5），先让控件显示取整后的值。
        _syncing = true;
        try
        {
            _eventFrame.Value = frame;
            _eventId.Value = eventId;
        }
        finally
        {
            _syncing = false;
        }

        if (frame == current.Frame && eventId == current.Event && options == current.Options)
        {
            return;
        }

        Tab?.Undo.Execute(new ChangeSequenceEventCommand(sequenceIndex, _selectedEvent, frame, eventId, options));
    }

    private void AddEvent()
    {
        if (Tab is null)
        {
            return;
        }

        int sequenceIndex = Scene?.SequenceIndex ?? -1;
        var sequences = Tab.Document.Sequences;
        if (sequenceIndex < 0 || sequenceIndex >= sequences.Count)
        {
            return;
        }

        int eventIndex = sequences[sequenceIndex].Events.Count;
        _selectedEvent = eventIndex;

        Tab.Undo.Execute(new AddSequenceEventCommand(
            sequenceIndex,
            eventIndex,
            new StudioSequenceEvent { Frame = 0, Event = 0, Type = 0, Options = string.Empty }));
    }

    private void RemoveEvent()
    {
        if (Tab is null)
        {
            return;
        }

        int sequenceIndex = Scene?.SequenceIndex ?? -1;
        var sequences = Tab.Document.Sequences;
        if (sequenceIndex < 0 || sequenceIndex >= sequences.Count)
        {
            return;
        }

        int count = sequences[sequenceIndex].Events.Count;
        if (_selectedEvent < 0 || _selectedEvent >= count)
        {
            return;
        }

        // 删掉当前条目后选中相邻的一条，全部删完则清空选择。选择先算好，
        // 命令触发的回填就会落在新的条目上。
        int removed = _selectedEvent;
        int remaining = count - 1;
        _selectedEvent = remaining == 0 ? -1 : Math.Min(removed, remaining - 1);

        Tab.Undo.Execute(new RemoveSequenceEventCommand(sequenceIndex, removed));
    }
}

using System.Globalization;
using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer_Next.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.System;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>
/// Sequence 页：Sequence 选择、Properties 查看、Events 编辑（增删、帧号、事件编号、选项）。
/// 事件修改通过撤销栈进入文档；保存时由 <c>StudioModelWriter</c> 写回主文件。
/// 页面只构建一次，文档变化时就地回填，避免编辑器失去焦点或滚动位置跳回顶部。
/// </summary>
internal sealed class SequencesPage : InspectorPageBase
{
    private ComboBox? _sequences;
    private StackPanel? _propertiesHost;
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
            ShowStatus("No model open");
            return;
        }

        var sequences = Tab.Document.Sequences;
        if (sequences.Count == 0)
        {
            ShowStatus("Model has no sequences");
            return;
        }

        if (_sequences is null || _propertiesHost is null || _events is null || _eventFrame is null)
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

        AddSection("Sequence");
        // 条目与时间轴下拉框一一对应：首项为骨骼静止姿态，其后按顺序列出序列，并带索引号。
        _sequences = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = BodyFontSize };
        _sequences.Items.Add("Bone Pose");
        for (int i = 0; i < sequences.Count; i++)
        {
            _sequences.Items.Add($"{i}: {sequences[i].Name}");
        }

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

        AddSection("Properties");
        _propertiesHost = new StackPanel { Spacing = 6 };
        Root.Children.Add(_propertiesHost);

        AddSection("Events");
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
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        _eventFrame.ValueChanged += (_, e) => CommitEvent();
        AutomationProperties.SetName(_eventFrame, "Event Frame");

        _eventId = new NumberBox
        {
            FontSize = BodyFontSize,
            Minimum = int.MinValue,
            Maximum = int.MaxValue,
            SmallChange = 1,
            LargeChange = 100,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        _eventId.ValueChanged += (_, e) => CommitEvent();
        AutomationProperties.SetName(_eventId, "Event Id");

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
        AutomationProperties.SetName(_eventOptions, "Event Options");

        AddEditorRow(grid, 0, "Frame", _eventFrame);
        AddEditorRow(grid, 1, "Id", _eventId);
        AddEditorRow(grid, 2, "Options", _eventOptions);
        Root.Children.Add(grid);
    }

    /// <summary>Events 标题下的“事件下拉框 + 添加 + 删除”一行，与参考项目的布局一致。</summary>
    private Grid BuildEventHeader()
    {
        var grid = new Grid { ColumnSpacing = 6 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _events = new ComboBox { FontSize = BodyFontSize, HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(_events, "Event");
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

        _addEvent = CreateEventButton("AddEventButton", "\uE710", "Add Event", AddEvent);
        Grid.SetColumn(_addEvent, 1);
        grid.Children.Add(_addEvent);

        _removeEvent = CreateEventButton("RemoveEventButton", "\uE74D", "Remove Event", RemoveEvent);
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
        _propertiesHost = null;
        _events = null;
        _addEvent = null;
        _removeEvent = null;
        _eventFrame = null;
        _eventId = null;
        _eventOptions = null;
        _selectedEvent = -1;
        AddRow("Status", message);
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
        _sequences.SelectedIndex = index;
        _syncing = false;
    }

    private void FillDetails()
    {
        if (_propertiesHost is null || Tab is null)
        {
            return;
        }

        _propertiesHost.Children.Clear();

        int index = Scene?.SequenceIndex ?? -1;
        var sequences = Tab.Document.Sequences;
        if (index < 0 || index >= sequences.Count)
        {
            AddTo(_propertiesHost, "Status", "No sequence selected");
            FillEvents();
            return;
        }

        var sequence = sequences[index];

        AddTo(_propertiesHost, "Name", sequence.Name);
        AddTo(_propertiesHost, "Frames", sequence.FrameCount.ToString(CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "FPS", sequence.Fps.ToString("0.###", CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "Duration", InspectorFormat.Duration(sequence.FrameCount, sequence.Fps));
        AddTo(_propertiesHost, "Looping Mode", (sequence.Flags & StudioSequenceFlags.Looping) != 0 ? "Yes" : "No");
        AddTo(_propertiesHost, "Activity", sequence.Activity.ToString(CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "Activity Weight", sequence.ActivityWeight.ToString(CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "Motion Type", sequence.MotionType.ToString(CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "Motion Bone", sequence.MotionBone.ToString(CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "Linear Movement", InspectorFormat.Vector(sequence.LinearMovement));
        AddTo(_propertiesHost, "Bounding Box Min", InspectorFormat.Vector(sequence.BoundsMin));
        AddTo(_propertiesHost, "Bounding Box Max", InspectorFormat.Vector(sequence.BoundsMax));
        AddTo(_propertiesHost, "Sequence Group", sequence.SequenceGroup.ToString(CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "Blends", sequence.BlendCount.ToString(CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "Blend Parent", sequence.BlendParent.ToString(CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "Next Sequence", sequence.NextSequence.ToString(CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "Entry Node", sequence.EntryNode.ToString(CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "Exit Node", sequence.ExitNode.ToString(CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "Node Flags", sequence.NodeFlags.ToString(CultureInfo.InvariantCulture));

        foreach (var blend in sequence.Blends)
        {
            AddTo(_propertiesHost, "Blend Axis", $"{InspectorFormat.MotionAxes(blend.Type)} · "
                + $"{blend.Start:0.###} → {blend.End:0.###}");
        }
        foreach (var pivot in sequence.Pivots)
        {
            AddTo(_propertiesHost, "Pivot", $"{InspectorFormat.Vector(pivot.Origin)} · frame {pivot.Start}–{pivot.End}");
        }

        FillEvents();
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
                    _events.Items.Add($"Event {i + 1}");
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

    private static void AddTo(StackPanel host, string label, string value)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelColumnWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = BodyFontSize,
            Opacity = 0.65,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 18,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        });
        var valueText = new TextBlock
        {
            Text = value,
            FontSize = BodyFontSize,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 18,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        };
        Grid.SetColumn(valueText, 1);
        grid.Children.Add(valueText);
        host.Children.Add(grid);
    }
}

using System.Globalization;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer_Next.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>Sequence页：Sequence选择、Properties、Events三段内容竖直平铺。</summary>
internal sealed class SequencesPage : InspectorPageBase
{
    private ComboBox? _sequences;
    private StackPanel? _propertiesHost;
    private StackPanel? _eventsHost;
    private bool _syncing;

    public override void Bind(DocumentTab tab, SceneView scene)
    {
        base.Bind(tab, scene);
        scene.SequenceChanged += OnSceneSequenceChanged;
    }

    /// <summary>时间轴等入口切换序列后，让本页下拉框与详情跟随。</summary>
    private void OnSceneSequenceChanged(object? sender, EventArgs e)
    {
        if (_sequences is null || Scene is null || Tab is null)
        {
            return;
        }

        _syncing = true;
        _sequences.SelectedIndex = Scene.SequenceIndex + 1;
        _syncing = false;
        FillDetails();
    }

    public override void Refresh()
    {
        ClearContent();
        _sequences = null;
        _propertiesHost = null;
        _eventsHost = null;
        if (Tab is null)
        {
            AddRow("Status", "No model open");
            return;
        }

        var sequences = Tab.Document.Sequences;
        if (sequences.Count == 0)
        {
            AddRow("Status", "Model has no sequences");
            return;
        }

        AddSection("Sequence");
        // 条目与时间轴下拉框一一对应：首项为骨骼静止姿态，其后按顺序列出序列，并带索引号。
        _sequences = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = BodyFontSize };
        _sequences.Items.Add("Bone Pose");
        for (int i = 0; i < sequences.Count; i++)
        {
            _sequences.Items.Add($"{i}: {sequences[i].Name}");
        }
        _sequences.SelectedIndex = (Scene?.SequenceIndex ?? 0) + 1;
        _sequences.SelectionChanged += (_, _) =>
        {
            if (_syncing)
            {
                return;
            }

            if (_sequences.SelectedIndex >= 0 && Scene is not null)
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
        _eventsHost = new StackPanel { Spacing = 6 };
        Root.Children.Add(_eventsHost);

        FillDetails();
    }

    private void FillDetails()
    {
        if (_propertiesHost is null || _eventsHost is null || Tab is null)
        {
            return;
        }

        _propertiesHost.Children.Clear();
        _eventsHost.Children.Clear();

        int index = Scene?.SequenceIndex ?? -1;
        var sequences = Tab.Document.Sequences;
        if (index < 0 || index >= sequences.Count)
        {
            AddTo(_propertiesHost, "Status", "No sequence selected");
            AddTo(_eventsHost, "Status", "No sequence selected");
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

        var events = sequence.Events;
        if (events.Count == 0)
        {
            AddTo(_eventsHost, "Status", "This sequence has no events");
            return;
        }
        foreach (var item in events)
        {
            AddTo(_eventsHost, $"Frame {item.Frame}", $"Event {item.Event} · Type {item.Type} · {item.Options}");
        }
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

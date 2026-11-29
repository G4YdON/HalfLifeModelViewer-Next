using System.Globalization;
using HalfLifeModelViewer.Core.Mdl;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>序列页：序列选择、属性、事件三段内容竖直平铺。</summary>
internal sealed class SequencesPage : InspectorPageBase
{
    private ComboBox? _sequences;
    private StackPanel? _propertiesHost;
    private StackPanel? _eventsHost;

    public override void Refresh()
    {
        ClearContent();
        _sequences = null;
        _propertiesHost = null;
        _eventsHost = null;
        if (Tab is null)
        {
            AddRow("状态", "没有打开的模型");
            return;
        }

        var sequences = Tab.Document.Sequences;
        if (sequences.Count == 0)
        {
            AddRow("状态", "模型没有序列");
            return;
        }

        AddSection("序列");
        _sequences = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 12 };
        for (int i = 0; i < sequences.Count; i++)
        {
            _sequences.Items.Add($"{i}: {sequences[i].Name}");
        }
        _sequences.SelectedIndex = Math.Clamp(Scene?.SequenceIndex ?? 0, 0, sequences.Count - 1);
        _sequences.SelectionChanged += (_, _) =>
        {
            if (_sequences.SelectedIndex >= 0 && Scene is not null)
            {
                Scene.SequenceIndex = _sequences.SelectedIndex;
            }
            FillDetails();
        };
        Root.Children.Add(_sequences);

        AddSection("属性");
        _propertiesHost = new StackPanel();
        Root.Children.Add(_propertiesHost);

        AddSection("事件");
        _eventsHost = new StackPanel();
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

        int index = _sequences?.SelectedIndex ?? -1;
        var sequences = Tab.Document.Sequences;
        if (index < 0 || index >= sequences.Count)
        {
            AddTo(_propertiesHost, "状态", "未选择序列");
            AddTo(_eventsHost, "状态", "未选择序列");
            return;
        }

        var sequence = sequences[index];

        AddTo(_propertiesHost, "名称", sequence.Name);
        AddTo(_propertiesHost, "帧数", sequence.FrameCount.ToString(CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "帧率", sequence.Fps.ToString("0.###", CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "时长", InspectorFormat.Duration(sequence.FrameCount, sequence.Fps));
        AddTo(_propertiesHost, "循环", (sequence.Flags & StudioSequenceFlags.Looping) != 0 ? "是" : "否");
        AddTo(_propertiesHost, "活动", sequence.Activity.ToString(CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "活动权重", sequence.ActivityWeight.ToString(CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "运动类型", sequence.MotionType.ToString(CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "运动骨骼", sequence.MotionBone.ToString(CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "线性位移", InspectorFormat.Vector(sequence.LinearMovement));
        AddTo(_propertiesHost, "包围盒最小", InspectorFormat.Vector(sequence.BoundsMin));
        AddTo(_propertiesHost, "包围盒最大", InspectorFormat.Vector(sequence.BoundsMax));
        AddTo(_propertiesHost, "序列组", sequence.SequenceGroup.ToString(CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "混合数", sequence.BlendCount.ToString(CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "混合父级", sequence.BlendParent.ToString(CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "下一序列", sequence.NextSequence.ToString(CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "入口节点", sequence.EntryNode.ToString(CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "出口节点", sequence.ExitNode.ToString(CultureInfo.InvariantCulture));
        AddTo(_propertiesHost, "节点标志", sequence.NodeFlags.ToString(CultureInfo.InvariantCulture));

        foreach (var blend in sequence.Blends)
        {
            AddTo(_propertiesHost, "混合轴", $"{InspectorFormat.MotionAxes(blend.Type)} · "
                + $"{blend.Start:0.###} → {blend.End:0.###}");
        }
        foreach (var pivot in sequence.Pivots)
        {
            AddTo(_propertiesHost, "支点", $"{InspectorFormat.Vector(pivot.Origin)} · 帧 {pivot.Start}–{pivot.End}");
        }

        var events = sequence.Events;
        if (events.Count == 0)
        {
            AddTo(_eventsHost, "状态", "此序列没有事件");
            return;
        }
        foreach (var item in events)
        {
            AddTo(_eventsHost, $"帧 {item.Frame}", $"事件 {item.Event} · 类型 {item.Type} · {item.Options}");
        }
    }

    private static void AddTo(StackPanel host, string label, string value)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(new TextBlock { Text = label, FontSize = 12, Opacity = 0.65 });
        var valueText = new TextBlock { Text = value, FontSize = 12, TextWrapping = TextWrapping.Wrap };
        Grid.SetColumn(valueText, 1);
        grid.Children.Add(valueText);
        host.Children.Add(grid);
    }
}

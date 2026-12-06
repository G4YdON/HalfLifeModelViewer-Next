using HalfLifeModelViewer.Rendering;
using HalfLifeModelViewer.GUI.Models;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using HalfLifeModelViewer.GUI.Controls;
using HalfLifeModelViewer.GUI.Services;

namespace HalfLifeModelViewer.GUI.Controls.Inspectors;

/// <summary>信息页基类：提供统一的字段行、分组与控件构造，所有页面以代码构建 UI。</summary>
internal abstract class InspectorPageBase : UserControl, IInspectorPage
{
    /// <summary>键值行的标签列宽度；所有信息页共用，保证左列对齐一致。</summary>
    protected const double LabelColumnWidth = 112;

    /// <summary>字号层级：页面标题 16（DocumentView）、分组标题 14、正文与控件 13。</summary>
    protected const double SectionFontSize = 14;

    protected const double BodyFontSize = 13;

    /// <summary>数值框并排一行时每列的最小宽度；放不下就折行，保证数字不被裁掉。</summary>
    private const double NumberEditorMinWidth = 84;

    private const double NumberEditorSpacing = 12;

    protected StackPanel Root { get; }
    protected DocumentTab? Tab { get; private set; }
    protected SceneView? Scene { get; private set; }
    protected bool Updating { get; private set; }

    protected InspectorPageBase()
    {
        Root = new StackPanel { Padding = new Thickness(12, 10, 12, 12), Spacing = 8 };
        Content = Root;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
    }

    public virtual void Bind(DocumentTab tab, SceneView scene)
    {
        Tab = tab;
        Scene = scene;
    }

    public abstract void Refresh();

    protected void EnterUpdating() => Updating = true;

    protected void LeaveUpdating() => Updating = false;

    protected void ClearContent() => Root.Children.Clear();

    protected TextBlock AddSection(string text)
    {
        var block = new TextBlock
        {
            Text = text,
            Margin = new Thickness(0, 16, 0, 6),
            FontSize = SectionFontSize,
            FontWeight = FontWeights.SemiBold,
        };
        Root.Children.Add(block);
        return block;
    }

    /// <summary>
    /// 一行只读键值。值文本支持点击/右键复制；<paramref name="copyValue"/> 用于显示文本
    /// 与实际值不同的场合（例如带单位的时长），为 null 时复制显示文本。
    /// </summary>
    protected TextBlock AddRow(string label, string value, string? copyValue = null)
        => AddRowTo(Root, label, value, copyValue);

    /// <summary>把一行只读键值加到指定容器；值文本同样支持点击复制。</summary>
    protected static TextBlock AddRowTo(StackPanel host, string label, string value, string? copyValue = null)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelColumnWidth) });
        // 值列使用星号宽度，使长文本按卡片实际宽度换行而不是撑宽面板。
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        grid.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = BodyFontSize,
            Opacity = 0.65,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 20,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var valueText = new TextBlock
        {
            Text = value,
            FontSize = BodyFontSize,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 20,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            VerticalAlignment = VerticalAlignment.Center,
        };
        CopySupport.Attach(valueText, copyValue);
        Grid.SetColumn(valueText, 1);
        grid.Children.Add(valueText);

        host.Children.Add(grid);
        return valueText;
    }

    protected CheckBox AddCheck(string label, bool value, Action<bool> onChanged)
    {
        CheckBox box = CreateCheck(label, value, onChanged);
        Root.Children.Add(box);
        return box;
    }

    /// <summary>把多个复选框等宽排在同一行后加入页面。</summary>
    protected void AddCheckRow(params CheckBox[] checks)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        for (int i = 0; i < checks.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(checks[i], i);
            grid.Children.Add(checks[i]);
        }

        Root.Children.Add(grid);
    }

    /// <summary>只构造复选框，不加入页面；用于一行放多个复选框的布局。</summary>
    protected CheckBox CreateCheck(string label, bool value, Action<bool> onChanged)
    {
        var box = new CheckBox { Content = label, IsChecked = value, FontSize = BodyFontSize };
        box.Click += (_, _) =>
        {
            if (!Updating)
            {
                onChanged(box.IsChecked == true);
            }
        };
        return box;
    }

    /// <summary>
    /// Structure 页的条目下拉框：首项 None，其后为单个条目。
    /// 选中项通过回调交给页面，<see langword="null"/> 表示未选中任何条目。
    /// </summary>
    protected ComboBox AddEntrySelector(
        string label,
        IReadOnlyList<string> items,
        int? selected,
        Action<int?> onSelected)
        => AddCombo(label, combo =>
        {
            combo.Items.Add(Strings.Get("Common_None"));
            foreach (string item in items)
            {
                combo.Items.Add(item);
            }

            combo.SelectedIndex = selected is int index && index >= 0 && index < items.Count
                ? index + 1
                : 0;

            // 先赋值 SelectedIndex 再订阅，构造期间不会触发回调。
            combo.SelectionChanged += (_, _) =>
            {
                if (Updating || combo.SelectedIndex < 0)
                {
                    return;
                }

                onSelected(combo.SelectedIndex == 0 ? null : combo.SelectedIndex - 1);
            };
        });

    protected ComboBox AddCombo(string label, Action<ComboBox> initialized)
    {
        Root.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = BodyFontSize,
            Opacity = 0.65,
            Margin = new Thickness(0, 6, 0, 2),
        });
        var combo = CreateCombo();
        initialized(combo);
        Root.Children.Add(combo);
        return combo;
    }

    protected ComboBox CreateCombo()
        => new() { HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = BodyFontSize };

    /// <summary>
    /// 多个数值框并排一行（各自带上方标签、等宽平分），数值改变时调用 <paramref name="commit"/>。
    /// 面板窄到放不下 <see cref="NumberEditorMinWidth"/> 时自动折行，避免右侧控件被裁切。
    /// 回填时请由页面自己的同步标志挡住提交。
    /// </summary>
    protected NumberBox[] AddNumberBoxRow(
        Action commit,
        params (string Label, double Minimum, double Maximum, double Step)[] fields)
    {
        var grid = new Grid { ColumnSpacing = NumberEditorSpacing, RowSpacing = 8 };
        var boxes = new NumberBox[fields.Length];
        var cells = new FrameworkElement[fields.Length];

        for (int i = 0; i < fields.Length; i++)
        {
            (string label, double minimum, double maximum, double step) = fields[i];

            var box = new NumberBox
            {
                FontSize = BodyFontSize,
                Minimum = minimum,
                Maximum = maximum,
                SmallChange = step,
                LargeChange = step * 10,
                SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Value = 0,
            };
            box.ValueChanged += (_, _) => commit();
            boxes[i] = box;

            var panel = new StackPanel();
            panel.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = BodyFontSize,
                Opacity = 0.65,
                Margin = new Thickness(0, 6, 0, 2),
            });
            panel.Children.Add(box);
            cells[i] = panel;
            grid.Children.Add(panel);
        }

        // 首次按单行排布；实际宽度确定后由 ArrangeNumberRow 决定折成几行。
        ArrangeNumberRow(grid, cells, double.PositiveInfinity);
        grid.SizeChanged += (_, e) => ArrangeNumberRow(grid, cells, e.NewSize.Width);

        Root.Children.Add(grid);
        return boxes;
    }

    /// <summary>按可用宽度把数值框重新排成多行；列数没变时不动，避免反复重建布局。</summary>
    private static void ArrangeNumberRow(Grid grid, IReadOnlyList<FrameworkElement> cells, double width)
    {
        int columns = double.IsInfinity(width) || width <= 0
            ? cells.Count
            : Math.Clamp(
                (int)((width + NumberEditorSpacing) / (NumberEditorMinWidth + NumberEditorSpacing)),
                1,
                cells.Count);

        if (grid.Tag is int current && current == columns)
        {
            return;
        }

        grid.Tag = columns;
        grid.ColumnDefinitions.Clear();
        grid.RowDefinitions.Clear();

        for (int column = 0; column < columns; column++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        int rows = (cells.Count + columns - 1) / columns;
        for (int row = 0; row < rows; row++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        for (int i = 0; i < cells.Count; i++)
        {
            Grid.SetRow(cells[i], i / columns);
            Grid.SetColumn(cells[i], i % columns);
        }
    }

    protected Slider AddSlider(string label, double maximum, double value, Action<double> onChanged, double stepFrequency = 1)
        => AddSliderInRange(label, 0, maximum, value, onChanged, stepFrequency);

    /// <summary>带下限的滑块；视场角这类区间不从 0 开始的参数使用。</summary>
    protected Slider AddSliderInRange(
        string label,
        double minimum,
        double maximum,
        double value,
        Action<double> onChanged,
        double stepFrequency = 1)
    {
        Root.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = BodyFontSize,
            Opacity = 0.65,
            Margin = new Thickness(0, 6, 0, 0),
        });
        var slider = new Slider
        {
            Maximum = maximum,
            Minimum = minimum,
            StepFrequency = stepFrequency,
            Value = value,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        slider.ValueChanged += (_, e) =>
        {
            if (!Updating)
            {
                onChanged(e.NewValue);
            }
        };
        Root.Children.Add(slider);
        return slider;
    }

    protected Button AddButton(string label, Action onClick)
    {
        var button = new Button { Content = label, FontSize = BodyFontSize, Margin = new Thickness(0, 8, 0, 0) };
        button.Click += (_, _) => onClick();
        Root.Children.Add(button);
        return button;
    }

    protected static void SetSettings(SceneView scene, RenderSettings settings) => scene.Settings = settings;
}

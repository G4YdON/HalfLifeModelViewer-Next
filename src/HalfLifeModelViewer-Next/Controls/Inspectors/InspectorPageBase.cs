using HalfLifeModelViewer.Rendering;
using HalfLifeModelViewer_Next.Models;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>信息页基类：提供统一的字段行、分组与控件构造，所有页面以代码构建 UI。</summary>
internal abstract class InspectorPageBase : UserControl, IInspectorPage
{
    /// <summary>键值行的标签列宽度；所有信息页共用，保证左列对齐一致。</summary>
    protected const double LabelColumnWidth = 112;

    /// <summary>字号层级：页面标题 16（DocumentView）、分组标题 14、正文与控件 13。</summary>
    protected const double SectionFontSize = 14;

    protected const double BodyFontSize = 13;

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

    protected TextBlock AddRow(string label, string value)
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
        Grid.SetColumn(valueText, 1);
        grid.Children.Add(valueText);

        Root.Children.Add(grid);
        return valueText;
    }

    protected CheckBox AddCheck(string label, bool value, Action<bool> onChanged)
    {
        CheckBox box = CreateCheck(label, value, onChanged);
        Root.Children.Add(box);
        return box;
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
            combo.Items.Add("None");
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

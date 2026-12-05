using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace HalfLifeModelViewer_Next.Controls;

/// <summary>
/// 分段模式控件：外层圆角胶囊，内部若干互斥的 <see cref="ToggleButton"/>，选中段用系统强调色。
/// 外观与底部时间轴的视角切换一致（样式定义在 App.xaml 的
/// <c>SegmentContainerStyle</c> / <c>SegmentToggleStyle</c> 里，XAML 与代码共用）。
/// 再次点击已选中的段不会取消选择。
/// </summary>
internal sealed class SegmentedControl : UserControl
{
    private readonly List<ToggleButton> _buttons = [];
    private readonly Grid _segments;
    private readonly Border _container;
    private bool _syncing;
    private int _selectedIndex = -1;

    /// <param name="options">各段的文字，从左到右。</param>
    public SegmentedControl(params string[] options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _container = new Border { Style = GetStyle("SegmentContainerStyle") };

        // 等分列：拉伸时每段平分整行宽度；不拉伸时按内容宽度排布（星号列在无约束测量下就是 Auto）。
        _segments = new Grid { ColumnSpacing = 2 };
        foreach (string option in options)
        {
            _segments.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var button = new ToggleButton
            {
                Content = option,
                Style = GetStyle("SegmentToggleStyle"),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
            };
            button.Click += (_, _) => OnSegmentClick(button);
            _buttons.Add(button);
            _segments.Children.Add(button);
        }

        int column = 0;
        foreach (ToggleButton button in _buttons)
        {
            Grid.SetColumn(button, column++);
        }

        _container.Child = _segments;
        Content = _container;
    }

    /// <summary>选中段变化时触发；读取 <see cref="SelectedIndex"/> 得到新值。</summary>
    public event EventHandler? SelectionChanged;

    /// <summary>当前选中段的下标；没有选中时为 -1。</summary>
    public int SelectedIndex => _selectedIndex;

    /// <summary>
    /// 让整个控件撑满可用宽度，各段等分。Textures 页这类需要与信息栏同宽的场合使用；
    /// 底部时间轴里保持按内容宽度、靠左对齐。
    /// </summary>
    public void StretchToWidth()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch;
        _container.HorizontalAlignment = HorizontalAlignment.Stretch;
    }

    /// <summary>选中最左一段并高亮，不触发 <see cref="SelectionChanged"/>。</summary>
    public void SelectFirst() => Select(0, notify: false);

    /// <summary>
    /// 选中指定段。<paramref name="notify"/> 为 true 时触发 <see cref="SelectionChanged"/>，
    /// 供程序化设置初始状态时使用 false，避免与调用方自己的初始化互相触发。
    /// </summary>
    public void Select(int index, bool notify = false)
    {
        if (index < 0 || index >= _buttons.Count)
        {
            return;
        }

        bool changed = index != _selectedIndex;
        _selectedIndex = index;

        _syncing = true;
        try
        {
            for (int i = 0; i < _buttons.Count; i++)
            {
                _buttons[i].IsChecked = i == index;
            }
        }
        finally
        {
            _syncing = false;
        }

        if (notify && changed)
        {
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnSegmentClick(ToggleButton button)
    {
        if (_syncing)
        {
            return;
        }

        int index = _buttons.IndexOf(button);
        if (index < 0)
        {
            return;
        }

        // 点击已选中的段时 ToggleButton 会先取消勾选，Select 会重新勾上，相机/显示模式不变。
        bool changed = index != _selectedIndex;
        Select(index, notify: false);
        if (changed)
        {
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private static Style GetStyle(string key)
        => Application.Current.Resources.TryGetValue(key, out object? value) && value is Style style
            ? style
            : throw new InvalidOperationException($"Missing style '{key}' in App.xaml.");
}

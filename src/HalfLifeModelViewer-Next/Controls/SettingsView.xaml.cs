using HalfLifeModelViewer_Next.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls;

/// <summary>
/// 设置页：修改抗锯齿与帧率上限。Cancel 丢弃改动并关闭，Apply 保存但不关闭，
/// OK 保存并关闭。保存由窗口回调完成，失败时返回 false 以保留当前页。
/// </summary>
public sealed partial class SettingsView : UserControl
{
    private readonly Func<AppSettings, bool> _apply;
    private AppSettings _baseline;

    public SettingsView(AppSettings settings, Func<AppSettings, bool> apply)
    {
        InitializeComponent();
        _apply = apply;
        _baseline = settings.Sanitized();
        BuildOptions();
        LoadFrom(_baseline);
    }

    /// <summary>请求关闭设置标签页。</summary>
    public event EventHandler? CloseRequested;

    private void BuildOptions()
    {
        ThemeCombo.Items.Add(new ComboBoxItem { Content = "Follow system", Tag = AppTheme.System });
        ThemeCombo.Items.Add(new ComboBoxItem { Content = "Light", Tag = AppTheme.Light });
        ThemeCombo.Items.Add(new ComboBoxItem { Content = "Dark", Tag = AppTheme.Dark });

        SampleCountCombo.Items.Add(new ComboBoxItem { Content = "Off (no MSAA)", Tag = 1 });
        SampleCountCombo.Items.Add(new ComboBoxItem { Content = "2x MSAA", Tag = 2 });
        SampleCountCombo.Items.Add(new ComboBoxItem { Content = "4x MSAA", Tag = 4 });
        SampleCountCombo.Items.Add(new ComboBoxItem { Content = "8x MSAA", Tag = 8 });

        // 0 表示不额外限帧，由合成器按显示器刷新率呈现；这里如实写成“显示器刷新率”。
        FrameRateCombo.Items.Add(new ComboBoxItem { Content = "Display refresh rate", Tag = 0 });
        foreach (int fps in new[] { 30, 60, 90, 120, 144, 240 })
        {
            FrameRateCombo.Items.Add(new ComboBoxItem { Content = $"{fps} FPS", Tag = fps });
        }

        OpenModeCombo.Items.Add(new ComboBoxItem { Content = "New tab in the running window", Tag = false });
        OpenModeCombo.Items.Add(new ComboBoxItem { Content = "New window (separate instance)", Tag = true });
    }

    private void LoadFrom(AppSettings settings)
    {
        SelectByTag(ThemeCombo, settings.Theme);
        SelectByTag(SampleCountCombo, settings.SampleCount);
        SelectByTag(FrameRateCombo, settings.FrameRateLimit);
        SelectByTag(OpenModeCombo, settings.OpenInNewInstance);
        BackgroundColorPicker.Color = SceneColor.ToColor(SceneColor.FromHex(settings.BackgroundColor));
    }

    /// <summary>标题栏按钮改了主题后同步下拉框，避免本页 Apply 时把旧值写回去。</summary>
    public void RefreshTheme(string theme)
    {
        _baseline = _baseline with { Theme = AppTheme.ToSetting(AppTheme.Parse(theme)) };
        SelectByTag(ThemeCombo, _baseline.Theme);
    }

    private static void SelectByTag(ComboBox combo, string tag)
    {
        foreach (var item in combo.Items.OfType<ComboBoxItem>())
        {
            if (item.Tag is string value && value == tag)
            {
                combo.SelectedItem = item;
                return;
            }
        }
    }

    private static void SelectByTag(ComboBox combo, int tag)
    {
        foreach (var item in combo.Items.OfType<ComboBoxItem>())
        {
            if (item.Tag is int value && value == tag)
            {
                combo.SelectedItem = item;
                return;
            }
        }
    }

    private static void SelectByTag(ComboBox combo, bool tag)
    {
        foreach (var item in combo.Items.OfType<ComboBoxItem>())
        {
            if (item.Tag is bool value && value == tag)
            {
                combo.SelectedItem = item;
                return;
            }
        }
    }

    private AppSettings ReadPending()
    {
        string theme = ThemeCombo.SelectedItem is ComboBoxItem { Tag: string tag } ? tag : _baseline.Theme;
        int sampleCount = SampleCountCombo.SelectedItem is ComboBoxItem { Tag: int sample } ? sample : _baseline.SampleCount;
        int frameRate = FrameRateCombo.SelectedItem is ComboBoxItem { Tag: int fps } ? fps : _baseline.FrameRateLimit;
        bool openInNewInstance = OpenModeCombo.SelectedItem is ComboBoxItem { Tag: bool flag } ? flag : _baseline.OpenInNewInstance;
        string background = SceneColor.ToHex(SceneColor.FromColor(BackgroundColorPicker.Color));
        return _baseline with
        {
            Theme = theme,
            SampleCount = sampleCount,
            FrameRateLimit = frameRate,
            OpenInNewInstance = openInNewInstance,
            BackgroundColor = background,
        };
    }

    /// <summary>保存并应用当前选项；返回 false 表示保存失败。</summary>
    private bool TryApply()
    {
        var pending = ReadPending();
        if (!_apply(pending))
        {
            return false;
        }

        _baseline = pending.Sanitized();
        return true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
        => CloseRequested?.Invoke(this, EventArgs.Empty);

    private void OnApplyClick(object sender, RoutedEventArgs e)
        => TryApply();

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        TryApply();
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }
}

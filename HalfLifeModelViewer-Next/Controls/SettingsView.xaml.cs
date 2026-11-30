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
        SampleCountCombo.Items.Add(new ComboBoxItem { Content = "Off (no MSAA)", Tag = 1 });
        SampleCountCombo.Items.Add(new ComboBoxItem { Content = "2x MSAA", Tag = 2 });
        SampleCountCombo.Items.Add(new ComboBoxItem { Content = "4x MSAA", Tag = 4 });
        SampleCountCombo.Items.Add(new ComboBoxItem { Content = "8x MSAA", Tag = 8 });

        FrameRateCombo.Items.Add(new ComboBoxItem { Content = "Unlimited (display refresh)", Tag = 0 });
        foreach (int fps in new[] { 30, 60, 90, 120, 144, 240 })
        {
            FrameRateCombo.Items.Add(new ComboBoxItem { Content = $"{fps} FPS", Tag = fps });
        }
    }

    private void LoadFrom(AppSettings settings)
    {
        SelectByTag(SampleCountCombo, settings.SampleCount);
        SelectByTag(FrameRateCombo, settings.FrameRateLimit);
        BackgroundColorPicker.Color = SceneColor.ToColor(SceneColor.FromHex(settings.BackgroundColor));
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

    private AppSettings ReadPending()
    {
        int sampleCount = SampleCountCombo.SelectedItem is ComboBoxItem { Tag: int sample } ? sample : _baseline.SampleCount;
        int frameRate = FrameRateCombo.SelectedItem is ComboBoxItem { Tag: int fps } ? fps : _baseline.FrameRateLimit;
        string background = SceneColor.ToHex(SceneColor.FromColor(BackgroundColorPicker.Color));
        return _baseline with
        {
            SampleCount = sampleCount,
            FrameRateLimit = frameRate,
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

using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using HalfLifeModelViewer.GUI.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

namespace HalfLifeModelViewer.GUI.Controls.Inspectors;

/// <summary>
/// 轻量调色板：只含一块光谱和一行十六进制输入，替代 <c>ColorPicker</c>。
/// 拖动时 <see cref="ColorChanged"/> 被合并到约 30 ms 一次（写入渲染设置），
/// 十六进制文本在停止拖动后才刷新，避免每个指针事件都触发一次文本布局。
/// </summary>
internal sealed partial class ColorPanel : UserControl
{
    private static readonly TimeSpan UpdateInterval = TimeSpan.FromMilliseconds(30);
    private static readonly long IdleTicks = Stopwatch.Frequency / 4;

    private readonly ColorSpectrum _spectrum;
    private readonly Slider _brightness;
    private readonly TextBox _hex;
    private readonly StackPanel _root;
    private DispatcherQueueTimer? _timer;
    private bool _settingColor;
    private bool _settingBrightness;
    private bool _settingHex;
    private bool _hasPending;
    private Windows.UI.Color _pending;
    private long _lastChangeTimestamp;

    public ColorPanel()
    {
        _spectrum = new ColorSpectrum
        {
            Shape = ColorSpectrumShape.Box,
            Components = ColorSpectrumComponents.HueSaturation,
            Height = 150,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        _spectrum.ColorChanged += OnSpectrumColorChanged;
        _spectrum.PointerReleased += OnSpectrumPointerFinished;
        _spectrum.PointerCaptureLost += OnSpectrumPointerFinished;

        _brightness = new Slider
        {
            Header = new TextBlock { Text = Strings.Get("Color_Brightness"), FontSize = 13, Opacity = 0.65 },
            Minimum = 0,
            Maximum = 100,
            StepFrequency = 1,
            Margin = new Thickness(0, 6, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        _brightness.ValueChanged += OnBrightnessChanged;

        _hex = new TextBox
        {
            FontSize = 13,
            Margin = new Thickness(0, 6, 0, 0),
            PlaceholderText = "#RRGGBB",
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        _hex.LostFocus += (_, _) => CommitHex();
        _hex.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Enter)
            {
                CommitHex();
            }
        };

        _root = new StackPanel();
        _root.Children.Add(_spectrum);
        _root.Children.Add(_brightness);
        _root.Children.Add(_hex);
        Content = _root;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        Unloaded += (_, _) => _timer?.Stop();
    }

    /// <summary>颜色被应用时触发；拖动期间最多每 30 ms 一次。</summary>
    public event Action<Windows.UI.Color>? ColorChanged;

    public Windows.UI.Color Color
    {
        get => _spectrum.Color;
        set
        {
            if (_spectrum.Color == value)
            {
                return;
            }

            _settingColor = true;
            try
            {
                _spectrum.Color = value;
            }
            finally
            {
                _settingColor = false;
            }

            SyncBrightness();
            SetHexText(value);
        }
    }

    private void OnSpectrumColorChanged(ColorSpectrum sender, ColorChangedEventArgs args)
    {
        if (_settingColor)
        {
            return;
        }

        SyncBrightness();
        Schedule(args.NewColor);
    }

    /// <summary>亮度滑条：光谱固定用色相/饱和度两维，第三维（value）单独用滑条调整。</summary>
    private void OnBrightnessChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_settingBrightness || _settingColor)
        {
            return;
        }

        // HsvColor 在 C# 投影里是 Vector4：X=色相(0–360)、Y=饱和度(0–1)、Z=亮度(0–1)、W=Alpha(0–1)。
        float value = (float)(e.NewValue / 100.0);
        var hsv = _spectrum.HsvColor;
        if (Math.Abs(hsv.Z - value) < 0.005f)
        {
            return;
        }

        hsv.Z = value;
        hsv.W = 1f;
        _settingColor = true;
        try
        {
            _spectrum.HsvColor = hsv;
        }
        finally
        {
            _settingColor = false;
        }

        Schedule(_spectrum.Color);
    }

    private void SyncBrightness()
    {
        _settingBrightness = true;
        try
        {
            _brightness.Value = _spectrum.HsvColor.Z * 100.0;
        }
        finally
        {
            _settingBrightness = false;
        }
    }

    /// <summary>松开鼠标：立即写出最终颜色并同步十六进制文本。</summary>
    private void OnSpectrumPointerFinished(object sender, PointerRoutedEventArgs e) => Flush();

    /// <summary>记录待写出的颜色；同一帧内的多次变化只写一次。</summary>
    private void Schedule(Windows.UI.Color color)
    {
        _pending = color;
        _hasPending = true;
        _lastChangeTimestamp = Stopwatch.GetTimestamp();
        EnsureTimer().Start();
    }

    private DispatcherQueueTimer EnsureTimer()
    {
        if (_timer is not null)
        {
            return _timer;
        }

        var queue = DispatcherQueue.GetForCurrentThread() ?? DispatcherQueue;
        _timer = queue.CreateTimer();
        _timer.Interval = UpdateInterval;
        _timer.IsRepeating = true;
        _timer.Tick += OnTick;
        return _timer;
    }

    private void OnTick(DispatcherQueueTimer sender, object args)
    {
        if (_hasPending)
        {
            Flush();
            return;
        }

        // 停止拖动后不再有颜色事件，再刷新十六进制文本并停掉定时器。
        if (_lastChangeTimestamp != 0 && Stopwatch.GetTimestamp() - _lastChangeTimestamp > IdleTicks)
        {
            SetHexText(_spectrum.Color);
            sender.Stop();
        }
    }

    private void Flush()
    {
        if (!_hasPending)
        {
            return;
        }

        _hasPending = false;
        _lastChangeTimestamp = Stopwatch.GetTimestamp();
        ColorChanged?.Invoke(_pending);
        EnsureTimer().Start();
    }

    /// <summary>十六进制输入框提交；无效输入恢复为当前颜色。</summary>
    private void CommitHex()
    {
        if (_settingHex)
        {
            return;
        }

        if (SceneColor.TryParseRgb(_hex.Text, out Vector3 rgb))
        {
            Color = SceneColor.ToColor(rgb);
            ColorChanged?.Invoke(Color);
            return;
        }

        SetHexText(_spectrum.Color);
    }

    private void SetHexText(Windows.UI.Color color)
    {
        _settingHex = true;
        try
        {
            _hex.Text = string.Create(
                CultureInfo.InvariantCulture,
                $"#{color.R:X2}{color.G:X2}{color.B:X2}");
        }
        finally
        {
            _settingHex = false;
        }
    }
}

using System.Globalization;
using System.Numerics;
using HalfLifeModelViewer.Rendering;
using HalfLifeModelViewer_Next.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>
/// 光照设置：光源方向用“水平 / 垂直角度”两个滑条调整，光色用调色器改；
/// 方向以单位向量存进 <see cref="RenderSettings.LightDirection"/>，角度只在这里换算。
/// </summary>
internal sealed class LightingPage : InspectorPageBase
{
    private double _yawDegrees;
    private double _pitchDegrees;
    private TextBlock? _yawReadout;
    private TextBlock? _pitchReadout;
    private TextBlock? _directionReadout;

    public override void Refresh()
    {
        ClearContent();
        if (Scene is null)
        {
            AddRow("Status", "No model open");
            return;
        }

        EnterUpdating();
        var settings = Scene.Settings;
        (_yawDegrees, _pitchDegrees) = LightAngles.ToAngles(settings.LightDirection);
        _yawReadout = null;
        _pitchReadout = null;
        _directionReadout = null;

        AddSection("Sky Light");
        AddSliderInRange(
            "Horizontal",
            LightAngles.MinimumYawDegrees,
            LightAngles.MaximumYawDegrees,
            _yawDegrees,
            value =>
            {
                _yawDegrees = value;
                ApplyAngles();
            });
        _yawReadout = AddReadout(Degrees(_yawDegrees));

        AddSliderInRange(
            "Vertical",
            LightAngles.MinimumPitchDegrees,
            LightAngles.MaximumPitchDegrees,
            _pitchDegrees,
            value =>
            {
                _pitchDegrees = value;
                ApplyAngles();
            });
        _pitchReadout = AddReadout(Degrees(_pitchDegrees));

        AddColorPicker("Light Color", settings.LightColor);
        _directionReadout = AddRow("Direction", InspectorFormat.Vector(settings.LightDirection));

        AddSection("Ambient");
        AddRow("Ambient Color", InspectorFormat.Color(settings.AmbientColor));

        AddSection("Shadow");
        AddCheck("Draw Shadows", settings.ShowShadows, v => Write(s => s with { ShowShadows = v }));
        AddSlider("Shadow Opacity", 1, settings.ShadowOpacity, v => Write(s => s with { ShadowOpacity = (float)v }), 0.05);
        AddCheck("Fix Shadow Z Fighting", settings.FixShadowZFighting, v => Write(s => s with { FixShadowZFighting = v }));

        LeaveUpdating();
    }

    /// <summary>两个滑条共用的写回：由当前角度重新求方向，并刷新只读读数。</summary>
    private void ApplyAngles()
    {
        var direction = LightAngles.FromAngles(_yawDegrees, _pitchDegrees);
        Write(s => s with { LightDirection = direction });

        if (_yawReadout is not null)
        {
            _yawReadout.Text = Degrees(_yawDegrees);
        }

        if (_pitchReadout is not null)
        {
            _pitchReadout.Text = Degrees(_pitchDegrees);
        }

        if (_directionReadout is not null)
        {
            _directionReadout.Text = InspectorFormat.Vector(direction);
        }
    }

    /// <summary>光色调色器：拖动时立即重绘；光照颜色不透明，不提供 alpha。</summary>
    private void AddColorPicker(string label, Vector3 color)
    {
        Root.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 12,
            Opacity = 0.65,
            Margin = new Thickness(0, 6, 0, 2),
        });

        var picker = new ColorPicker
        {
            Color = SceneColor.ToColor(color),
            IsAlphaEnabled = false,
            IsAlphaSliderVisible = false,
            IsAlphaTextInputVisible = false,
            IsColorChannelTextInputVisible = false,
            IsHexInputVisible = true,
            IsMoreButtonVisible = false,
            ColorSpectrumShape = ColorSpectrumShape.Box,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        picker.ColorChanged += (_, e) =>
        {
            if (!Updating)
            {
                Write(s => s with { LightColor = SceneColor.FromColorRgb(e.NewColor) });
            }
        };
        Root.Children.Add(picker);
    }

    /// <summary>滑条下方的角度读数。</summary>
    private TextBlock AddReadout(string text)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = 12,
            Opacity = 0.65,
            Margin = new Thickness(0, 0, 0, 4),
        };
        Root.Children.Add(block);
        return block;
    }

    private static string Degrees(double degrees)
        => degrees.ToString("0.0", CultureInfo.InvariantCulture) + "°";

    private void Write(Func<RenderSettings, RenderSettings> update)
    {
        if (Scene is not null)
        {
            Scene.Settings = update(Scene.Settings);
        }
    }
}

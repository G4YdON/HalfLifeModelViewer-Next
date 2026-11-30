using System.Numerics;
using HalfLifeModelViewer.Rendering;
using HalfLifeModelViewer_Next.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>场景背景色、Ground与Reference Overlay开关。</summary>
internal sealed class ScenePage : InspectorPageBase
{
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

        AddSection("Background");
        AddBackgroundPicker(settings.Background);

        AddSection("Ground");
        AddCheck("Show Ground", settings.ShowGround, v => Write(s => s with { ShowGround = v }));
        AddSlider("Tiling", 20, settings.GroundTiling, v => Write(s => s with { GroundTiling = (float)v }), 0.5);

        AddSection("Reference Overlay");
        AddCheck("Axes", settings.ShowAxes, v => Write(s => s with { ShowAxes = v }));
        AddCheck("Crosshair", settings.ShowCrosshair, v => Write(s => s with { ShowCrosshair = v }));
        AddCheck("Guidelines", settings.ShowReferenceLines, v => Write(s => s with { ShowReferenceLines = v }));
        AddCheck("Out of Bounds Area", settings.ShowOutOfBounds, v => Write(s => s with { ShowOutOfBounds = v }));
        AddSlider("Reference Aspect Ratio", 4, settings.ReferenceAspectRatio, v => Write(s => s with { ReferenceAspectRatio = (float)v }), 0.05);

        LeaveUpdating();
    }

    /// <summary>背景色调色器：只影响本标签，拖动时立即重绘。背景不透明，不提供 alpha。</summary>
    private void AddBackgroundPicker(Vector4 background)
    {
        Root.Children.Add(new TextBlock
        {
            Text = "Background Color",
            FontSize = 12,
            Opacity = 0.65,
            Margin = new Thickness(0, 6, 0, 2),
        });

        var picker = new ColorPicker
        {
            Color = SceneColor.ToColor(background),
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
                Write(s => s with { Background = SceneColor.FromColor(e.NewColor) });
            }
        };
        Root.Children.Add(picker);
    }

    private void Write(Func<RenderSettings, RenderSettings> update)
    {
        if (Scene is not null)
        {
            Scene.Settings = update(Scene.Settings);
        }
    }
}

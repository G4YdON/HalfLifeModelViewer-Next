using System.Numerics;
using HalfLifeModelViewer.Rendering;
using HalfLifeModelViewer.GUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer.GUI.Controls.Inspectors;

/// <summary>场景背景色、Ground与Reference Overlay开关。</summary>
internal sealed partial class ScenePage : InspectorPageBase
{
    public override void Refresh()
    {
        ClearContent();
        if (Scene is null)
        {
            AddRow(Strings.Get("Common_Status"), Strings.Get("Common_NoModelOpen"));
            return;
        }

        EnterUpdating();
        var settings = Scene.Settings;

        AddSection(Strings.Get("Scene_Background"));
        AddBackgroundPicker(settings.Background);

        AddSection(Strings.Get("Scene_Ground"));
        AddCheck(Strings.Get("Scene_ShowGround"), settings.ShowGround, v => Write(s => s with { ShowGround = v }));
        AddSlider(Strings.Get("Scene_Tiling"), 20, settings.GroundTiling, v => Write(s => s with { GroundTiling = (float)v }), 0.5);

        AddSection(Strings.Get("Scene_ReferenceOverlay"));
        AddCheck(Strings.Get("Scene_Axes"), settings.ShowAxes, v => Write(s => s with { ShowAxes = v }));
        AddCheck(Strings.Get("Scene_Crosshair"), settings.ShowCrosshair, v => Write(s => s with { ShowCrosshair = v }));
        AddCheck(Strings.Get("Scene_Guidelines"), settings.ShowReferenceLines, v => Write(s => s with { ShowReferenceLines = v }));
        AddCheck(Strings.Get("Scene_OutOfBounds"), settings.ShowOutOfBounds, v => Write(s => s with { ShowOutOfBounds = v }));
        AddSlider(Strings.Get("Scene_ReferenceAspectRatio"), 4, settings.ReferenceAspectRatio, v => Write(s => s with { ReferenceAspectRatio = (float)v }), 0.05);

        LeaveUpdating();
    }

    /// <summary>背景色调色器：只影响本标签，拖动时立即重绘。背景不透明，不提供 alpha。</summary>
    private void AddBackgroundPicker(Vector4 background)
    {
        Root.Children.Add(new TextBlock
        {
            Text = Strings.Get("Scene_BackgroundColor"),
            FontSize = BodyFontSize,
            Opacity = 0.65,
            Margin = new Thickness(0, 6, 0, 2),
        });

        var panel = new ColorPanel { Color = SceneColor.ToColor(background) };
        panel.ColorChanged += color =>
        {
            if (!Updating)
            {
                Write(s => s with { Background = SceneColor.FromColor(color) });
            }
        };
        Root.Children.Add(panel);
    }

    private void Write(Func<RenderSettings, RenderSettings> update)
    {
        if (Scene is not null)
        {
            Scene.Settings = update(Scene.Settings);
        }
    }
}

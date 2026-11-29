using HalfLifeModelViewer.Rendering;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>光照设置。</summary>
internal sealed class LightingPage : InspectorPageBase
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

        AddSection("Sky Light");
        AddRow("Direction", InspectorFormat.Vector(settings.LightDirection));
        AddRow("Color", InspectorFormat.Color(settings.LightColor));
        AddRow("Ambient", InspectorFormat.Color(settings.AmbientColor));

        AddSection("Shadow");
        AddCheck("Draw Shadows", settings.ShowShadows, v => Write(s => s with { ShowShadows = v }));
        AddSlider("Shadow Opacity", 1, settings.ShadowOpacity, v => Write(s => s with { ShadowOpacity = (float)v }), 0.05);
        AddCheck("Fix Shadow Z Fighting", settings.FixShadowZFighting, v => Write(s => s with { FixShadowZFighting = v }));

        LeaveUpdating();
    }

    private void Write(Func<RenderSettings, RenderSettings> update)
    {
        if (Scene is not null)
        {
            Scene.Settings = update(Scene.Settings);
        }
    }
}

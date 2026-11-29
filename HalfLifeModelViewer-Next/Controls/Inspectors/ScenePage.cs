using HalfLifeModelViewer.Rendering;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>场景Background、Ground与Reference Overlay开关。</summary>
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
        AddCheck("Show Background", settings.ShowBackground, v => Write(s => s with { ShowBackground = v }));
        AddRow("Background Color", InspectorFormat.Color(settings.Background));

        AddSection("Ground");
        AddCheck("Show Ground", settings.ShowGround, v => Write(s => s with { ShowGround = v }));
        AddSlider("Tiling", 20, settings.GroundTiling, v => Write(s => s with { GroundTiling = (float)v }), 0.5);
        AddCheck("Mirror Model", settings.GroundMirror, v => Write(s => s with { GroundMirror = v }));

        AddSection("Reference Overlay");
        AddCheck("Axes", settings.ShowAxes, v => Write(s => s with { ShowAxes = v }));
        AddCheck("Crosshair", settings.ShowCrosshair, v => Write(s => s with { ShowCrosshair = v }));
        AddCheck("Guidelines", settings.ShowReferenceLines, v => Write(s => s with { ShowReferenceLines = v }));
        AddCheck("Out of Bounds Area", settings.ShowOutOfBounds, v => Write(s => s with { ShowOutOfBounds = v }));
        AddSlider("Reference Aspect Ratio", 4, settings.ReferenceAspectRatio, v => Write(s => s with { ReferenceAspectRatio = (float)v }), 0.05);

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

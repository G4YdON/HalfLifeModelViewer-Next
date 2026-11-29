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
            AddRow("状态", "没有打开的模型");
            return;
        }

        EnterUpdating();
        var settings = Scene.Settings;

        AddSection("光源");
        AddRow("方向", InspectorFormat.Vector(settings.LightDirection));
        AddRow("颜色", InspectorFormat.Color(settings.LightColor));
        AddRow("环境色", InspectorFormat.Color(settings.AmbientColor));

        AddSection("阴影");
        AddCheck("显示阴影", settings.ShowShadows, v => Write(s => s with { ShowShadows = v }));
        AddSlider("阴影不透明度", 1, settings.ShadowOpacity, v => Write(s => s with { ShadowOpacity = (float)v }), 0.05);
        AddCheck("阴影防闪烁", settings.FixShadowZFighting, v => Write(s => s with { FixShadowZFighting = v }));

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

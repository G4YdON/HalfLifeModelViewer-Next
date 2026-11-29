using HalfLifeModelViewer.Rendering;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>场景背景、地面与参考覆盖开关。</summary>
internal sealed class ScenePage : InspectorPageBase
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

        AddSection("背景");
        AddCheck("显示背景", settings.ShowBackground, v => Write(s => s with { ShowBackground = v }));
        AddRow("背景颜色", InspectorFormat.Color(settings.Background));

        AddSection("地面");
        AddCheck("显示地面", settings.ShowGround, v => Write(s => s with { ShowGround = v }));
        AddSlider("地面平铺", 20, settings.GroundTiling, v => Write(s => s with { GroundTiling = (float)v }), 0.5);
        AddCheck("地面镜像", settings.GroundMirror, v => Write(s => s with { GroundMirror = v }));

        AddSection("参考覆盖");
        AddCheck("坐标轴", settings.ShowAxes, v => Write(s => s with { ShowAxes = v }));
        AddCheck("准星", settings.ShowCrosshair, v => Write(s => s with { ShowCrosshair = v }));
        AddCheck("参考线", settings.ShowReferenceLines, v => Write(s => s with { ShowReferenceLines = v }));
        AddCheck("越界区域", settings.ShowOutOfBounds, v => Write(s => s with { ShowOutOfBounds = v }));
        AddSlider("参考宽高比", 4, settings.ReferenceAspectRatio, v => Write(s => s with { ReferenceAspectRatio = (float)v }), 0.05);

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

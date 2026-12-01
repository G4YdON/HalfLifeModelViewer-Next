using HalfLifeModelViewer.Rendering;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>模型Mirror变换。补齐现有 UI 未暴露的 Y、Z 轴。</summary>
internal sealed class TransformationPage : InspectorPageBase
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

        AddSection("Mirror");
        AddCheck("Mirror On X Axis", settings.MirrorX, v => Write(s => s with { MirrorX = v }));
        AddCheck("Mirror On Y Axis", settings.MirrorY, v => Write(s => s with { MirrorY = v }));
        AddCheck("Mirror On Z Axis", settings.MirrorZ, v => Write(s => s with { MirrorZ = v }));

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

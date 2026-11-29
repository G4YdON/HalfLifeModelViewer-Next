using HalfLifeModelViewer.Rendering;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>模型镜像变换。补齐现有 UI 未暴露的 Y、Z 轴。</summary>
internal sealed class TransformationPage : InspectorPageBase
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

        AddSection("镜像");
        AddCheck("镜像 X", settings.MirrorX, v => Write(s => s with { MirrorX = v }));
        AddCheck("镜像 Y", settings.MirrorY, v => Write(s => s with { MirrorY = v }));
        AddCheck("镜像 Z", settings.MirrorZ, v => Write(s => s with { MirrorZ = v }));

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

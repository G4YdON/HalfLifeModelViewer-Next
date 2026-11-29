using System.Globalization;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>相机参数与重置操作。</summary>
internal sealed class CamerasPage : InspectorPageBase
{
    public override void Refresh()
    {
        ClearContent();
        if (Scene is null)
        {
            AddRow("状态", "没有打开的模型");
            return;
        }

        var camera = Scene.Camera;

        AddSection("相机");
        AddRow("类型", camera.Kind.ToString());
        AddRow("轨道中心", InspectorFormat.Vector(camera.OrbitCenter));
        AddRow("距离", camera.Distance.ToString("0.##", CultureInfo.InvariantCulture));
        AddRow("偏航", camera.Yaw.ToString("0.#", CultureInfo.InvariantCulture));
        AddRow("俯仰", camera.Pitch.ToString("0.#", CultureInfo.InvariantCulture));
        AddRow("视场角", camera.FieldOfView.ToString("0.#", CultureInfo.InvariantCulture));

        AddButton("重置相机", () => Scene.ResetCamera());
    }
}

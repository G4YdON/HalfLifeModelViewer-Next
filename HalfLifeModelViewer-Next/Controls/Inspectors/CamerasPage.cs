using System.Globalization;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>Camera参数与重置操作。</summary>
internal sealed class CamerasPage : InspectorPageBase
{
    public override void Refresh()
    {
        ClearContent();
        if (Scene is null)
        {
            AddRow("Status", "No model open");
            return;
        }

        var camera = Scene.Camera;

        AddSection("Camera");
        AddRow("Type", camera.Kind.ToString());
        AddRow("Center", InspectorFormat.Vector(camera.OrbitCenter));
        AddRow("Distance", camera.Distance.ToString("0.##", CultureInfo.InvariantCulture));
        AddRow("Yaw", camera.Yaw.ToString("0.#", CultureInfo.InvariantCulture));
        AddRow("Pitch", camera.Pitch.ToString("0.#", CultureInfo.InvariantCulture));
        AddRow("Field Of View", camera.FieldOfView.ToString("0.#", CultureInfo.InvariantCulture));

        AddButton("Reset Camera", () => Scene.ResetCamera());
    }
}

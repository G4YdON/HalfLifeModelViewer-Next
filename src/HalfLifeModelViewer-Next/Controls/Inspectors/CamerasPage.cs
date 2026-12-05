using System.Globalization;
using HalfLifeModelViewer.Rendering;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>
/// 相机参数：类型、投影、视场角与只读读数，以及“视点第一人称”和“重置”两个操作。
/// 角度以度显示，弧度只在渲染层内部使用。
/// </summary>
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

        EnterUpdating();
        var camera = Scene.Camera;

        AddSection("Camera");
        AddTypeCombo(camera);
        AddProjectionCombo(camera);

        // 轨道相机由中心与距离定位，自由/第一人称相机直接用位置；后者的“视点”就是位置。
        bool orbit = camera.Kind == CameraKind.Orbit;
        AddRow(orbit ? "Center" : "Position", InspectorFormat.Vector(
            orbit ? camera.OrbitCenter : camera.GetEyePosition()));
        if (orbit)
        {
            AddRow("Distance", camera.Distance.ToString("0.##", CultureInfo.InvariantCulture));
        }

        AddRow("Yaw", Degrees(camera.Yaw), DegreesValue(camera.Yaw));
        AddRow("Pitch", Degrees(camera.Pitch), DegreesValue(camera.Pitch));
        if (orbit)
        {
            AddRow("Eye Position", InspectorFormat.Vector(camera.GetEyePosition()));
        }

        AddSection("Projection");
        AddSliderInRange(
            "Field Of View",
            CameraState.MinimumFieldOfViewDegrees,
            CameraState.MaximumFieldOfViewDegrees,
            camera.FieldOfView * CameraState.RadiansToDegrees,
            value => Scene!.SetFieldOfViewDegrees(value));

        AddSection("Navigation");
        if (camera.Kind == CameraKind.FirstPerson)
        {
            // 第一人称与参考项目一致：固定在世界原点、面朝 +X，鼠标与滚轮都不移动相机。
            AddRow("View", "Fixed at origin, facing +X");
        }
        else
        {
            AddRow("Drag", "Left: look · Right: pan");
            AddRow("Wheel", camera.Kind == CameraKind.Orbit
                ? "Zoom"
                : "Move forward / back");
        }

        AddButton("Use Eye Position", () =>
        {
            Scene!.SetCameraToEyePosition();
            Refresh();
        });
        AddButton("Reset Camera", () =>
        {
            Scene!.ResetCamera();
            Refresh();
        });

        LeaveUpdating();
    }

    private void AddTypeCombo(CameraState camera)
    {
        AddCombo("Type", combo =>
        {
            combo.Items.Add("Orbit");
            combo.Items.Add("Free");
            combo.Items.Add("First Person");
            combo.SelectedIndex = (int)camera.Kind;
            combo.SelectionChanged += (_, _) =>
            {
                if (Updating || combo.SelectedIndex < 0)
                {
                    return;
                }

                Scene?.SetCameraKind((CameraKind)combo.SelectedIndex);
                // 类型变了以后可见的行（Center / Position、Navigation 提示）不同，整页重建。
                DeferRefresh();
            };
        });
    }

    private void AddProjectionCombo(CameraState camera)
    {
        AddCombo("Projection", combo =>
        {
            combo.Items.Add("Perspective");
            combo.Items.Add("Orthographic");
            combo.SelectedIndex = (int)camera.Projection;
            combo.SelectionChanged += (_, _) =>
            {
                if (Updating || combo.SelectedIndex < 0)
                {
                    return;
                }

                Scene?.SetProjection((ProjectionKind)combo.SelectedIndex);
            };
        });
    }

    /// <summary>
    /// 在组合框的下拉选择事件里重建整页会移除正在发事件的控件，
    /// 因此延后到下一个消息循环执行。
    /// </summary>
    private void DeferRefresh()
    {
        if (!DispatcherQueue.TryEnqueue(Refresh))
        {
            Refresh();
        }
    }

    private static string Degrees(float radians) => DegreesValue(radians) + "°";

    /// <summary>只保留数值、不带单位，供复制到剪贴板使用。</summary>
    private static string DegreesValue(float radians)
    {
        // 规范化 -0，避免显示成 “-0.0”。
        float degrees = radians * CameraState.RadiansToDegrees;
        if (degrees == 0f)
        {
            degrees = 0f;
        }

        return degrees.ToString("0.0", CultureInfo.InvariantCulture);
    }
}

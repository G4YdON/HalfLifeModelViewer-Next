using HalfLifeModelViewer.GUI.Services;
using System.Globalization;
using HalfLifeModelViewer.Rendering;
using Microsoft.UI.Xaml;

namespace HalfLifeModelViewer.GUI.Controls.Inspectors;

/// <summary>
/// 相机参数：类型、投影、视场角与只读读数，以及“视点第一人称”和“重置”两个操作。
/// 角度以度显示，弧度只在渲染层内部使用。
/// </summary>
internal sealed partial class CamerasPage : InspectorPageBase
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
        var camera = Scene.Camera;

        AddSection(Strings.Get("Camera_Section"));
        AddTypeSelector(camera);

        // 轨道相机由中心与距离定位，自由/第一人称相机直接用位置；后者的“视点”就是位置。
        bool orbit = camera.Kind == CameraKind.Orbit;
        AddRow(orbit ? Strings.Get("Camera_Center") : Strings.Get("Camera_Position"), InspectorFormat.Vector(
            orbit ? camera.OrbitCenter : camera.GetEyePosition()));
        if (orbit)
        {
            AddRow(Strings.Get("Camera_Distance"), camera.Distance.ToString("0.##", CultureInfo.InvariantCulture));
        }

        AddRow(Strings.Get("Camera_Yaw"), Degrees(camera.Yaw), DegreesValue(camera.Yaw));
        AddRow(Strings.Get("Camera_Pitch"), Degrees(camera.Pitch), DegreesValue(camera.Pitch));
        if (orbit)
        {
            AddRow(Strings.Get("Camera_EyePosition"), InspectorFormat.Vector(camera.GetEyePosition()));
        }

        AddSection(Strings.Get("Camera_Projection"));
        AddProjectionSelector(camera);
        AddSliderInRange(
            Strings.Get("Camera_FieldOfView"),
            CameraState.MinimumFieldOfViewDegrees,
            CameraState.MaximumFieldOfViewDegrees,
            camera.FieldOfView * CameraState.RadiansToDegrees,
            value => Scene!.SetFieldOfViewDegrees(value));

        AddSection(Strings.Get("Camera_Navigation"));
        if (camera.Kind == CameraKind.FirstPerson)
        {
            // 第一人称与参考项目一致：固定在世界原点、面朝 +X，鼠标与滚轮都不移动相机。
            AddRow(Strings.Get("Camera_View"), Strings.Get("Camera_FixedAtOrigin"));
        }
        else
        {
            AddRow(Strings.Get("Camera_Drag"), Strings.Get("Camera_DragHelp"));
            AddRow(Strings.Get("Camera_Wheel"), camera.Kind == CameraKind.Orbit
                ? Strings.Get("Camera_Zoom")
                : Strings.Get("Camera_MoveForwardBack"));
        }

        AddButton(Strings.Get("Camera_UseEyePosition"), () =>
        {
            Scene!.SetCameraToEyePosition();
            Refresh();
        });
        AddButton(Strings.Get("Camera_Reset"), () =>
        {
            Scene!.ResetCamera();
            Refresh();
        });

        LeaveUpdating();
    }

    /// <summary>摄像机类型：与 Textures 页显示模式同为分段控件，整行等分、与信息栏同宽。</summary>
    private void AddTypeSelector(CameraState camera)
    {
        var selector = AddSegmentedSelector(Strings.Get("Camera_Orbit"), Strings.Get("Camera_Free"), Strings.Get("Camera_FirstPerson"));
        selector.Select((int)camera.Kind);
        selector.SelectionChanged += (_, _) =>
        {
            if (Updating || selector.SelectedIndex < 0)
            {
                return;
            }

            Scene?.SetCameraKind((CameraKind)selector.SelectedIndex);

            // 类型变了以后可见的行（Center / Position、Navigation 提示）不同，整页重建。
            DeferRefresh();
        };
    }

    /// <summary>投影方式：透视 / 正交。切换不影响可见行，不需要重建页面。</summary>
    private void AddProjectionSelector(CameraState camera)
    {
        var selector = AddSegmentedSelector(Strings.Get("Camera_Perspective"), Strings.Get("Camera_Orthographic"));
        selector.Select((int)camera.Projection);
        selector.SelectionChanged += (_, _) =>
        {
            if (Updating || selector.SelectedIndex < 0)
            {
                return;
            }

            Scene?.SetProjection((ProjectionKind)selector.SelectedIndex);
        };
    }

    /// <summary>建一个撑满整行、各段等分的分段控件并加入页面，风格与 Textures 页一致。</summary>
    private SegmentedControl AddSegmentedSelector(params string[] options)
    {
        var selector = new SegmentedControl(options)
        {
            Margin = new Thickness(0, 0, 0, 4),
        };
        selector.StretchToWidth();
        Root.Children.Add(selector);
        return selector;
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

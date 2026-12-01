using System.Globalization;
using HalfLifeModelViewer.Rendering;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>BoneController列表：显示全部或单独选中一个，并显示 Bone、Axis、Range。</summary>
internal sealed class BoneControllersPage : InspectorPageBase
{
    private int _detailStart;

    public override void Refresh()
    {
        ClearContent();
        if (Tab is null)
        {
            AddRow("Status", "No model open");
            return;
        }

        var settings = Scene?.Settings ?? RenderSettings.CreateDefault();
        AddCheck("Show All", settings.ShowBoneControllers,
            v => Write(s => s with { ShowBoneControllers = v }));

        var controllers = Tab.Document.BoneControllers;
        if (controllers.Count == 0)
        {
            AddRow("Status", "Model has no bone controllers");
            return;
        }

        var names = new string[controllers.Count];
        for (int i = 0; i < controllers.Count; i++)
        {
            names[i] = $"#{controllers[i].Index} ({BoneName(controllers[i].BoneIndex)})";
        }

        AddEntrySelector("Controller", names, settings.SelectedBoneController, index =>
        {
            Write(s => s with { SelectedBoneController = index });
            ShowController(index);
        });

        _detailStart = Root.Children.Count;
        ShowController(settings.SelectedBoneController);
    }

    private string BoneName(int boneIndex)
        => Tab?.Document.Bones.FirstOrDefault(b => b.Index == boneIndex)?.Name
            ?? boneIndex.ToString(CultureInfo.InvariantCulture);

    private void ShowController(int? index)
    {
        while (Root.Children.Count > _detailStart)
        {
            Root.Children.RemoveAt(Root.Children.Count - 1);
        }

        if (Tab is null)
        {
            return;
        }

        var controllers = Tab.Document.BoneControllers;
        if (index is not int value || (uint)value >= (uint)controllers.Count)
        {
            AddRow("Status", "Select a controller to inspect");
            return;
        }

        var controller = controllers[value];

        AddSection("Properties");
        AddRow("Index", controller.Index.ToString(CultureInfo.InvariantCulture));
        AddRow("Bone", BoneName(controller.BoneIndex));
        AddRow("Bone Index", controller.BoneIndex.ToString(CultureInfo.InvariantCulture));
        AddRow("Axis", InspectorFormat.MotionAxes(controller.Type));
        AddRow("User Index", controller.UserIndex.ToString(CultureInfo.InvariantCulture));

        AddSection("Range");
        AddRow("Start", controller.Start.ToString("0.###", CultureInfo.InvariantCulture));
        AddRow("End", controller.End.ToString("0.###", CultureInfo.InvariantCulture));
        AddRow("Rest", controller.Rest.ToString(CultureInfo.InvariantCulture));
    }

    private void Write(Func<RenderSettings, RenderSettings> update)
    {
        if (!Updating && Scene is not null)
        {
            Scene.Settings = update(Scene.Settings);
        }
    }
}

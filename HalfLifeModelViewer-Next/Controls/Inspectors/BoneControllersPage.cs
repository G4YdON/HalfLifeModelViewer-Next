using System.Globalization;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>BoneController列表：Bone、Axis、索引、Range与Rest。</summary>
internal sealed class BoneControllersPage : InspectorPageBase
{
    private ComboBox? _controllers;
    private int _detailStart;

    public override void Refresh()
    {
        ClearContent();
        _controllers = null;
        if (Tab is null)
        {
            AddRow("Status", "No model open");
            return;
        }

        var controllers = Tab.Document.BoneControllers;
        if (controllers.Count == 0)
        {
            AddRow("Status", "Model has no bone controllers");
            return;
        }

        _controllers = AddCombo("Controller", combo =>
        {
            for (int i = 0; i < controllers.Count; i++)
            {
                combo.Items.Add($"#{controllers[i].Index}");
            }
            combo.SelectedIndex = 0;
            combo.SelectionChanged += (_, _) => ShowController();
        });
        _detailStart = Root.Children.Count;
        ShowController();
    }

    private void ShowController()
    {
        if (_controllers is null || Tab is null || _controllers.SelectedIndex < 0)
        {
            return;
        }

        var controller = Tab.Document.BoneControllers[_controllers.SelectedIndex];

        while (Root.Children.Count > _detailStart)
        {
            Root.Children.RemoveAt(Root.Children.Count - 1);
        }

        string bone = Tab.Document.Bones.FirstOrDefault(b => b.Index == controller.BoneIndex)?.Name
            ?? controller.BoneIndex.ToString(CultureInfo.InvariantCulture);

        AddSection("Properties");
        AddRow("Index", controller.Index.ToString(CultureInfo.InvariantCulture));
        AddRow("Bone", bone);
        AddRow("Bone Index", controller.BoneIndex.ToString(CultureInfo.InvariantCulture));
        AddRow("Axis", InspectorFormat.MotionAxes(controller.Type));
        AddRow("User Index", controller.UserIndex.ToString(CultureInfo.InvariantCulture));

        AddSection("Range");
        AddRow("Start", controller.Start.ToString("0.###", CultureInfo.InvariantCulture));
        AddRow("End", controller.End.ToString("0.###", CultureInfo.InvariantCulture));
        AddRow("Rest", controller.Rest.ToString(CultureInfo.InvariantCulture));
    }
}

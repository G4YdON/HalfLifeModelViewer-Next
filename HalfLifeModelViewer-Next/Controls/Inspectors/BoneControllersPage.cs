using System.Globalization;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>骨骼控制器列表：骨骼、轴、索引、范围与静止值。</summary>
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
            AddRow("状态", "没有打开的模型");
            return;
        }

        var controllers = Tab.Document.BoneControllers;
        if (controllers.Count == 0)
        {
            AddRow("状态", "模型没有骨骼控制器");
            return;
        }

        _controllers = AddCombo("控制器", combo =>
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

        AddSection("属性");
        AddRow("序号", controller.Index.ToString(CultureInfo.InvariantCulture));
        AddRow("骨骼", bone);
        AddRow("骨骼序号", controller.BoneIndex.ToString(CultureInfo.InvariantCulture));
        AddRow("轴", InspectorFormat.MotionAxes(controller.Type));
        AddRow("用户索引", controller.UserIndex.ToString(CultureInfo.InvariantCulture));

        AddSection("范围");
        AddRow("起始", controller.Start.ToString("0.###", CultureInfo.InvariantCulture));
        AddRow("结束", controller.End.ToString("0.###", CultureInfo.InvariantCulture));
        AddRow("静止值", controller.Rest.ToString(CultureInfo.InvariantCulture));
    }
}

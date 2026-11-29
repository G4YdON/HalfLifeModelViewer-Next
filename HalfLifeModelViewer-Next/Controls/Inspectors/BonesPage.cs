using System.Globalization;
using HalfLifeModelViewer.Core.Mdl;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>骨骼列表与 6 轴静止值、缩放、控制器。</summary>
internal sealed class BonesPage : InspectorPageBase
{
    private ComboBox? _bones;
    private int _detailStart;
    private static readonly string[] Axes = { "X", "Y", "Z", "XR", "YR", "ZR" };

    public override void Refresh()
    {
        ClearContent();
        _bones = null;
        if (Tab is null)
        {
            AddRow("状态", "没有打开的模型");
            return;
        }

        var bones = Tab.Document.Bones;
        if (bones.Count == 0)
        {
            AddRow("状态", "模型没有骨骼");
            return;
        }

        _bones = AddCombo("骨骼", combo =>
        {
            for (int i = 0; i < bones.Count; i++)
            {
                combo.Items.Add($"{i}: {bones[i].Name}");
            }
            combo.SelectedIndex = 0;
            combo.SelectionChanged += (_, _) => ShowBone();
        });
        _detailStart = Root.Children.Count;
        ShowBone();
    }

    private void ShowBone()
    {
        if (_bones is null || Tab is null || _bones.SelectedIndex < 0)
        {
            return;
        }

        var bone = Tab.Document.Bones[_bones.SelectedIndex];

        // 移除上一次的详情，保留顶部的骨骼下拉框。
        while (Root.Children.Count > _detailStart)
        {
            Root.Children.RemoveAt(Root.Children.Count - 1);
        }

        AddSection("属性");
        AddRow("名称", bone.Name);
        AddRow("父骨骼", bone.Parent?.Name ?? "无");
        AddRow("父序号", bone.ParentIndex.ToString(CultureInfo.InvariantCulture));
        AddRow("标志", bone.Flags.ToString(CultureInfo.InvariantCulture));

        AddSection("轴数据");
        for (int i = 0; i < StudioBone.AxisCount; i++)
        {
            string controller = bone.Controllers[i] is { } c
                ? $"#{c.Index} ({InspectorFormat.MotionAxes(c.Type)})"
                : "无";
            AddRow(Axes[i], $"值 {bone.Values[i]:0.###} · 缩放 {bone.Scales[i]:0.###} · 控制器 {controller}");
        }
    }
}

using System.Globalization;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Rendering;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>Bone列表与 6 轴静止值、缩放、控制器。</summary>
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
            AddRow("Status", "No model open");
            return;
        }

        AddCheck("Show Bones", Scene?.Settings.ShowBones ?? false,
            v => Write(s => s with { ShowBones = v }));

        var bones = Tab.Document.Bones;
        if (bones.Count == 0)
        {
            AddRow("Status", "Model has no bones");
            return;
        }

        _bones = AddCombo("Bone", combo =>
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

        // 移除上一次的详情，保留顶部的Bone下拉框。
        while (Root.Children.Count > _detailStart)
        {
            Root.Children.RemoveAt(Root.Children.Count - 1);
        }

        AddSection("Properties");
        AddRow("Name", bone.Name);
        AddRow("Parent Bone", bone.Parent?.Name ?? "None");
        AddRow("Parent Index", bone.ParentIndex.ToString(CultureInfo.InvariantCulture));
        AddRow("Flags", bone.Flags.ToString(CultureInfo.InvariantCulture));

        AddSection("Axis Data");
        for (int i = 0; i < StudioBone.AxisCount; i++)
        {
            string controller = bone.Controllers[i] is { } c
                ? $"#{c.Index} ({InspectorFormat.MotionAxes(c.Type)})"
                : "None";
            AddRow(Axes[i], $"Value {bone.Values[i]:0.###} · Scale {bone.Scales[i]:0.###} · Controller {controller}");
        }
    }

    private void Write(Func<RenderSettings, RenderSettings> update)
    {
        if (!Updating && Scene is not null)
        {
            Scene.Settings = update(Scene.Settings);
        }
    }
}

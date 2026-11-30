using System.Globalization;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Rendering;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>Bone列表：显示全部或单独选中一根，并显示 6 轴静止值、缩放、控制器。</summary>
internal sealed class BonesPage : InspectorPageBase
{
    private int _detailStart;
    private static readonly string[] Axes = { "X", "Y", "Z", "XR", "YR", "ZR" };

    public override void Refresh()
    {
        ClearContent();
        if (Tab is null)
        {
            AddRow("Status", "No model open");
            return;
        }

        var settings = Scene?.Settings ?? RenderSettings.CreateDefault();
        AddCheck("Show All", settings.ShowBones, v => Write(s => s with { ShowBones = v }));

        var bones = Tab.Document.Bones;
        if (bones.Count == 0)
        {
            AddRow("Status", "Model has no bones");
            return;
        }

        var names = new string[bones.Count];
        for (int i = 0; i < bones.Count; i++)
        {
            names[i] = $"{i}: {bones[i].Name}";
        }

        AddEntrySelector("Bone", names, settings.SelectedBone, index =>
        {
            Write(s => s with { SelectedBone = index });
            ShowBone(index);
        });

        _detailStart = Root.Children.Count;
        ShowBone(settings.SelectedBone);
    }

    private void ShowBone(int? index)
    {
        while (Root.Children.Count > _detailStart)
        {
            Root.Children.RemoveAt(Root.Children.Count - 1);
        }

        if (Tab is null)
        {
            return;
        }

        var bones = Tab.Document.Bones;
        if (index is not int value || (uint)value >= (uint)bones.Count)
        {
            AddRow("Status", "Select a bone to inspect");
            return;
        }

        var bone = bones[value];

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

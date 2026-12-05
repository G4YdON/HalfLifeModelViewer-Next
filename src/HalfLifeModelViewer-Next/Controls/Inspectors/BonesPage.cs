using System.Globalization;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Rendering;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>
/// Bone列表：显示全部或单独选中一根，并显示 6 轴静止值、缩放、控制器。
/// 控件只构建一次，之后刷新只回填状态，避免切换页面或点选时重播控件动画。
/// </summary>
internal sealed class BonesPage : InspectorPageBase
{
    private static readonly string[] Axes = { "X", "Y", "Z", "XR", "YR", "ZR" };

    private CheckBox? _showAll;
    private CheckBox? _selectable;
    private ComboBox? _boneCombo;
    private int _detailStart;
    private int _builtBoneCount = -1;

    public override void Refresh()
    {
        if (Tab is null)
        {
            ShowStatus("No model open");
            return;
        }

        var bones = Tab.Document.Bones;
        if (bones.Count == 0)
        {
            ShowStatus("Model has no bones");
            return;
        }

        var settings = Scene?.Settings ?? RenderSettings.CreateDefault();
        if (_showAll is null || _boneCombo is null || _builtBoneCount != bones.Count)
        {
            Build(bones, settings);
        }

        Sync(settings);
    }

    private void ShowStatus(string message)
    {
        ClearContent();
        _showAll = null;
        _selectable = null;
        _boneCombo = null;
        _builtBoneCount = -1;
        _detailStart = 0;
        AddRow("Status", message);
    }

    private void Build(IReadOnlyList<StudioBone> bones, RenderSettings settings)
    {
        ClearContent();
        _detailStart = 0;
        _builtBoneCount = bones.Count;

        _showAll = AddCheck("Show All", settings.ShowBones, v => Write(s => s with { ShowBones = v }));
        _selectable = AddCheck("Selectable", Scene?.CanPickBones == true, v =>
        {
            if (Scene is not null)
            {
                Scene.CanPickBones = v;
            }
        });

        var names = new string[bones.Count];
        for (int i = 0; i < bones.Count; i++)
        {
            names[i] = $"#{i}: {bones[i].Name}";
        }

        _boneCombo = AddEntrySelector("Bone", names, settings.SelectedBone, index =>
        {
            Write(s => s with { SelectedBone = index });
            ShowBone(index);
        });

        _detailStart = Root.Children.Count;
        ShowBone(settings.SelectedBone);
    }

    /// <summary>把设置里的值回填到已有控件；值没变就不赋值，避免触发控件自身的选中动画。</summary>
    private void Sync(RenderSettings settings)
    {
        if (_showAll is not null && _showAll.IsChecked != settings.ShowBones)
        {
            _showAll.IsChecked = settings.ShowBones;
        }

        bool selectable = Scene?.CanPickBones == true;
        if (_selectable is not null && _selectable.IsChecked != selectable)
        {
            _selectable.IsChecked = selectable;
        }

        if (_boneCombo is null)
        {
            return;
        }

        int count = Tab?.Document.Bones.Count ?? 0;
        int wanted = settings.SelectedBone is int selected && selected >= 0 && selected < count
            ? selected + 1
            : 0;

        if (_boneCombo.SelectedIndex != wanted)
        {
            // 程序改动下拉框时基类回调会再写一次设置；用 Updating 挡掉，之后手动重建详情区。
            EnterUpdating();
            try
            {
                _boneCombo.SelectedIndex = wanted;
            }
            finally
            {
                LeaveUpdating();
            }

            ShowBone(settings.SelectedBone);
        }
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

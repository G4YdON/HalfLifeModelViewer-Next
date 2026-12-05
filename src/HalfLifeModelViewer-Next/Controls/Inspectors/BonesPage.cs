using System.Globalization;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Rendering;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>
/// Bone 列表：显示全部或单独选中一根，并显示 6 轴静止值、缩放、控制器。
/// 详情区只构建一次：没有选中条目时控件仍然显示，只是空白并禁用，
/// 与 Attachments / Bone Controllers 页的布局一致。之后刷新只回填状态。
/// </summary>
internal sealed class BonesPage : InspectorPageBase
{
    private static readonly string[] Axes = { "X", "Y", "Z", "XR", "YR", "ZR" };

    private CheckBox? _showAll;
    private CheckBox? _selectable;
    private ComboBox? _boneCombo;
    private int _builtBoneCount = -1;

    private TextBlock? _nameText;
    private TextBlock? _parentNameText;
    private TextBlock? _parentIndexText;
    private TextBlock? _flagsText;
    private readonly TextBlock?[] _axisTexts = new TextBlock?[StudioBone.AxisCount];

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
        _nameText = null;
        _parentNameText = null;
        _parentIndexText = null;
        _flagsText = null;
        Array.Clear(_axisTexts);
        AddRow("Status", message);
    }

    private void Build(IReadOnlyList<StudioBone> bones, RenderSettings settings)
    {
        ClearContent();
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
            SyncDetails(index);
        });

        // 详情区固定构建一次：没有选中条目时显示空白并禁用，而不是换成一行提示。
        AddSection("Properties");
        _nameText = AddRow("Name", string.Empty);
        _parentNameText = AddRow("Parent Bone", string.Empty);
        _parentIndexText = AddRow("Parent Index", string.Empty);
        _flagsText = AddRow("Flags", string.Empty);

        AddSection("Axis Data");
        for (int i = 0; i < StudioBone.AxisCount; i++)
        {
            _axisTexts[i] = AddRow(Axes[i], string.Empty);
        }

        SyncDetails(settings.SelectedBone);
    }

    /// <summary>把设置里的值回填到已有控件，并按选中项刷新详情。</summary>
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
            // 程序改动下拉框时基类回调会再写一次设置；用 Updating 挡掉，之后手动回填详情。
            EnterUpdating();
            try
            {
                _boneCombo.SelectedIndex = wanted;
            }
            finally
            {
                LeaveUpdating();
            }
        }

        SyncDetails(settings.SelectedBone);
    }

    /// <summary>回填选中骨骼的属性；没有选中条目时清空并禁用详情控件。</summary>
    private void SyncDetails(int? index)
    {
        var bones = Tab?.Document.Bones;
        bool enabled = bones is not null
            && index is int value
            && (uint)value < (uint)bones.Count;

        SetDetailsEnabled(enabled);

        if (!enabled)
        {
            _nameText!.Text = string.Empty;
            _parentNameText!.Text = string.Empty;
            _parentIndexText!.Text = string.Empty;
            _flagsText!.Text = string.Empty;
            foreach (TextBlock? text in _axisTexts)
            {
                if (text is not null)
                {
                    text.Text = string.Empty;
                }
            }

            return;
        }

        StudioBone bone = bones![index!.Value];
        _nameText!.Text = bone.Name;
        _parentNameText!.Text = bone.Parent?.Name ?? "None";
        _parentIndexText!.Text = bone.ParentIndex.ToString(CultureInfo.InvariantCulture);
        _flagsText!.Text = bone.Flags.ToString(CultureInfo.InvariantCulture);

        for (int i = 0; i < StudioBone.AxisCount; i++)
        {
            string controller = bone.Controllers[i] is { } c
                ? $"#{c.Index} ({InspectorFormat.MotionAxes(c.Type)})"
                : "None";
            _axisTexts[i]!.Text =
                $"Value {bone.Values[i]:0.###} · Scale {bone.Scales[i]:0.###} · Controller {controller}";
        }
    }

    private void SetDetailsEnabled(bool enabled)
    {
        if (_nameText is null || _parentNameText is null || _parentIndexText is null || _flagsText is null)
        {
            return;
        }

        // TextBlock 没有 IsEnabled，用透明度表现禁用状态（与其它页减弱文字的做法一致）。
        double opacity = enabled ? 1 : 0.4;
        _nameText.Opacity = opacity;
        _parentNameText.Opacity = opacity;
        _parentIndexText.Opacity = opacity;
        _flagsText.Opacity = opacity;
        foreach (TextBlock? text in _axisTexts)
        {
            if (text is not null)
            {
                text.Opacity = opacity;
            }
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

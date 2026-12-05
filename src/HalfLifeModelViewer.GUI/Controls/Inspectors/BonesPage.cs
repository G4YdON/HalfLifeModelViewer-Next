using System.Globalization;
using System.Numerics;
using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Rendering;
using HalfLifeModelViewer.GUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.System;

namespace HalfLifeModelViewer.GUI.Controls.Inspectors;

/// <summary>
/// Bone 列表：显示全部或单独选中一根，可编辑名称、Position / PositionScale / Rotation / RotationScale，
/// 并显示父骨骼、Flags 与 6 条轴上的控制器。详情区固定构建一次，没有选中条目时空白并禁用。
/// 修改通过撤销栈进入文档，保存时由 <c>StudioModelWriter</c> 写回骨骼表。
/// </summary>
internal sealed class BonesPage : InspectorPageBase
{
    private static readonly string[] Axes = { "X", "Y", "Z", "XR", "YR", "ZR" };

    private CheckBox? _showAll;
    private CheckBox? _selectable;
    private ComboBox? _boneCombo;
    private int _builtBoneCount = -1;
    private bool _syncing;

    private TextBox? _nameBox;
    private TextBlock? _parentNameText;
    private TextBlock? _parentIndexText;
    private TextBlock? _flagsText;
    private readonly TextBlock?[] _controllerTexts = new TextBlock?[StudioBone.AxisCount];
    private NumberBox[] _position = [];
    private NumberBox[] _positionScale = [];
    private NumberBox[] _rotation = [];
    private NumberBox[] _rotationScale = [];

    public override void Refresh()
    {
        if (Tab is null)
        {
            ShowStatus(Strings.Get("Common_NoModelOpen"));
            return;
        }

        var bones = Tab.Document.Bones;
        if (bones.Count == 0)
        {
            ShowStatus(Strings.Get("Bones_NoBones"));
            return;
        }

        var settings = Scene?.Settings ?? RenderSettings.CreateDefault();
        if (_showAll is null || _boneCombo is null || _builtBoneCount != bones.Count)
        {
            Build(settings);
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
        _nameBox = null;
        _parentNameText = null;
        _parentIndexText = null;
        _flagsText = null;
        Array.Clear(_controllerTexts);
        _position = [];
        _positionScale = [];
        _rotation = [];
        _rotationScale = [];
        AddRow(Strings.Get("Common_Status"), message);
    }

    private void Build(RenderSettings settings)
    {
        ClearContent();
        _builtBoneCount = Tab?.Document.Bones.Count ?? 0;

        _showAll = AddCheck(Strings.Get("Common_ShowAll"), settings.ShowBones, v => Write(s => s with { ShowBones = v }));
        _selectable = AddCheck(Strings.Get("Common_Selectable"), Scene?.CanPickBones == true, v =>
        {
            if (Scene is not null)
            {
                Scene.CanPickBones = v;
            }
        });

        var bones = Tab?.Document.Bones ?? Array.Empty<StudioBone>();
        var names = new string[bones.Count];
        for (int i = 0; i < bones.Count; i++)
        {
            names[i] = $"#{i}: {bones[i].Name}";
        }

        _boneCombo = AddEntrySelector(Strings.Get("Bones_Selector"), names, settings.SelectedBone, index =>
        {
            Write(s => s with { SelectedBone = index });
            SyncDetails(index);
        });

        // 详情区固定构建一次：没有选中条目时显示空白并禁用，而不是换成一行提示。
        AddSection(Strings.Get("Common_Properties"));
        _nameBox = AddNameEditor();
        _parentNameText = AddRow(Strings.Get("Bones_ParentBone"), string.Empty);
        _parentIndexText = AddRow(Strings.Get("Bones_ParentIndex"), string.Empty);
        _flagsText = AddRow(Strings.Get("Common_Flags"), string.Empty);

        AddSection(Strings.Get("Bones_Transform"));
        _position = AddNumberBoxRow(
            Commit,
            (Strings.Get("Bones_PosX"), -float.MaxValue, float.MaxValue, 1),
            (Strings.Get("Bones_PosY"), -float.MaxValue, float.MaxValue, 1),
            (Strings.Get("Bones_PosZ"), -float.MaxValue, float.MaxValue, 1));
        _positionScale = AddNumberBoxRow(
            Commit,
            (Strings.Get("Bones_PosScaleX"), -float.MaxValue, float.MaxValue, 0.1),
            (Strings.Get("Bones_PosScaleY"), -float.MaxValue, float.MaxValue, 0.1),
            (Strings.Get("Bones_PosScaleZ"), -float.MaxValue, float.MaxValue, 0.1));
        _rotation = AddNumberBoxRow(
            Commit,
            (Strings.Get("Bones_RotX"), -float.MaxValue, float.MaxValue, 1),
            (Strings.Get("Bones_RotY"), -float.MaxValue, float.MaxValue, 1),
            (Strings.Get("Bones_RotZ"), -float.MaxValue, float.MaxValue, 1));
        _rotationScale = AddNumberBoxRow(
            Commit,
            (Strings.Get("Bones_RotScaleX"), -float.MaxValue, float.MaxValue, 0.1),
            (Strings.Get("Bones_RotScaleY"), -float.MaxValue, float.MaxValue, 0.1),
            (Strings.Get("Bones_RotScaleZ"), -float.MaxValue, float.MaxValue, 0.1));

        AddSection(Strings.Get("Bones_Controllers"));
        for (int i = 0; i < StudioBone.AxisCount; i++)
        {
            _controllerTexts[i] = AddRow(Axes[i], string.Empty);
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

    /// <summary>名称输入框；回车或失焦时提交，非法名称回退到文件里的原值。</summary>
    private TextBox AddNameEditor()
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelColumnWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new TextBlock
        {
            Text = Strings.Get("Common_Name"),
            FontSize = BodyFontSize,
            Opacity = 0.65,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var box = new TextBox
        {
            FontSize = BodyFontSize,
            MaxLength = SetBonePropertiesCommand.MaxNameBytes,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Enter)
            {
                CommitName();
                e.Handled = true;
            }
        };
        box.LostFocus += (_, _) => CommitName();
        Grid.SetColumn(box, 1);
        grid.Children.Add(box);
        Root.Children.Add(grid);
        return box;
    }

    /// <summary>回填选中骨骼的属性；没有选中条目时清空并禁用详情控件。</summary>
    private void SyncDetails(int? index)
    {
        var bones = Tab?.Document.Bones;
        bool enabled = bones is not null
            && index is int value
            && (uint)value < (uint)bones.Count;

        SetEditorsEnabled(enabled);

        _syncing = true;
        try
        {
            if (!enabled)
            {
                _nameBox!.Text = string.Empty;
                _parentNameText!.Text = string.Empty;
                _parentIndexText!.Text = string.Empty;
                _flagsText!.Text = string.Empty;
                foreach (TextBlock? text in _controllerTexts)
                {
                    if (text is not null)
                    {
                        text.Text = string.Empty;
                    }
                }

                SetBoxes(_position, Vector3.Zero);
                SetBoxes(_positionScale, Vector3.Zero);
                SetBoxes(_rotation, Vector3.Zero);
                SetBoxes(_rotationScale, Vector3.Zero);
                return;
            }

            StudioBone bone = bones![index!.Value];

            if (_nameBox!.Text != bone.Name)
            {
                _nameBox.Text = bone.Name;
            }

            _parentNameText!.Text = bone.Parent?.Name ?? Strings.Get("Common_None");
            _parentIndexText!.Text = bone.ParentIndex.ToString(CultureInfo.InvariantCulture);
            _flagsText!.Text = bone.Flags.ToString(CultureInfo.InvariantCulture);

            SetBoxes(_position, new Vector3(bone.Values[0], bone.Values[1], bone.Values[2]));
            SetBoxes(_positionScale, new Vector3(bone.Scales[0], bone.Scales[1], bone.Scales[2]));
            SetBoxes(_rotation, new Vector3(bone.Values[3], bone.Values[4], bone.Values[5]));
            SetBoxes(_rotationScale, new Vector3(bone.Scales[3], bone.Scales[4], bone.Scales[5]));

            for (int i = 0; i < StudioBone.AxisCount; i++)
            {
                _controllerTexts[i]!.Text = bone.Controllers[i] is { } controller
                    ? $"#{controller.Index} ({InspectorFormat.MotionAxes(controller.Type)})"
                    : Strings.Get("Common_None");
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    private void SetEditorsEnabled(bool enabled)
    {
        if (_nameBox is null || _position.Length != 3)
        {
            return;
        }

        _nameBox.IsEnabled = enabled;
        foreach (NumberBox box in _position.Concat(_positionScale).Concat(_rotation).Concat(_rotationScale))
        {
            box.IsEnabled = enabled;
        }

        // TextBlock 没有 IsEnabled，用透明度表现禁用状态。
        double opacity = enabled ? 1 : 0.4;
        _parentNameText!.Opacity = opacity;
        _parentIndexText!.Opacity = opacity;
        _flagsText!.Opacity = opacity;
        foreach (TextBlock? text in _controllerTexts)
        {
            if (text is not null)
            {
                text.Opacity = opacity;
            }
        }
    }

    private static void SetBoxes(NumberBox[] boxes, Vector3 value)
    {
        float[] values = [value.X, value.Y, value.Z];
        for (int i = 0; i < boxes.Length; i++)
        {
            if ((float)boxes[i].Value != values[i])
            {
                boxes[i].Value = values[i];
            }
        }
    }

    /// <summary>提交名称修改；非法（过长、无法写入字段或重名）时回退到原值。</summary>
    private void CommitName()
    {
        if (_syncing || Updating || Tab is null || _nameBox is null)
        {
            return;
        }

        int? index = SelectedIndex();
        if (index is not int value)
        {
            return;
        }

        StudioBone bone = Tab.Document.Bones[value];
        string text = _nameBox.Text;
        if (text == bone.Name)
        {
            return;
        }

        if (!SetBonePropertiesCommand.IsValidName(Tab.Document, value, text))
        {
            _nameBox.Text = bone.Name;
            return;
        }

        Commit();
    }

    /// <summary>把编辑控件里的值提交成一条撤销命令；数值无效或没有变化时不做任何事。</summary>
    private void Commit()
    {
        if (_syncing || Updating || Tab is null)
        {
            return;
        }

        int? index = SelectedIndex();
        if (index is not int value)
        {
            return;
        }

        if (!TryReadEditors(value, out BoneState state))
        {
            // 输入不合法：退回文档里的值，避免留下无效状态。
            SyncDetails(value);
            return;
        }

        if (BoneState.From(Tab.Document.Bones[value]) == state)
        {
            return;
        }

        Tab.Undo.Execute(new SetBonePropertiesCommand(value, state));
    }

    private bool TryReadEditors(int index, out BoneState state)
    {
        state = default;

        if (Tab is null || _nameBox is null || _position.Length != 3)
        {
            return false;
        }

        string name = _nameBox.Text;
        if (!SetBonePropertiesCommand.IsValidName(Tab.Document, index, name))
        {
            return false;
        }

        if (!TryReadBoxes(_position, out Vector3 position)
            || !TryReadBoxes(_positionScale, out Vector3 positionScale)
            || !TryReadBoxes(_rotation, out Vector3 rotation)
            || !TryReadBoxes(_rotationScale, out Vector3 rotationScale))
        {
            return false;
        }

        state = new BoneState(name, position, positionScale, rotation, rotationScale);
        return true;
    }

    private static bool TryReadBoxes(NumberBox[] boxes, out Vector3 value)
    {
        value = default;
        if (boxes.Length != 3)
        {
            return false;
        }

        var numbers = new float[3];
        for (int i = 0; i < 3; i++)
        {
            double raw = boxes[i].Value;
            if (!double.IsFinite(raw) || !float.IsFinite((float)raw))
            {
                return false;
            }

            numbers[i] = (float)raw;
        }

        value = new Vector3(numbers[0], numbers[1], numbers[2]);
        return true;
    }

    private int? SelectedIndex()
    {
        if (_boneCombo is null || _boneCombo.SelectedIndex <= 0 || Tab is null)
        {
            return null;
        }

        int index = _boneCombo.SelectedIndex - 1;
        return (uint)index < (uint)Tab.Document.Bones.Count ? index : null;
    }

    private void Write(Func<RenderSettings, RenderSettings> update)
    {
        if (!Updating && Scene is not null)
        {
            Scene.Settings = update(Scene.Settings);
        }
    }
}

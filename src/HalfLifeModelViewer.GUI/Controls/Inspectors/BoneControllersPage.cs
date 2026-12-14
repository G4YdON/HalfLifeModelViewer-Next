using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Rendering;
using HalfLifeModelViewer.GUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer.GUI.Controls.Inspectors;

/// <summary>
/// BoneController 列表：与参考项目的 Bone Controllers 页一致，可编辑控制器的
/// Start / End / Rest / Index / Bone / Axis，并显示对应的 QC 命令；
/// Show All 与 Selectable 控制三维显示与鼠标点选。
/// 控件只构建一次，切换条目时只回填数值，避免重播控件动画。
/// </summary>
internal sealed partial class BoneControllersPage : InspectorPageBase
{
    private static readonly string[] AxisNames = ["X", "Y", "Z", "XR", "YR", "ZR"];

    private static readonly string[] UserIndexNames =
    [
        Strings.Get("BoneControllers_Index0"),
        Strings.Get("BoneControllers_Index1"),
        Strings.Get("BoneControllers_Index2"),
        Strings.Get("BoneControllers_Index3"),
        Strings.Get("BoneControllers_Mouth0"),
        Strings.Get("BoneControllers_Mouth1"),
        Strings.Get("BoneControllers_Mouth2"),
        Strings.Get("BoneControllers_Mouth3"),
    ];

    private CheckBox? _showAll;
    private CheckBox? _selectable;
    private ComboBox? _controllerCombo;
    private Slider? _valueSlider;
    private NumberBox? _valueBox;
    private NumberBox? _startBox;
    private NumberBox? _endBox;
    private NumberBox? _restBox;
    private ComboBox? _userIndexCombo;
    private ComboBox? _boneCombo;
    private ComboBox? _axisCombo;
    private TextBlock? _qcText;
    private int _builtControllerCount = -1;
    private bool _syncing;

    public override void Refresh()
    {
        if (Tab is null)
        {
            ShowStatus(Strings.Get("Common_NoModelOpen"));
            return;
        }

        var controllers = Tab.Document.BoneControllers;
        if (controllers.Count == 0)
        {
            ShowStatus(Strings.Get("BoneControllers_NoControllers"));
            return;
        }

        var settings = Scene?.Settings ?? RenderSettings.CreateDefault();
        if (_showAll is null || _controllerCombo is null || _builtControllerCount != controllers.Count)
        {
            Build(controllers, settings);
        }

        Sync(settings);
    }

    private void ShowStatus(string message)
    {
        ClearContent();
        _showAll = null;
        _selectable = null;
        _controllerCombo = null;
        _valueSlider = null;
        _valueBox = null;
        _startBox = null;
        _endBox = null;
        _restBox = null;
        _userIndexCombo = null;
        _boneCombo = null;
        _axisCombo = null;
        _qcText = null;
        _builtControllerCount = -1;
        AddRow(Strings.Get("Common_Status"), message);
    }

    private void Build(IReadOnlyList<StudioBoneController> controllers, RenderSettings settings)
    {
        ClearContent();
        _builtControllerCount = controllers.Count;

        _showAll = CreateCheck(Strings.Get("Common_ShowAll"), settings.ShowBoneControllers,
            v => Write(s => s with { ShowBoneControllers = v }));
        _selectable = CreateCheck(Strings.Get("Common_Selectable"), Scene?.CanPickBoneControllers == true, v =>
        {
            if (Scene is not null)
            {
                Scene.CanPickBoneControllers = v;
            }
        });
        AddCheckRow(_showAll, _selectable);

        var names = new string[controllers.Count];
        for (int i = 0; i < controllers.Count; i++)
        {
            names[i] = Strings.Format("BoneControllers_Item", i);
        }

        _controllerCombo = AddEntrySelector(Strings.Get("BoneControllers_Selector"), names, settings.SelectedBoneController, index =>
        {
            Write(s => s with { SelectedBoneController = index });
            SyncEditors(index);
        });

        AddValueEditor();
        AddSection(Strings.Get("Common_Properties"));

        NumberBox[] boxes = AddNumberBoxRow(
            Commit,
            (Strings.Get("BoneControllers_Start"), -float.MaxValue, float.MaxValue, 0.1),
            (Strings.Get("BoneControllers_End"), -float.MaxValue, float.MaxValue, 0.1),
            (Strings.Get("BoneControllers_Rest"), int.MinValue, int.MaxValue, 1));
        _startBox = boxes[0];
        _endBox = boxes[1];
        _restBox = boxes[2];

        _userIndexCombo = AddCombo(Strings.Get("Common_Index"), combo =>
        {
            foreach (string name in UserIndexNames)
            {
                combo.Items.Add(name);
            }

            combo.SelectionChanged += (_, _) => Commit();
        });

        _boneCombo = AddCombo(Strings.Get("Common_Bone"), combo =>
        {
            combo.Items.Add(Strings.Get("Common_None"));
            if (Tab is not null)
            {
                foreach (StudioBone bone in Tab.Document.Bones)
                {
                    combo.Items.Add($"#{bone.Index}: {bone.Name}");
                }
            }

            combo.SelectionChanged += (_, _) =>
            {
                if (_axisCombo is not null)
                {
                    _axisCombo.IsEnabled = combo.SelectedIndex > 0;
                }

                Commit();
            };
        });

        _axisCombo = AddCombo(Strings.Get("BoneControllers_Axis"), combo =>
        {
            foreach (string name in AxisNames)
            {
                combo.Items.Add(name);
            }

            combo.SelectionChanged += (_, _) => Commit();
        });

        AddSection(Strings.Get("Common_QC"));
        _qcText = AddRow(Strings.Get("Common_QCString"), string.Empty);
    }

    /// <summary>把设置与文档里的值回填到已有控件；值没变就不赋值，避免控件重播动画。</summary>
    private void Sync(RenderSettings settings)
    {
        if (_showAll is not null && _showAll.IsChecked != settings.ShowBoneControllers)
        {
            _showAll.IsChecked = settings.ShowBoneControllers;
        }

        bool selectable = Scene?.CanPickBoneControllers == true;
        if (_selectable is not null && _selectable.IsChecked != selectable)
        {
            _selectable.IsChecked = selectable;
        }

        if (_controllerCombo is null)
        {
            return;
        }

        int count = Tab?.Document.BoneControllers.Count ?? 0;
        int wanted = settings.SelectedBoneController is int selected && selected >= 0 && selected < count
            ? selected + 1
            : 0;

        if (_controllerCombo.SelectedIndex != wanted)
        {
            // 程序改动下拉框时基类回调会再写一次设置；用 Updating 挡掉。
            EnterUpdating();
            try
            {
                _controllerCombo.SelectedIndex = wanted;
            }
            finally
            {
                LeaveUpdating();
            }
        }

        SyncEditors(settings.SelectedBoneController);
    }

    /// <summary>按当前选中的控制器回填编辑控件；没有选中项时整组禁用。</summary>
    private void SyncEditors(int? controllerIndex)
    {
        bool enabled = controllerIndex is int index
            && Tab is not null
            && (uint)index < (uint)Tab.Document.BoneControllers.Count;

        SetEditorsEnabled(enabled);
        if (!enabled || Tab is null || controllerIndex is not int selected)
        {
            if (_qcText is not null)
            {
                _qcText.Text = string.Empty;
            }

            return;
        }

        StudioBoneController controller = Tab.Document.BoneControllers[selected];
        (int Bone, int Axis) attachment = FindAttachment(controller);

        _syncing = true;
        try
        {
            _startBox!.Value = controller.Start;
            _endBox!.Value = controller.End;
            _restBox!.Value = controller.Rest;
            _userIndexCombo!.SelectedIndex = Math.Clamp(controller.UserIndex, 0, UserIndexNames.Length - 1);
            _boneCombo!.SelectedIndex = attachment.Bone >= 0 ? attachment.Bone + 1 : 0;
            _axisCombo!.SelectedIndex = attachment.Axis >= 0 ? attachment.Axis : 0;

            StudioBone? bone = attachment.Bone >= 0 ? Tab.Document.Bones[attachment.Bone] : null;
            _qcText!.Text = InspectorFormat.BoneControllerQc(controller, bone);
        }
        finally
        {
            _syncing = false;
        }

        _axisCombo!.IsEnabled = attachment.Bone >= 0;
        SyncValueEditor(controller);
    }

    private void SetEditorsEnabled(bool enabled)
    {
        if (_startBox is null)
        {
            return;
        }

        _startBox.IsEnabled = enabled;
        _endBox!.IsEnabled = enabled;
        _restBox!.IsEnabled = enabled;
        _userIndexCombo!.IsEnabled = enabled;
        _boneCombo!.IsEnabled = enabled;
        _axisCombo!.IsEnabled = enabled;
        _valueSlider!.IsEnabled = enabled;
        _valueBox!.IsEnabled = enabled;
    }

    /// <summary>控制器在骨骼轴表里的连接；没有连接时返回 (-1, -1)。</summary>
    private (int Bone, int Axis) FindAttachment(StudioBoneController controller)
    {
        if (Tab is null)
        {
            return (-1, -1);
        }

        foreach (StudioBone bone in Tab.Document.Bones)
        {
            for (int axis = 0; axis < StudioBone.AxisCount; axis++)
            {
                if (ReferenceEquals(bone.Controllers[axis], controller))
                {
                    return (bone.Index, axis);
                }
            }
        }

        return (-1, -1);
    }

    /// <summary>把编辑控件里的值提交成一条撤销命令；数值无效或没有变化时不做任何事。</summary>
    private void Commit()
    {
        if (_syncing || Updating || Tab is null || _controllerCombo?.SelectedIndex is not int comboIndex || comboIndex <= 0)
        {
            return;
        }

        int controllerIndex = comboIndex - 1;
        if ((uint)controllerIndex >= (uint)Tab.Document.BoneControllers.Count || !TryReadEditor(controllerIndex, out var state))
        {
            return;
        }

        StudioBoneController controller = Tab.Document.BoneControllers[controllerIndex];
        if (BoneControllerState.From(controller) == state)
        {
            return;
        }

        Tab.Undo.Execute(new SetBoneControllerStateCommand(controllerIndex, state));
    }

    private bool TryReadEditor(int controllerIndex, out BoneControllerState state)
    {
        state = default;

        if (_startBox is null || _endBox is null || _restBox is null
            || _userIndexCombo is null || _boneCombo is null || _axisCombo is null)
        {
            return false;
        }

        double start = _startBox.Value;
        double end = _endBox.Value;
        double rest = _restBox.Value;
        if (!double.IsFinite(start) || !double.IsFinite(end) || !double.IsFinite(rest)
            || rest < int.MinValue || rest > int.MaxValue
            || !float.IsFinite((float)start) || !float.IsFinite((float)end))
        {
            return false;
        }

        int userIndex = Math.Clamp(_userIndexCombo.SelectedIndex, 0, UserIndexNames.Length - 1);
        int boneIndex = _boneCombo.SelectedIndex > 0 ? _boneCombo.SelectedIndex - 1 : -1;
        int axis = Math.Clamp(_axisCombo.SelectedIndex, 0, AxisNames.Length - 1);

        // 连接骨骼轴时 Type 是轴位标志；未连接时 Type = 0，与参考项目的写入规则一致。
        state = new BoneControllerState(
            (float)start,
            (float)end,
            (int)Math.Round(rest),
            userIndex,
            boneIndex >= 0 ? 1 << axis : 0,
            boneIndex);

        return true;
    }

    /// <summary>Value 行：滑条与数值框联动；只影响当前姿态，不写回模型、不进入撤销栈。</summary>
    private void AddValueEditor()
    {
        Root.Children.Add(new TextBlock
        {
            Text = Strings.Get("BoneControllers_Value"),
            FontSize = BodyFontSize,
            Opacity = 0.65,
            Margin = new Thickness(0, 6, 0, 2),
        });

        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });

        _valueSlider = new Slider
        {
            Minimum = 0,
            Maximum = 64,
            StepFrequency = 1,
            Value = 0,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _valueSlider.ValueChanged += (_, e) => CommitValue(e.NewValue);

        _valueBox = new NumberBox
        {
            FontSize = BodyFontSize,
            Minimum = 0,
            Maximum = 64,
            SmallChange = 1,
            LargeChange = 10,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden,
            VerticalAlignment = VerticalAlignment.Center,
            Value = 0,
        };
        _valueBox.ValueChanged += (_, _) => CommitValue(_valueBox.Value);

        Grid.SetColumn(_valueBox, 1);
        grid.Children.Add(_valueSlider);
        grid.Children.Add(_valueBox);
        Root.Children.Add(grid);
    }

    /// <summary>按选中控制器的类型与范围回填 Value 滑条：普通控制器用 Start–End，嘴部用 0–64。</summary>
    private void SyncValueEditor(StudioBoneController controller)
    {
        if (_valueSlider is null || _valueBox is null)
        {
            return;
        }

        bool mouth = controller.UserIndex >= 4;
        double minimum = mouth ? 0 : Math.Min(controller.Start, controller.End);
        double maximum = mouth ? 64 : Math.Max(controller.Start, controller.End);
        if (maximum - minimum < 1e-3)
        {
            maximum = minimum + 1e-3;
        }

        double value = mouth
            ? Scene?.MouthValue ?? 0
            : Scene?.GetControllerValue(controller.UserIndex) ?? 0;
        value = Math.Clamp(value, minimum, maximum);

        _syncing = true;
        try
        {
            _valueSlider.Minimum = minimum;
            _valueSlider.Maximum = maximum;
            _valueSlider.StepFrequency = mouth ? 1 : Math.Max(0.001, (maximum - minimum) / 100);
            _valueSlider.Value = value;

            _valueBox.Minimum = minimum;
            _valueBox.Maximum = maximum;
            _valueBox.SmallChange = mouth ? 1 : Math.Max(0.001, (maximum - minimum) / 100);
            _valueBox.LargeChange = _valueBox.SmallChange * 10;
            _valueBox.Value = value;
        }
        finally
        {
            _syncing = false;
        }
    }

    /// <summary>滑条与数值框联动，并把值交给三维视图实时重算姿态。</summary>
    private void CommitValue(double value)
    {
        if (_syncing || Updating || Tab is null
            || _controllerCombo?.SelectedIndex is not int comboIndex || comboIndex <= 0)
        {
            return;
        }

        int controllerIndex = comboIndex - 1;
        if ((uint)controllerIndex >= (uint)Tab.Document.BoneControllers.Count)
        {
            return;
        }

        StudioBoneController controller = Tab.Document.BoneControllers[controllerIndex];
        value = Math.Clamp(value, _valueSlider?.Minimum ?? value, _valueSlider?.Maximum ?? value);

        _syncing = true;
        try
        {
            if (_valueSlider is not null)
            {
                _valueSlider.Value = value;
            }

            if (_valueBox is not null)
            {
                _valueBox.Value = value;
            }
        }
        finally
        {
            _syncing = false;
        }

        Scene?.SetControllerValue(controller.UserIndex, (float)value);
    }

    private void Write(Func<RenderSettings, RenderSettings> update)
    {
        if (!Updating && Scene is not null)
        {
            Scene.Settings = update(Scene.Settings);
        }
    }
}

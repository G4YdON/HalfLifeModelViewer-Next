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
/// Attachment 列表：与参考项目 Attachments 页一致，可编辑目标附件的 Name / Bone / Origin；
/// Type 与三个 Vectors 在参考项目里也不可编辑，这里只读显示。
/// Show All 与 Selectable 控制三维显示与鼠标点选。控件只构建一次，切换条目时只回填数值，
/// 避免重播控件动画；名称在回车或失焦时提交，其余字段改动即提交。
/// </summary>
internal sealed class AttachmentsPage : InspectorPageBase
{
    private CheckBox? _showAll;
    private CheckBox? _selectable;
    private ComboBox? _attachmentCombo;
    private TextBox? _nameBox;
    private ComboBox? _boneCombo;
    private NumberBox? _originX;
    private NumberBox? _originY;
    private NumberBox? _originZ;
    private TextBlock? _indexText;
    private TextBlock? _typeText;
    private TextBlock? _vector0Text;
    private TextBlock? _vector1Text;
    private TextBlock? _vector2Text;
    private TextBlock? _qcText;
    private int _builtAttachmentCount = -1;
    private bool _syncing;

    public override void Refresh()
    {
        if (Tab is null)
        {
            ShowStatus(Strings.Get("Common_NoModelOpen"));
            return;
        }

        var attachments = Tab.Document.Attachments;
        if (attachments.Count == 0)
        {
            ShowStatus(Strings.Get("Attachments_NoAttachments"));
            return;
        }

        var settings = Scene?.Settings ?? RenderSettings.CreateDefault();
        if (_showAll is null || _attachmentCombo is null || _builtAttachmentCount != attachments.Count)
        {
            Build(attachments, settings);
        }

        Sync(settings);
    }

    private void ShowStatus(string message)
    {
        ClearContent();
        _showAll = null;
        _selectable = null;
        _attachmentCombo = null;
        _nameBox = null;
        _boneCombo = null;
        _originX = null;
        _originY = null;
        _originZ = null;
        _indexText = null;
        _typeText = null;
        _vector0Text = null;
        _vector1Text = null;
        _vector2Text = null;
        _qcText = null;
        _builtAttachmentCount = -1;
        AddRow(Strings.Get("Common_Status"), message);
    }

    private void Build(IReadOnlyList<StudioAttachment> attachments, RenderSettings settings)
    {
        ClearContent();
        _builtAttachmentCount = attachments.Count;

        _showAll = CreateCheck(Strings.Get("Common_ShowAll"), settings.ShowAttachments, v => Write(s => s with { ShowAttachments = v }));
        _selectable = CreateCheck(Strings.Get("Common_Selectable"), Scene?.CanPickAttachments == true, v =>
        {
            if (Scene is not null)
            {
                Scene.CanPickAttachments = v;
            }
        });
        AddCheckRow(_showAll, _selectable);

        var names = new string[attachments.Count];
        for (int i = 0; i < attachments.Count; i++)
        {
            names[i] = Strings.Format("Attachments_Item", i);
        }

        _attachmentCombo = AddEntrySelector(Strings.Get("Attachments_Selector"), names, settings.SelectedAttachment, index =>
        {
            Write(s => s with { SelectedAttachment = index });
            SyncEditors(index);
        });

        AddSection(Strings.Get("Common_Properties"));

        _nameBox = AddNameEditor();
        _boneCombo = AddCombo(Strings.Get("Common_Bone"), combo =>
        {
            if (Tab is not null)
            {
                foreach (StudioBone bone in Tab.Document.Bones)
                {
                    combo.Items.Add($"#{bone.Index}: {bone.Name}");
                }
            }

            combo.SelectionChanged += (_, _) => Commit();
        });

        NumberBox[] origin = AddNumberBoxRow(
            Commit,
            (Strings.Get("Common_X"), -float.MaxValue, float.MaxValue, 1),
            (Strings.Get("Common_Y"), -float.MaxValue, float.MaxValue, 1),
            (Strings.Get("Common_Z"), -float.MaxValue, float.MaxValue, 1));
        _originX = origin[0];
        _originY = origin[1];
        _originZ = origin[2];

        _indexText = AddRow(Strings.Get("Common_Index"), string.Empty);
        _typeText = AddRow(Strings.Get("Common_Type"), string.Empty);
        _vector0Text = AddRow(Strings.Format("Attachments_Vector", 0), string.Empty);
        _vector1Text = AddRow(Strings.Format("Attachments_Vector", 1), string.Empty);
        _vector2Text = AddRow(Strings.Format("Attachments_Vector", 2), string.Empty);

        AddSection(Strings.Get("Common_QC"));
        _qcText = AddRow(Strings.Get("Common_QCString"), string.Empty);
    }

    /// <summary>把设置里的值回填到已有控件；值没变就不赋值，避免触发控件自身的选中动画。</summary>
    private void Sync(RenderSettings settings)
    {
        if (_showAll is not null && _showAll.IsChecked != settings.ShowAttachments)
        {
            _showAll.IsChecked = settings.ShowAttachments;
        }

        bool selectable = Scene?.CanPickAttachments == true;
        if (_selectable is not null && _selectable.IsChecked != selectable)
        {
            _selectable.IsChecked = selectable;
        }

        if (_attachmentCombo is null)
        {
            return;
        }

        int count = Tab?.Document.Attachments.Count ?? 0;
        int wanted = settings.SelectedAttachment is int selected && selected >= 0 && selected < count
            ? selected + 1
            : 0;

        if (_attachmentCombo.SelectedIndex != wanted)
        {
            // 程序改动下拉框时基类回调会再写一次设置；用 Updating 挡掉。
            EnterUpdating();
            try
            {
                _attachmentCombo.SelectedIndex = wanted;
            }
            finally
            {
                LeaveUpdating();
            }
        }

        SyncEditors(settings.SelectedAttachment);
    }

    /// <summary>按当前选中的附件回填编辑控件；没有选中项时整组禁用并清空。</summary>
    private void SyncEditors(int? attachmentIndex)
    {
        bool enabled = attachmentIndex is int index
            && Tab is not null
            && (uint)index < (uint)Tab.Document.Attachments.Count;

        SetEditorsEnabled(enabled);

        _syncing = true;
        try
        {
            if (!enabled || Tab is null || attachmentIndex is not int selected)
            {
                _nameBox!.Text = string.Empty;
                _boneCombo!.SelectedIndex = -1;
                _originX!.Value = 0;
                _originY!.Value = 0;
                _originZ!.Value = 0;
                _indexText!.Text = string.Empty;
                _typeText!.Text = string.Empty;
                _vector0Text!.Text = string.Empty;
                _vector1Text!.Text = string.Empty;
                _vector2Text!.Text = string.Empty;
                _qcText!.Text = string.Empty;
                return;
            }

            StudioAttachment attachment = Tab.Document.Attachments[selected];

            if (_nameBox!.Text != attachment.Name)
            {
                _nameBox.Text = attachment.Name;
            }

            // 骨骼下拉框只列骨骼，因此下标就是骨骼序号；文件里的附件必然挂在某根骨骼上。
            _boneCombo!.SelectedIndex = attachment.BoneIndex;
            _originX!.Value = attachment.Origin.X;
            _originY!.Value = attachment.Origin.Y;
            _originZ!.Value = attachment.Origin.Z;
            _indexText!.Text = attachment.Index.ToString(CultureInfo.InvariantCulture);
            _typeText!.Text = attachment.Type.ToString(CultureInfo.InvariantCulture);
            _vector0Text!.Text = InspectorFormat.Vector(attachment.Vectors.ElementAtOrDefault(0));
            _vector1Text!.Text = InspectorFormat.Vector(attachment.Vectors.ElementAtOrDefault(1));
            _vector2Text!.Text = InspectorFormat.Vector(attachment.Vectors.ElementAtOrDefault(2));
            _qcText!.Text = InspectorFormat.AttachmentQc(attachment);
        }
        finally
        {
            _syncing = false;
        }
    }

    private void SetEditorsEnabled(bool enabled)
    {
        if (_nameBox is null)
        {
            return;
        }

        _nameBox.IsEnabled = enabled;
        _boneCombo!.IsEnabled = enabled;
        _originX!.IsEnabled = enabled;
        _originY!.IsEnabled = enabled;
        _originZ!.IsEnabled = enabled;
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
            MaxLength = SetAttachmentStateCommand.MaxNameBytes,
            PlaceholderText = Strings.Get("Common_Empty"),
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

    /// <summary>提交名称修改；非法（过长、无法写入字段或重名）时回退到原值。</summary>
    private void CommitName()
    {
        if (_syncing || Updating || Tab is null || _nameBox is null)
        {
            return;
        }

        if (_attachmentCombo?.SelectedIndex is not int comboIndex || comboIndex <= 0)
        {
            return;
        }

        int index = comboIndex - 1;
        if ((uint)index >= (uint)Tab.Document.Attachments.Count)
        {
            return;
        }

        StudioAttachment attachment = Tab.Document.Attachments[index];
        string text = _nameBox.Text;
        if (text == attachment.Name)
        {
            return;
        }

        if (!SetAttachmentStateCommand.IsValidName(Tab.Document, index, text))
        {
            _nameBox.Text = attachment.Name;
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

        if (_attachmentCombo?.SelectedIndex is not int comboIndex || comboIndex <= 0)
        {
            return;
        }

        int index = comboIndex - 1;
        if ((uint)index >= (uint)Tab.Document.Attachments.Count || !TryReadEditors(index, out AttachmentState state))
        {
            return;
        }

        if (AttachmentState.From(Tab.Document.Attachments[index]) == state)
        {
            return;
        }

        Tab.Undo.Execute(new SetAttachmentStateCommand(index, state));
    }

    private bool TryReadEditors(int index, out AttachmentState state)
    {
        state = default;

        if (Tab is null || _nameBox is null || _boneCombo is null
            || _originX is null || _originY is null || _originZ is null)
        {
            return false;
        }

        string name = _nameBox.Text;
        if (!SetAttachmentStateCommand.IsValidName(Tab.Document, index, name))
        {
            return false;
        }

        int boneIndex = _boneCombo.SelectedIndex;
        if ((uint)boneIndex >= (uint)Tab.Document.Bones.Count)
        {
            return false;
        }

        double x = _originX.Value;
        double y = _originY.Value;
        double z = _originZ.Value;
        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z)
            || !float.IsFinite((float)x) || !float.IsFinite((float)y) || !float.IsFinite((float)z))
        {
            return false;
        }

        state = new AttachmentState(name, boneIndex, new Vector3((float)x, (float)y, (float)z));
        return true;
    }

    private void Write(Func<RenderSettings, RenderSettings> update)
    {
        if (!Updating && Scene is not null)
        {
            Scene.Settings = update(Scene.Settings);
        }
    }
}

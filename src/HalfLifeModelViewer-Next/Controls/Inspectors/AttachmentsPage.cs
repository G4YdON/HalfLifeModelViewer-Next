using System.Globalization;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Rendering;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>
/// Attachment列表：显示全部或单独选中一个，并显示 Index、Type、Bone、Origin 与 QC 串。
/// 控件只构建一次，之后刷新只回填状态，避免切换页面或点选时重播控件动画。
/// </summary>
internal sealed class AttachmentsPage : InspectorPageBase
{
    private CheckBox? _showAll;
    private CheckBox? _selectable;
    private ComboBox? _attachmentCombo;
    private int _detailStart;
    private int _builtAttachmentCount = -1;

    public override void Refresh()
    {
        if (Tab is null)
        {
            ShowStatus("No model open");
            return;
        }

        var attachments = Tab.Document.Attachments;
        if (attachments.Count == 0)
        {
            ShowStatus("Model has no attachments");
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
        _builtAttachmentCount = -1;
        _detailStart = 0;
        AddRow("Status", message);
    }

    private void Build(IReadOnlyList<StudioAttachment> attachments, RenderSettings settings)
    {
        ClearContent();
        _detailStart = 0;
        _builtAttachmentCount = attachments.Count;

        _showAll = AddCheck("Show All", settings.ShowAttachments, v => Write(s => s with { ShowAttachments = v }));
        _selectable = AddCheck("Selectable", Scene?.CanPickAttachments == true, v =>
        {
            if (Scene is not null)
            {
                Scene.CanPickAttachments = v;
            }
        });

        var names = new string[attachments.Count];
        for (int i = 0; i < attachments.Count; i++)
        {
            names[i] = $"Attachment {i.ToString(CultureInfo.InvariantCulture)}";
        }

        _attachmentCombo = AddEntrySelector("Attachment", names, settings.SelectedAttachment, index =>
        {
            Write(s => s with { SelectedAttachment = index });
            ShowAttachment(index);
        });

        _detailStart = Root.Children.Count;
        ShowAttachment(settings.SelectedAttachment);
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
            // 程序改动下拉框时基类回调会再写一次设置；用 Updating 挡掉，之后手动重建详情区。
            EnterUpdating();
            try
            {
                _attachmentCombo.SelectedIndex = wanted;
            }
            finally
            {
                LeaveUpdating();
            }

            ShowAttachment(settings.SelectedAttachment);
        }
    }

    private void ShowAttachment(int? index)
    {
        while (Root.Children.Count > _detailStart)
        {
            Root.Children.RemoveAt(Root.Children.Count - 1);
        }

        if (Tab is null)
        {
            return;
        }

        var attachments = Tab.Document.Attachments;
        if (index is not int value || (uint)value >= (uint)attachments.Count)
        {
            AddRow("Status", "Select an attachment to inspect");
            return;
        }

        var attachment = attachments[value];

        AddSection("Properties");
        AddRow("Index", attachment.Index.ToString(CultureInfo.InvariantCulture));
        AddRow("Type", attachment.Type.ToString());
        AddRow("Bone", attachment.Bone?.Name ?? attachment.BoneIndex.ToString());
        AddRow("Origin", InspectorFormat.Vector(attachment.Origin));
        AddRow("Vector 0", InspectorFormat.Vector(attachment.Vectors.ElementAtOrDefault(0)));
        AddRow("Vector 1", InspectorFormat.Vector(attachment.Vectors.ElementAtOrDefault(1)));
        AddRow("Vector 2", InspectorFormat.Vector(attachment.Vectors.ElementAtOrDefault(2)));

        AddSection("QC");
        AddRow("QC String", InspectorFormat.AttachmentQc(attachment));
    }

    private void Write(Func<RenderSettings, RenderSettings> update)
    {
        if (!Updating && Scene is not null)
        {
            Scene.Settings = update(Scene.Settings);
        }
    }
}

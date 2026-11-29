using System.Globalization;
using HalfLifeModelViewer.Rendering;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>Attachment列表：Index、Type、Bone、Origin、向量与 QC 串。</summary>
internal sealed class AttachmentsPage : InspectorPageBase
{
    private ComboBox? _attachments;
    private int _detailStart;

    public override void Refresh()
    {
        ClearContent();
        _attachments = null;
        if (Tab is null)
        {
            AddRow("Status", "No model open");
            return;
        }

        AddCheck("Show Attachments", Scene?.Settings.ShowAttachments ?? false,
            v => Write(s => s with { ShowAttachments = v }));

        var attachments = Tab.Document.Attachments;
        if (attachments.Count == 0)
        {
            AddRow("Status", "Model has no attachments");
            return;
        }

        _attachments = AddCombo("Attachment", combo =>
        {
            for (int i = 0; i < attachments.Count; i++)
            {
                combo.Items.Add($"Attachment {i.ToString(CultureInfo.InvariantCulture)}");
            }
            combo.SelectedIndex = 0;
            combo.SelectionChanged += (_, _) => ShowAttachment();
        });
        _detailStart = Root.Children.Count;
        ShowAttachment();
    }

    private void ShowAttachment()
    {
        if (_attachments is null || Tab is null || _attachments.SelectedIndex < 0)
        {
            return;
        }

        var attachment = Tab.Document.Attachments[_attachments.SelectedIndex];

        while (Root.Children.Count > _detailStart)
        {
            Root.Children.RemoveAt(Root.Children.Count - 1);
        }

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

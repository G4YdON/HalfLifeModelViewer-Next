using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>Attachment列表：Name、Bone、Origin、向量与 QC 串。</summary>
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

        var attachments = Tab.Document.Attachments;
        if (attachments.Count == 0)
        {
            AddRow("Status", "Model has no attachments");
            return;
        }

        _attachments = AddCombo("Attachment", combo =>
        {
            foreach (var attachment in attachments)
            {
                combo.Items.Add(attachment.Name);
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
        AddRow("Name", attachment.Name);
        AddRow("Type", attachment.Type.ToString());
        AddRow("Bone", attachment.Bone?.Name ?? attachment.BoneIndex.ToString());
        AddRow("Origin", InspectorFormat.Vector(attachment.Origin));
        AddRow("Vector 0", InspectorFormat.Vector(attachment.Vectors.ElementAtOrDefault(0)));
        AddRow("Vector 1", InspectorFormat.Vector(attachment.Vectors.ElementAtOrDefault(1)));
        AddRow("Vector 2", InspectorFormat.Vector(attachment.Vectors.ElementAtOrDefault(2)));

        AddSection("QC");
        AddRow("QC String", InspectorFormat.AttachmentQc(attachment));
    }
}

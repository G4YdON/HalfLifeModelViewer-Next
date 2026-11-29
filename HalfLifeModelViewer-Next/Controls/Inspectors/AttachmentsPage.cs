using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>附件列表：名称、骨骼、原点、向量与 QC 串。</summary>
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
            AddRow("状态", "没有打开的模型");
            return;
        }

        var attachments = Tab.Document.Attachments;
        if (attachments.Count == 0)
        {
            AddRow("状态", "模型没有附件");
            return;
        }

        _attachments = AddCombo("附件", combo =>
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

        AddSection("属性");
        AddRow("名称", attachment.Name);
        AddRow("类型", attachment.Type.ToString());
        AddRow("骨骼", attachment.Bone?.Name ?? attachment.BoneIndex.ToString());
        AddRow("原点", InspectorFormat.Vector(attachment.Origin));
        AddRow("向量 0", InspectorFormat.Vector(attachment.Vectors.ElementAtOrDefault(0)));
        AddRow("向量 1", InspectorFormat.Vector(attachment.Vectors.ElementAtOrDefault(1)));
        AddRow("向量 2", InspectorFormat.Vector(attachment.Vectors.ElementAtOrDefault(2)));

        AddSection("QC");
        AddRow("声明", InspectorFormat.AttachmentQc(attachment));
    }
}

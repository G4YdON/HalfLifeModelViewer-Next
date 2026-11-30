using System.Globalization;
using HalfLifeModelViewer.Rendering;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>Attachment列表：显示全部或单独选中一个，并显示 Index、Type、Bone、Origin 与 QC 串。</summary>
internal sealed class AttachmentsPage : InspectorPageBase
{
    private int _detailStart;

    public override void Refresh()
    {
        ClearContent();
        if (Tab is null)
        {
            AddRow("Status", "No model open");
            return;
        }

        var settings = Scene?.Settings ?? RenderSettings.CreateDefault();
        AddCheck("Show All", settings.ShowAttachments, v => Write(s => s with { ShowAttachments = v }));

        var attachments = Tab.Document.Attachments;
        if (attachments.Count == 0)
        {
            AddRow("Status", "Model has no attachments");
            return;
        }

        var names = new string[attachments.Count];
        for (int i = 0; i < attachments.Count; i++)
        {
            names[i] = $"Attachment {i.ToString(CultureInfo.InvariantCulture)}";
        }

        AddEntrySelector("Attachment", names, settings.SelectedAttachment, index =>
        {
            Write(s => s with { SelectedAttachment = index });
            ShowAttachment(index);
        });

        _detailStart = Root.Children.Count;
        ShowAttachment(settings.SelectedAttachment);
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

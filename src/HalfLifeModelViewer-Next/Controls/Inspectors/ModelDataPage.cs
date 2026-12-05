using System.Globalization;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>Model Header、File与统计信息。</summary>
internal sealed class ModelDataPage : InspectorPageBase
{
    public override void Refresh()
    {
        ClearContent();
        if (Tab is null)
        {
            AddRow("Status", "No model open");
            return;
        }

        var document = Tab.Document;
        var header = document.Header;

        AddSection("File");
        AddRow("Name", Tab.Title);
        AddRow("Path", Tab.SourcePath);
        AddRow("Size", InspectorFormat.FileSize(Tab.SourcePath), FileSizeBytes(Tab.SourcePath));

        AddSection("Model Header");
        AddRow("Internal Name", header.Name);
        AddRow("ID / Version", $"{header.Id} / {header.Version}");
        AddRow("Declared Length", header.Length.ToString(CultureInfo.InvariantCulture));
        AddRow("Eye Position", InspectorFormat.Vector(header.EyePosition));
        AddRow("Bounding Box Min", InspectorFormat.Vector(header.Min));
        AddRow("Bounding Box Max", InspectorFormat.Vector(header.Max));
        AddRow("Clipping Box Min", InspectorFormat.Vector(header.ClipMin));
        AddRow("Clipping Box Max", InspectorFormat.Vector(header.ClipMax));
        AddRow("Flags", InspectorFormat.ModelFlags(header.Flags));

        AddSection("Structure Counts");
        AddRow("Bones", document.Bones.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("Bone Controllers", document.BoneControllers.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("Hitboxes", document.Hitboxes.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("Sequences", document.Sequences.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("Sequence Groups", document.SequenceGroups.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("Textures", document.Textures.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("Skin Families", document.SkinFamilies.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("Body Parts", document.BodyParts.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("Attachments", document.Attachments.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("Transitions", document.Transitions.Count.ToString(CultureInfo.InvariantCulture));

        AddSection("Diagnostics");
        if (Tab.Diagnostics.Count == 0)
        {
            AddRow("Status", "None");
        }
        else
        {
            foreach (var diagnostic in Tab.Diagnostics)
            {
                AddRow(diagnostic.Severity.ToString(), diagnostic.Message);
            }
        }
    }

    /// <summary>文件大小的原始字节数，供复制到剪贴板使用；读取失败时退回显示文本。</summary>
    private static string? FileSizeBytes(string path)
    {
        try
        {
            return new FileInfo(path).Length.ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

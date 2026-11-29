using System.Globalization;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>模型头、文件与统计信息。</summary>
internal sealed class ModelDataPage : InspectorPageBase
{
    public override void Refresh()
    {
        ClearContent();
        if (Tab is null)
        {
            AddRow("状态", "没有打开的模型");
            return;
        }

        var document = Tab.Document;
        var header = document.Header;

        AddSection("文件");
        AddRow("名称", Tab.Title);
        AddRow("路径", Tab.SourcePath);
        AddRow("大小", InspectorFormat.FileSize(Tab.SourcePath));

        AddSection("模型头");
        AddRow("内部名称", header.Name);
        AddRow("ID / 版本", $"{header.Id} / {header.Version}");
        AddRow("声明长度", header.Length.ToString(CultureInfo.InvariantCulture));
        AddRow("视点", InspectorFormat.Vector(header.EyePosition));
        AddRow("包围盒最小", InspectorFormat.Vector(header.Min));
        AddRow("包围盒最大", InspectorFormat.Vector(header.Max));
        AddRow("裁剪盒最小", InspectorFormat.Vector(header.ClipMin));
        AddRow("裁剪盒最大", InspectorFormat.Vector(header.ClipMax));
        AddRow("标志", InspectorFormat.ModelFlags(header.Flags));

        AddSection("结构计数");
        AddRow("骨骼", document.Bones.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("骨骼控制器", document.BoneControllers.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("碰撞盒", document.Hitboxes.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("序列", document.Sequences.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("序列组", document.SequenceGroups.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("纹理", document.Textures.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("皮肤族", document.SkinFamilies.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("身体部件", document.BodyParts.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("附件", document.Attachments.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("过渡", document.Transitions.Count.ToString(CultureInfo.InvariantCulture));

        AddSection("诊断");
        if (Tab.Diagnostics.Count == 0)
        {
            AddRow("状态", "无");
        }
        else
        {
            foreach (var diagnostic in Tab.Diagnostics)
            {
                AddRow(diagnostic.Severity.ToString(), diagnostic.Message);
            }
        }
    }
}

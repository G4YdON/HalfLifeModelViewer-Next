using System.IO;
using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer_Next.Models;

/// <summary>
/// 一个标签页的模型会话：来源文件、文档与加载诊断。
/// 视图状态（相机、序列、帧、渲染设置）由该标签的 <c>DocumentView</c> 持有。
/// </summary>
public sealed class DocumentTab
{
    public DocumentTab(string sourcePath, StudioModelDocument document, IReadOnlyList<LoadDiagnostic> diagnostics)
    {
        ArgumentException.ThrowIfNullOrEmpty(sourcePath);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(diagnostics);

        SourcePath = sourcePath;
        Document = document;
        Diagnostics = diagnostics;
    }

    public string SourcePath { get; }

    public StudioModelDocument Document { get; }

    public IReadOnlyList<LoadDiagnostic> Diagnostics { get; }

    public string Title => Path.GetFileName(SourcePath);

    /// <summary>是否存在警告或错误诊断。</summary>
    public int DiagnosticCount => Diagnostics.Count(d => d.Severity >= DiagnosticSeverity.Warning);

    /// <summary>是否已修改；WP6 只读，WP8 接入撤销栈后由编辑命令置位。</summary>
    public bool IsModified { get; set; }
}

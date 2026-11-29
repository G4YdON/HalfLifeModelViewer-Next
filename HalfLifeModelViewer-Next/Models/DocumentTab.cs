using System.IO;
using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer_Next.Models;

/// <summary>
/// 一个标签页的模型会话：来源文件、文档、加载诊断与撤销栈。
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
        Undo = new UndoStack(document);
    }

    public string SourcePath { get; }

    public StudioModelDocument Document { get; }

    public IReadOnlyList<LoadDiagnostic> Diagnostics { get; }

    /// <summary>本标签的撤销栈；所有编辑都通过 <see cref="UndoStack.Execute"/> 进入文档。</summary>
    public UndoStack Undo { get; }

    public string Title => Path.GetFileName(SourcePath);

    /// <summary>是否存在警告或错误诊断。</summary>
    public int DiagnosticCount => Diagnostics.Count(d => d.Severity >= DiagnosticSeverity.Warning);

    /// <summary>
    /// 本次会话内是否执行过编辑。工具不写回 .mdl，因此没有“保存后清除”的状态；
    /// 全部撤销后仍为 true。
    /// </summary>
    public bool IsModified => Document.IsModified;
}

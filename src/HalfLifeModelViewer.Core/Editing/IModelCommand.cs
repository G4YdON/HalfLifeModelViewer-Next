using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer.Core.Editing;

/// <summary>
/// 一条可撤销的模型编辑。命令只负责写入新值和恢复旧值；
/// 修改标记与 <see cref="StudioModelDocument.Changed"/> 通知由 <see cref="UndoStack"/> 统一处理。
/// </summary>
public interface IModelCommand
{
    /// <summary>显示名称，例如“Set Eye Position”。</summary>
    string Title { get; }

    /// <summary>本命令影响的刷新范围。</summary>
    ModelChangeKind ChangeKind { get; }

    /// <summary>
    /// 本命令改动到的纹理索引；<see langword="null"/> 表示全部纹理（例如调色板级变化）。
    /// 渲染层据此只重传受影响的纹理，而不是整份纹理表。
    /// </summary>
    IReadOnlyCollection<int>? AffectedTextures => null;

    /// <summary>把新值写入文档。</summary>
    void Execute(StudioModelDocument document);

    /// <summary>恢复执行前的值。</summary>
    void Undo(StudioModelDocument document);
}

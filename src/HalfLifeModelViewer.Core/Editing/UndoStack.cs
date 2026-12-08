using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer.Core.Editing;

/// <summary>
/// 一个标签会话的撤销栈。执行、撤销、重做后都会触发文档的 <see cref="StudioModelDocument.Changed"/>，
/// 界面不自行修改模型字段或手动置位修改标记。
/// </summary>
public sealed class UndoStack
{
    public const int DefaultCapacity = 100;

    private readonly StudioModelDocument _document;
    private readonly int _capacity;
    private readonly List<IModelCommand> _undo = new();
    private readonly List<IModelCommand> _redo = new();

    public UndoStack(StudioModelDocument document, int capacity = DefaultCapacity)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);

        _document = document;
        _capacity = capacity;
    }

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    /// <summary>栈状态变化：执行、撤销、重做或清空之后触发。</summary>
    public event EventHandler? Changed;

    /// <summary>执行命令并压入撤销栈；新的执行会清空重做栈。</summary>
    public void Execute(IModelCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        // 命令抛出时不入栈，文档保持命令执行前的状态。
        command.Execute(_document);

        if (_undo.Count == _capacity)
        {
            _undo.RemoveAt(0);
        }

        _undo.Add(command);
        _redo.Clear();

        Notify(command);
    }

    /// <summary>撤销最近一条命令；栈为空时返回 false。</summary>
    public bool Undo()
    {
        if (!CanUndo)
        {
            return false;
        }

        IModelCommand command = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        command.Undo(_document);
        _redo.Add(command);

        Notify(command);
        return true;
    }

    /// <summary>重做最近一条撤销的命令；没有可重做的命令时返回 false。</summary>
    public bool Redo()
    {
        if (!CanRedo)
        {
            return false;
        }

        IModelCommand command = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        command.Execute(_document);
        _undo.Add(command);

        Notify(command);
        return true;
    }

    /// <summary>清空撤销与重做记录；不改变文档，也不清除修改标记。</summary>
    public void Clear()
    {
        if (!CanUndo && !CanRedo)
        {
            return;
        }

        _undo.Clear();
        _redo.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Notify(IModelCommand command)
    {
        _document.RaiseChanged(command.ChangeKind, command.AffectedTextures);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

namespace HalfLifeModelViewer.Core.Mdl;

/// <summary>保存失败时抛出：文件不可写、磁盘上的文件与内存中的文档对不上、名称无法写入等。</summary>
public sealed class MdlSaveException : Exception
{
    public MdlSaveException(string message)
        : base(message)
    {
    }

    public MdlSaveException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

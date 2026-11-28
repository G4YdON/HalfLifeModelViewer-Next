namespace HalfLifeModelViewer.Core.Mdl;

/// <summary>MDL 文件结构无效、字段越界或数量非法时抛出。</summary>
public sealed class MdlFormatException : Exception
{
    public MdlFormatException(string message)
        : base(message)
    {
    }

    public MdlFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

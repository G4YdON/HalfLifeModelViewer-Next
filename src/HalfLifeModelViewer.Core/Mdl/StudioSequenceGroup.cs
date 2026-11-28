namespace HalfLifeModelViewer.Core.Mdl;

/// <summary>
/// 动画序列组。序号 0 指向主文件，其余指向外部 <c>&lt;name&gt;01.mdl</c> 等文件。
/// </summary>
public sealed class StudioSequenceGroup
{
    public int Index { get; set; }

    public string Label { get; set; } = string.Empty;

    /// <summary>组数据所在文件；缺失时为空字符串。</summary>
    public string FilePath { get; set; } = string.Empty;

    /// <summary>完整文件字节。序号 0 为主文件内容；缺失时为空。</summary>
    public ReadOnlyMemory<byte> Data { get; set; }

    /// <summary>序号 0 的动画数据基址，来自序列组条目的 unused2 字段。</summary>
    public int AnimationBaseOffset { get; set; }

    public bool IsLoaded => !Data.IsEmpty;
}

namespace HalfLifeModelViewer.Core.Mdl;

public enum DiagnosticSeverity
{
    Info,
    Warning,
    Error,
}

/// <summary>加载过程中发现的非致命问题，例如外部资源缺失。</summary>
public sealed record LoadDiagnostic(
    DiagnosticSeverity Severity,
    string Message,
    string? FilePath = null);

public sealed record LoadResult(
    StudioModelDocument Document,
    IReadOnlyList<LoadDiagnostic> Diagnostics);

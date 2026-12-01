using HalfLifeModelViewer_Next.Models;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>侧边信息页的公共契约。页面由 DocumentView 创建后注入上下文。</summary>
internal interface IInspectorPage
{
    /// <summary>绑定当前模型标签与三维视图。</summary>
    void Bind(DocumentTab tab, SceneView scene);

    /// <summary>用当前数据回填页面控件。</summary>
    void Refresh();
}

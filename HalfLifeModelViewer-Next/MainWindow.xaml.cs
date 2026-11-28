using System.IO;
using HalfLifeModelViewer.Core.Mdl;
using Microsoft.UI.Xaml;

namespace HalfLifeModelViewer_Next;

/// <summary>主窗口。WP6 替换为 MenuBar + TabView 外壳；当前承载单个场景视图。</summary>
public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1280, 800));

        var path = App.Options.Files.Count > 0 ? App.Options.Files[0] : null;
        if (!string.IsNullOrEmpty(path))
        {
            TryLoadModel(path);
        }
    }

    private void TryLoadModel(string path)
    {
        try
        {
            var result = StudioModelLoader.Load(path);
            Scene.LoadDocument(result.Document);

            var document = result.Document;
            var warnings = result.Diagnostics.Count(d => d.Severity >= DiagnosticSeverity.Warning);
            StatusText.Text = $"{Path.GetFileName(path)} · {document.Bones.Count} 骨骼 · "
                + $"{document.Sequences.Count} 序列 · {document.Textures.Count} 纹理"
                + (warnings > 0 ? $" · {warnings} 条诊断" : string.Empty);
        }
        catch (Exception ex)
        {
            StatusText.Text = $"打开失败：{ex.Message}";
        }
    }
}

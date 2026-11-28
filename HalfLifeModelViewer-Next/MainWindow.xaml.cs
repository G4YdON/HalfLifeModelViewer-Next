using Microsoft.UI.Xaml;

namespace HalfLifeModelViewer_Next;

/// <summary>主窗口。WP3 阶段只承载冒烟场景，WP6 替换为 MenuBar + TabView 外壳。</summary>
public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1280, 800));
    }
}

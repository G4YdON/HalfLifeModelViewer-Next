using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using HalfLifeModelViewer.GUI.Services;

namespace HalfLifeModelViewer.GUI.Controls;

/// <summary>
/// 只读文本的“点击复制”支持：给任意 <see cref="TextBlock"/> 挂上点击、右键菜单与提示。
/// 复制成功/失败会在文本下方短暂显示提示；可编辑的 TextBox 不启用，保持原有选择与编辑行为。
/// WinUI 的 TextBlock 是密封类型，无法派生来设置手形光标，因此用悬停提示表明可复制。
/// </summary>
internal static class CopySupport
{
    /// <summary>这些占位值没有可复制的实际内容，点击时只提示、不写入剪贴板。</summary>
    private static readonly string[] Placeholders = ["None", "<none>", "—", "-", "N/A", "n/a"];

    private static readonly DependencyProperty AttachedProperty =
        DependencyProperty.RegisterAttached("Attached", typeof(bool), typeof(CopySupport), new PropertyMetadata(false));

    private static readonly DependencyProperty CopyValueProperty =
        DependencyProperty.RegisterAttached("CopyValue", typeof(string), typeof(CopySupport), new PropertyMetadata(null));

    /// <summary>把文本控件变成可点击复制。未提供 <paramref name="copyValue"/> 时复制控件当前文本。</summary>
    public static void Attach(TextBlock block, string? copyValue = null, bool showToolTip = true)
    {
        ArgumentNullException.ThrowIfNull(block);

        if (copyValue is not null)
        {
            block.SetValue(CopyValueProperty, copyValue);
        }

        if ((bool)block.GetValue(AttachedProperty))
        {
            return;
        }

        block.SetValue(AttachedProperty, true);

        if (showToolTip && ToolTipService.GetToolTip(block) is null)
        {
            ToolTipService.SetToolTip(block, Strings.Get("Copy_ClickToCopy"));
        }

        block.Tapped += OnTapped;

        var menu = new MenuFlyout();
        var copy = new MenuFlyoutItem { Text = Strings.Get("Copy_MenuItem") };
        copy.Click += (_, _) => Copy(block);
        menu.Items.Add(copy);
        block.ContextFlyout = menu;
    }

    /// <summary>更新要复制的值；传 null 表示退回控件当前文本。</summary>
    public static void SetCopyValue(TextBlock block, string? value)
    {
        ArgumentNullException.ThrowIfNull(block);
        block.SetValue(CopyValueProperty, value);
    }

    private static void OnTapped(object sender, TappedRoutedEventArgs e)
    {
        if (sender is TextBlock block)
        {
            Copy(block);
        }
    }

    private static void Copy(TextBlock block)
    {
        string? text = Normalize(block.GetValue(CopyValueProperty) as string ?? block.Text);
        if (text is null)
        {
            ShowFeedback(block, Strings.Get("Copy_NothingToCopy"));
            return;
        }

        try
        {
            var package = new DataPackage();
            package.SetText(text);
            Clipboard.SetContent(package);

            // 让内容在程序退出后仍留在剪贴板里。
            Clipboard.Flush();
            ShowFeedback(block, Strings.Get("Copy_Copied"));
        }
        catch (Exception ex)
        {
            // 剪贴板被其它程序占用（COMException）等情况：给出可见反馈，不抛出到 UI 线程。
            ErrorLog.Write("CopyText", ex);
            ShowFeedback(block, Strings.Get("Copy_Failed"));
        }
    }

    /// <summary>去掉空值与占位符；返回 null 表示没有可复制的内容。</summary>
    internal static string? Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return Placeholders.Any(placeholder => string.Equals(text, placeholder, StringComparison.Ordinal))
            || string.Equals(text, Strings.Get("Common_None"), StringComparison.Ordinal)
            ? null
            : text;
    }

    /// <summary>在文本下方短暂显示结果提示，避免再弹对话框打断操作。</summary>
    private static void ShowFeedback(FrameworkElement anchor, string message)
    {
        var flyout = new Flyout
        {
            Placement = FlyoutPlacementMode.Bottom,
            Content = new TextBlock { Text = message, FontSize = 12 },
        };

        flyout.ShowAt(anchor);

        DispatcherQueue? queue = anchor.DispatcherQueue;
        if (queue is null)
        {
            return;
        }

        DispatcherQueueTimer timer = queue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(1200);
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            flyout.Hide();
        };
        timer.Start();
    }
}

using System.Globalization;
using Microsoft.Windows.ApplicationModel.Resources;

namespace HalfLifeModelViewer.GUI.Services;

/// <summary>
/// 界面文案的统一入口：按 <see cref="AppLanguage.Current"/> 缓存 ResourceLoader，
/// 语言切换后重建加载器，后续查询立即使用新语言。缺失键时返回键名而不是抛异常，
/// 界面仍可运行；CI 会拦截两端键集合不一致。
/// </summary>
internal static class Strings
{
    private static ResourceLoader? _loader;
    private static string? _loaderLanguage;

    public static string Get(string key)
    {
        try
        {
            EnsureLoader();
            string value = _loader!.GetString(key);
            return string.IsNullOrEmpty(value) ? key : value;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Strings.Get", ex);
            return key;
        }
    }

    /// <summary>读取 XAML x:Uid 对应的资源；PRI 中的键是 uid/property 两级子树。</summary>
    public static string GetUid(string uid, string property = "Text")
        => Get($"{uid}/{property}");

    public static string Format(string key, params object?[] args)
        => string.Format(CultureInfo.CurrentUICulture, Get(key), args);

    /// <summary>语言变化后重建资源加载器；未变化时复用缓存。</summary>
    private static void EnsureLoader()
    {
        string language = AppLanguage.Current;
        if (_loader is not null && string.Equals(_loaderLanguage, language, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _loader = new ResourceLoader();
        _loaderLanguage = language;
    }
}

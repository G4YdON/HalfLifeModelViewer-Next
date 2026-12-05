using System.Globalization;
using Microsoft.Windows.ApplicationModel.Resources;

namespace HalfLifeModelViewer.GUI.Services;

/// <summary>
/// 界面文案的统一入口：从 PRI 里的 Resources.resw 读取，缓存同一个 ResourceLoader。
/// 缺失键时返回键名而不是抛异常，界面仍可运行；CI 会拦截两端键集合不一致。
/// </summary>
internal static class Strings
{
    private static ResourceLoader? _loader;

    public static string Get(string key)
    {
        try
        {
            _loader ??= new ResourceLoader();
            string value = _loader.GetString(key);
            return string.IsNullOrEmpty(value) ? key : value;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Strings.Get", ex);
            return key;
        }
    }

    public static string Format(string key, params object?[] args)
        => string.Format(CultureInfo.CurrentUICulture, Get(key), args);
}

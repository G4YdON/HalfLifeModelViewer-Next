using System.Globalization;
using Microsoft.Windows.Globalization;

namespace HalfLifeModelViewer.GUI.Services;

/// <summary>
/// 界面语言："System" 跟随系统，其余只支持 zh-CN 与 en-US。
/// 应用只在进程启动时设置一次；切换语言后提示重启，不做热切换。
/// </summary>
internal static class AppLanguage
{
    public const string System = "System";
    public const string Chinese = "zh-CN";
    public const string English = "en-US";

    /// <summary>系统首选语言解析结果；进程启动后固定，不随本次语言覆盖变化。</summary>
    private static string SystemLanguage { get; } = DetectSystemLanguage();

    /// <summary>本次进程实际加载的资源语言，供设置页判断是否需要提示重启。</summary>
    public static string Current { get; private set; } = SystemLanguage;

    public static string Normalize(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "zh" or "zh-cn" or "zh-hans" => Chinese,
        "en" or "en-us" => English,
        _ => System,
    };

    /// <summary>把设置值解析成实际语言标签；"System" 在中文系统上落到 zh-CN，其余落到 en-US。</summary>
    public static string Resolve(string? setting)
    {
        string normalized = Normalize(setting);
        return normalized == System ? SystemLanguage : normalized;
    }

    /// <summary>在 Application.Start 之前调用，确保 XAML 的 x:Uid 与代码资源都使用同一语言。</summary>
    public static void Apply(string? setting)
    {
        Current = Resolve(setting);

        try
        {
            // WinAppSDK 的 MRT Core 版本支持未打包应用覆盖资源语言；
            // XAML 的 x:Uid 与 ResourceLoader 都按它选择资源。
            ApplicationLanguages.PrimaryLanguageOverride = Current;

            var culture = CultureInfo.GetCultureInfo(Current);
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            CultureInfo.CurrentUICulture = culture;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("AppLanguage.Apply", ex);
        }
    }

    private static string DetectSystemLanguage()
        => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("zh", StringComparison.OrdinalIgnoreCase)
            ? Chinese
            : English;
}

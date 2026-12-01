namespace HalfLifeModelViewer_Next.Services;

/// <summary>界面主题模式。</summary>
internal enum AppThemeMode
{
    /// <summary>跟随 Windows 主题。</summary>
    System,

    Light,

    Dark,
}

/// <summary>主题模式与 settings.json 里文本的互转；无效值回退到跟随系统。</summary>
internal static class AppTheme
{
    public const string System = "System";
    public const string Light = "Light";
    public const string Dark = "Dark";

    public static AppThemeMode Parse(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "light" => AppThemeMode.Light,
        "dark" => AppThemeMode.Dark,
        _ => AppThemeMode.System,
    };

    public static string ToSetting(AppThemeMode mode) => mode switch
    {
        AppThemeMode.Light => Light,
        AppThemeMode.Dark => Dark,
        _ => System,
    };
}

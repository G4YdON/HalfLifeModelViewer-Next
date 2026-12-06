namespace HalfLifeModelViewer.GUI.Services;

/// <summary>用户可配置的全局选项；保存到程序目录下的 settings.json。</summary>
public sealed record AppSettings
{
    /// <summary>多重采样数：1 表示关闭抗锯齿，可选 2、4、8。</summary>
    public int SampleCount { get; init; } = 4;

    /// <summary>渲染帧率上限，默认 120 FPS；0 表示不额外限帧，由合成器按显示器刷新率呈现。</summary>
    public int FrameRateLimit { get; init; } = 120;

    /// <summary>新打开标签的默认背景色，"#RRGGBB"；只影响之后打开的标签。</summary>
    public string BackgroundColor { get; init; } = SceneColor.DefaultBackgroundHex;

    /// <summary>是否显示三维视图左上角的统计信息。</summary>
    public bool ShowSceneStats { get; init; } = true;

    /// <summary>界面主题："System"（跟随系统）、"Light" 或 "Dark"。</summary>
    public string Theme { get; init; } = AppTheme.System;

    /// <summary>界面语言："System"（跟随系统）、"zh-CN" 或 "en-US"。</summary>
    public string Language { get; init; } = AppLanguage.System;

    /// <summary>
    /// 从资源管理器打开模型时是否另开一个实例。默认 false：转给已运行的实例，
    /// 在它的新标签页里打开（见 <see cref="SingleInstance"/>）。
    /// </summary>
    public bool OpenInNewInstance { get; init; }

    public static AppSettings Default => new();

    /// <summary>把读完或待保存的值收敛到受支持的取值，避免非法配置进入渲染层。</summary>
    public AppSettings Sanitized() => this with
    {
        SampleCount = SampleCount is 2 or 4 or 8 ? SampleCount : 1,
        FrameRateLimit = FrameRateLimit <= 0 ? 0 : Math.Clamp(FrameRateLimit, 10, 1000),
        BackgroundColor = SceneColor.Normalize(BackgroundColor),
        Theme = AppTheme.ToSetting(AppTheme.Parse(Theme)),
        Language = AppLanguage.Normalize(Language),
    };
}

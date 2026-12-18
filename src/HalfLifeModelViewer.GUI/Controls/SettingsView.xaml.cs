using HalfLifeModelViewer.GUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer.GUI.Controls;

/// <summary>
/// 设置页：修改外观、语言、渲染与文件打开方式。Cancel 丢弃改动并关闭，
/// Apply 保存但不关闭，OK 保存并关闭。保存由窗口回调完成，失败时返回 false 以保留当前页。
/// </summary>
public sealed partial class SettingsView : UserControl
{
    private enum MdlRegistrationNotice
    {
        None,
        Registered,
        NeedsConfirmation,
        ThumbnailMissing,
        ThumbnailMissingNeedsConfirmation,
        Failed,
    }

    private readonly Func<AppSettings, bool> _apply;
    private AppSettings _baseline;
    private MdlRegistrationNotice _mdlNotice;
    private string? _mdlRegistrationError;

    public SettingsView(AppSettings settings, Func<AppSettings, bool> apply)
    {
        InitializeComponent();
        _apply = apply;
        _baseline = settings.Sanitized();
        Relocalize(_baseline);
    }

    /// <summary>请求关闭设置标签页。</summary>
    public event EventHandler? CloseRequested;

    private void BuildOptions()
    {
        ThemeCombo.Items.Clear();
        LanguageCombo.Items.Clear();
        SampleCountCombo.Items.Clear();
        FrameRateCombo.Items.Clear();
        OpenModeCombo.Items.Clear();

        ThemeCombo.Items.Add(new ComboBoxItem { Content = Strings.Get("Settings_Theme_System"), Tag = AppTheme.System });
        ThemeCombo.Items.Add(new ComboBoxItem { Content = Strings.Get("Settings_Theme_Light"), Tag = AppTheme.Light });
        ThemeCombo.Items.Add(new ComboBoxItem { Content = Strings.Get("Settings_Theme_Dark"), Tag = AppTheme.Dark });

        LanguageCombo.Items.Add(new ComboBoxItem { Content = Strings.Get("Settings_Language_System"), Tag = AppLanguage.System });
        LanguageCombo.Items.Add(new ComboBoxItem { Content = Strings.Get("Settings_Language_Chinese"), Tag = AppLanguage.Chinese });
        LanguageCombo.Items.Add(new ComboBoxItem { Content = Strings.Get("Settings_Language_English"), Tag = AppLanguage.English });

        SampleCountCombo.Items.Add(new ComboBoxItem { Content = Strings.Get("Settings_Sample_Off"), Tag = 1 });
        SampleCountCombo.Items.Add(new ComboBoxItem { Content = Strings.Get("Settings_Sample_2x"), Tag = 2 });
        SampleCountCombo.Items.Add(new ComboBoxItem { Content = Strings.Get("Settings_Sample_4x"), Tag = 4 });
        SampleCountCombo.Items.Add(new ComboBoxItem { Content = Strings.Get("Settings_Sample_8x"), Tag = 8 });

        // 0 表示不额外限帧，由合成器按显示器刷新率呈现；这里如实写成“显示器刷新率”。
        FrameRateCombo.Items.Add(new ComboBoxItem { Content = Strings.Get("Settings_FrameRate_Display"), Tag = 0 });
        foreach (int fps in new[] { 30, 60, 90, 120, 144, 240 })
        {
            FrameRateCombo.Items.Add(new ComboBoxItem
            {
                Content = Strings.Format("Settings_FrameRate_Fps", fps),
                Tag = fps,
            });
        }

        OpenModeCombo.Items.Add(new ComboBoxItem { Content = Strings.Get("Settings_OpenMode_NewTab"), Tag = false });
        OpenModeCombo.Items.Add(new ComboBoxItem { Content = Strings.Get("Settings_OpenMode_NewWindow"), Tag = true });
    }

    /// <summary>语言热切换后按当前设置重建本页文案与下拉项。</summary>
    public void Relocalize(AppSettings settings)
    {
        _baseline = settings.Sanitized();
        SettingsTitleText.Text = Strings.GetUid("Settings_Title");
        AppearanceHeader.Text = Strings.GetUid("Settings_Appearance");
        ThemeLabel.Text = Strings.GetUid("Settings_Theme");
        LanguageLabel.Text = Strings.GetUid("Settings_Language");
        RenderingHeader.Text = Strings.GetUid("Settings_Rendering");
        AntiAliasingLabel.Text = Strings.GetUid("Settings_AntiAliasing");
        FrameRateLabel.Text = Strings.GetUid("Settings_FrameRate");
        FilesHeader.Text = Strings.GetUid("Settings_Files");
        OpenModeLabel.Text = Strings.GetUid("Settings_OpenMode");
        SceneHeader.Text = Strings.GetUid("Settings_Scene");
        BackgroundColorLabel.Text = Strings.GetUid("Settings_BackgroundColor");
        ShowSceneStatsCheck.Content = Strings.GetUid("Settings_ShowSceneStats", "Content");
        MdlAssociationLabel.Text = Strings.GetUid("Settings_MdlAssociation");
        MdlAssociationDescription.Text = Strings.GetUid("Settings_MdlAssociationDescription");
        RegisterMdlButton.Content = Strings.GetUid("Settings_RegisterMdl", "Content");
        CancelButton.Content = Strings.GetUid("Settings_Cancel", "Content");
        OkButton.Content = Strings.GetUid("Settings_Ok", "Content");
        ApplyButton.Content = Strings.GetUid("Settings_Apply", "Content");

        BuildOptions();
        LoadFrom(_baseline);
        UpdateMdlRegistrationInfo();
    }

    private void LoadFrom(AppSettings settings)
    {
        SelectByTag(ThemeCombo, settings.Theme);
        SelectByTag(LanguageCombo, AppLanguage.Normalize(settings.Language));
        SelectByTag(SampleCountCombo, settings.SampleCount);
        SelectByTag(FrameRateCombo, settings.FrameRateLimit);
        ShowSceneStatsCheck.IsChecked = settings.ShowSceneStats;
        SelectByTag(OpenModeCombo, settings.OpenInNewInstance);
        BackgroundColorPicker.Color = SceneColor.ToColor(SceneColor.FromHex(settings.BackgroundColor));
    }

    /// <summary>标题栏按钮改了主题后同步下拉框，避免本页 Apply 时把旧值写回去。</summary>
    public void RefreshTheme(string theme)
    {
        _baseline = _baseline with { Theme = AppTheme.ToSetting(AppTheme.Parse(theme)) };
        SelectByTag(ThemeCombo, _baseline.Theme);
    }

    private static void SelectByTag(ComboBox combo, string tag)
    {
        foreach (var item in combo.Items.OfType<ComboBoxItem>())
        {
            if (item.Tag is string value && value == tag)
            {
                combo.SelectedItem = item;
                return;
            }
        }
    }

    private static void SelectByTag(ComboBox combo, int tag)
    {
        foreach (var item in combo.Items.OfType<ComboBoxItem>())
        {
            if (item.Tag is int value && value == tag)
            {
                combo.SelectedItem = item;
                return;
            }
        }
    }

    private static void SelectByTag(ComboBox combo, bool tag)
    {
        foreach (var item in combo.Items.OfType<ComboBoxItem>())
        {
            if (item.Tag is bool value && value == tag)
            {
                combo.SelectedItem = item;
                return;
            }
        }
    }

    private AppSettings ReadPending()
    {
        string theme = ThemeCombo.SelectedItem is ComboBoxItem { Tag: string themeTag } ? themeTag : _baseline.Theme;
        string language = LanguageCombo.SelectedItem is ComboBoxItem { Tag: string languageTag } ? languageTag : _baseline.Language;
        int sampleCount = SampleCountCombo.SelectedItem is ComboBoxItem { Tag: int sample } ? sample : _baseline.SampleCount;
        int frameRate = FrameRateCombo.SelectedItem is ComboBoxItem { Tag: int fps } ? fps : _baseline.FrameRateLimit;
        bool openInNewInstance = OpenModeCombo.SelectedItem is ComboBoxItem { Tag: bool flag } ? flag : _baseline.OpenInNewInstance;
        bool showSceneStats = ShowSceneStatsCheck.IsChecked == true;
        string background = SceneColor.ToHex(SceneColor.FromColor(BackgroundColorPicker.Color));
        return _baseline with
        {
            Theme = theme,
            Language = language,
            SampleCount = sampleCount,
            FrameRateLimit = frameRate,
            ShowSceneStats = showSceneStats,
            OpenInNewInstance = openInNewInstance,
            BackgroundColor = background,
        };
    }

    /// <summary>保存并应用当前选项；返回 false 表示保存失败。</summary>
    private bool TryApply()
    {
        var pending = ReadPending();
        if (!_apply(pending))
        {
            return false;
        }

        _baseline = pending.Sanitized();
        return true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
        => CloseRequested?.Invoke(this, EventArgs.Empty);

    private void OnRegisterMdlClick(object sender, RoutedEventArgs e)
    {
        MdlAssociationResult result = default;
        bool succeeded = false;
        try
        {
            result = MdlAssociationService.Register();
            _mdlNotice = (result.ThumbnailRegistered, result.IsEffectiveDefault) switch
            {
                (true, true) => MdlRegistrationNotice.Registered,
                (true, false) => MdlRegistrationNotice.NeedsConfirmation,
                (false, true) => MdlRegistrationNotice.ThumbnailMissing,
                (false, false) => MdlRegistrationNotice.ThumbnailMissingNeedsConfirmation,
            };
            _mdlRegistrationError = null;
            succeeded = true;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("SettingsView.RegisterMdlAssociation", ex);
            _mdlRegistrationError = ex.Message;
            _mdlNotice = MdlRegistrationNotice.Failed;
        }

        UpdateMdlRegistrationInfo();

        // Windows 10/11 不允许应用绕过已有的 UserChoice；打开系统设置让用户完成最后一步选择。
        if (succeeded && !result.IsEffectiveDefault)
        {
            _ = MdlAssociationService.TryOpenDefaultAppsSettings();
        }
    }

    private void UpdateMdlRegistrationInfo()
    {
        if (_mdlNotice == MdlRegistrationNotice.None)
        {
            MdlRegistrationInfo.IsOpen = false;
            return;
        }

        (string titleKey, string messageKey, InfoBarSeverity severity) = _mdlNotice switch
        {
            MdlRegistrationNotice.Registered => (
                "Settings_MdlRegistered_Title", "Settings_MdlRegistered_Message", InfoBarSeverity.Success),
            MdlRegistrationNotice.NeedsConfirmation => (
                "Settings_MdlNeedsConfirmation_Title", "Settings_MdlNeedsConfirmation_Message", InfoBarSeverity.Warning),
            MdlRegistrationNotice.ThumbnailMissing => (
                "Settings_MdlThumbnailMissing_Title", "Settings_MdlThumbnailMissing_Message", InfoBarSeverity.Warning),
            MdlRegistrationNotice.ThumbnailMissingNeedsConfirmation => (
                "Settings_MdlThumbnailMissingNeedsConfirmation_Title",
                "Settings_MdlThumbnailMissingNeedsConfirmation_Message",
                InfoBarSeverity.Warning),
            MdlRegistrationNotice.Failed => (
                "Settings_MdlRegistrationFailed_Title", "Settings_MdlRegistrationFailed_Message", InfoBarSeverity.Error),
            _ => throw new InvalidOperationException("Unexpected registration notice."),
        };

        MdlRegistrationInfo.Title = Strings.Get(titleKey);
        MdlRegistrationInfo.Message = _mdlNotice == MdlRegistrationNotice.Failed
            ? Strings.Format(messageKey, _mdlRegistrationError ?? string.Empty)
            : Strings.Get(messageKey);
        MdlRegistrationInfo.Severity = severity;
        MdlRegistrationInfo.IsOpen = true;
    }

    private void OnApplyClick(object sender, RoutedEventArgs e)
        => TryApply();

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        TryApply();
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }
}

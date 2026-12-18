using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using KeyBoxer.Models;
using KeyBoxer.Services;

namespace KeyBoxer.Views;

public partial class SettingsWindow : Window
{
    private readonly Dictionary<string, System.Windows.Controls.Button> _themeButtons = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<OverlayStickerMode, System.Windows.Controls.RadioButton> _stickerModeRadios = new();
    private readonly Dictionary<OverlayNumberMode, System.Windows.Controls.RadioButton> _numberModeRadios = new();
    private readonly Dictionary<OverlayChartMode, System.Windows.Controls.RadioButton> _chartModeRadios = new();
    private readonly Dictionary<OverlaySizePreset, System.Windows.Controls.RadioButton> _sizeRadios = new();
    private readonly Dictionary<OverlayFontPreset, System.Windows.Controls.RadioButton> _fontRadios = new();
    private readonly Dictionary<AppLanguage, System.Windows.Controls.RadioButton> _languageRadios = new();
    private readonly Dictionary<int, System.Windows.Controls.RadioButton> _windowRadios = new();
    private readonly Dictionary<CompanionAnchorMode, System.Windows.Controls.RadioButton> _companionAnchorRadios = new();

    private AppSettings _workingSettings;
    private UpdateCheckResult _updateStatus;
    private bool? _lastBuiltIsChinese;
    private bool _isSyncingUi;
    private readonly System.Windows.Threading.DispatcherTimer _opacitySaveDebounceTimer;

    public SettingsWindow(AppSettings currentSettings, UpdateCheckResult? initialUpdateResult = null)
    {
        InitializeComponent();
        Icon = TrayIconFactory.CreateWindowIconSource();

        _workingSettings = currentSettings.Clone();
        _workingSettings.Normalize();
        _updateStatus = initialUpdateResult ?? new UpdateCheckResult(
            UpdateCheckStatus.Idle,
            AppVersionInfo.GetCurrentVersion(),
            AppVersionInfo.DetectDistributionChannel());
        _opacitySaveDebounceTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(180)
        };
        _opacitySaveDebounceTimer.Tick += (_, _) =>
        {
            _opacitySaveDebounceTimer.Stop();
            if (!_isSyncingUi)
            {
                NotifySettingsChanged(persist: true);
            }
        };

        BuildColorSwatches();
        BuildLanguageRadios();
        RebuildLocalizedControls(_workingSettings);
        SyncControlsFromSettings(_workingSettings);
        SyncUpdateStatus(_updateStatus);
    }

    public event EventHandler<(AppSettings Settings, bool Persist)>? SettingsChanged;
    public event EventHandler<bool>? AutoStartToggled;
    public event EventHandler? ResetPositionRequested;
    public event EventHandler? CheckForUpdatesRequested;

    public void SyncExternalSettings(AppSettings updatedSettings)
    {
        _workingSettings = updatedSettings.Clone();
        _workingSettings.Normalize();
        RebuildLocalizedControls(_workingSettings);
        SyncControlsFromSettings(_workingSettings);
        SyncUpdateStatus(_updateStatus);
    }

    public void SyncUpdateStatus(UpdateCheckResult result)
    {
        _updateStatus = result;
        var strings = LocalizationService.GetStrings(_workingSettings.Language);

        switch (result.Status)
        {
            case UpdateCheckStatus.Checking:
                UpdateStatusText.Text = strings.UpdateStatusChecking;
                UpdateStatusText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184));
                CheckUpdatesButton.Content = strings.ButtonCheckUpdates;
                CheckUpdatesButton.Style = (Style)FindResource("ActionButtonStyle");
                CheckUpdatesButton.IsEnabled = false;
                break;

            case UpdateCheckStatus.UpdateAvailable when result.LatestRelease is not null:
                UpdateStatusText.Text = string.Format(
                    CultureInfo.CurrentUICulture,
                    strings.UpdateStatusAvailableFormat,
                    result.LatestRelease.TagName);
                UpdateStatusText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(94, 234, 212));
                CheckUpdatesButton.Content = strings.ButtonUpdateNow;
                CheckUpdatesButton.Style = (Style)FindResource("PrimaryButtonStyle");
                CheckUpdatesButton.IsEnabled = true;
                break;

            case UpdateCheckStatus.UpToDate:
                UpdateStatusText.Text = string.Format(
                    CultureInfo.CurrentUICulture,
                    strings.UpdateStatusUpToDateFormat,
                    result.CurrentVersion.TagString);
                UpdateStatusText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184));
                CheckUpdatesButton.Content = strings.ButtonCheckUpdates;
                CheckUpdatesButton.Style = (Style)FindResource("ActionButtonStyle");
                CheckUpdatesButton.IsEnabled = true;
                break;

            case UpdateCheckStatus.Failed:
                UpdateStatusText.Text = strings.UpdateStatusFailed;
                UpdateStatusText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 191, 36));
                CheckUpdatesButton.Content = strings.ButtonCheckUpdates;
                CheckUpdatesButton.Style = (Style)FindResource("ActionButtonStyle");
                CheckUpdatesButton.IsEnabled = true;
                break;

            default:
                UpdateStatusText.Text = string.Format(
                    CultureInfo.CurrentUICulture,
                    strings.LabelCurrentVersionFormat,
                    result.CurrentVersion.TagString);
                UpdateStatusText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184));
                CheckUpdatesButton.Content = strings.ButtonCheckUpdates;
                CheckUpdatesButton.Style = (Style)FindResource("ActionButtonStyle");
                CheckUpdatesButton.IsEnabled = true;
                break;
        }
    }

    private void RebuildLocalizedControls(AppSettings settings)
    {
        var strings = LocalizationService.GetStrings(settings.Language);
        if (_lastBuiltIsChinese == strings.IsChinese)
        {
            return;
        }

        _lastBuiltIsChinese = strings.IsChinese;
        ApplyStaticTextLocalization(strings);
        BuildThemeButtons(strings);
        BuildStickerModeRadios(strings);
        BuildNumberModeRadios(strings);
        BuildChartModeRadios(strings);
        BuildSizePresetRadios(strings);
        BuildFontPresetRadios(strings);
        BuildWindowSecondsRadios(strings);
        BuildCompanionAnchorRadios(strings);
        UpdateLanguageRadioLabels(strings);
        SyncUpdateStatus(_updateStatus);
    }

    private void ApplyStaticTextLocalization(LocalizedStrings strings)
    {
        Title = strings.SettingsWindowTitle;
        HeaderTitleText.Text = strings.SettingsHeader;
        HeaderSubtitleText.Text = strings.SettingsSubtitle;
        ThemesSectionTitle.Text = strings.SectionThemes;
        BackgroundSectionTitle.Text = strings.SectionBackgroundAndSize;
        ColorPickerButton.Content = strings.ButtonColorPicker;
        OpacityLabelText.Text = strings.LabelBackgroundOpacity;
        EnableFrostedGlassCheckBox.Content = strings.CheckEnableFrostedGlass;
        SizeLabelText.Text = strings.LabelOverallSize;
        StickerSectionTitle.Text = strings.SectionStickerModule;
        StickerHintText.Text = strings.StickerHint;
        NumberSectionTitle.Text = strings.SectionNumberModule;
        ProgressBarHintText.Text = strings.ProgressBarHint;
        ShowApmUnitCheckBox.Content = strings.CheckShowApmUnit;
        SpeedColoringCheckBox.Content = strings.CheckSpeedColoring;
        IgnoreRepeatedSameKeyCheckBox.Content = strings.CheckIgnoreRepeatedKey;
        FontLabelText.Text = strings.LabelHudFont;
        WindowLabelText.Text = strings.LabelSlidingWindow;
        ChartSectionTitle.Text = strings.SectionChartModule;
        SystemSectionTitle.Text = strings.SectionWindowAndSystem;
        LanguageLabelText.Text = strings.LabelLanguage;
        SnapToEdgesCheckBox.Content = strings.CheckSnapToEdges;
        AutoHideAtEdgeCheckBox.Content = strings.CheckAutoHideAtEdge;
        FollowTypingCaretCheckBox.Content = strings.CheckFollowTypingCaret;
        CompanionAnchorLabelText.Text = strings.LabelCompanionAnchor;
        HideInFullscreenCheckBox.Content = strings.CheckHideInFullscreen;
        ClickThroughCheckBox.Content = strings.CheckLockClickThrough;
        AutoStartCheckBox.Content = strings.CheckAutoStart;
        AutoCheckUpdatesCheckBox.Content = strings.CheckAutoCheckUpdates;
        ResetAppearanceButton.Content = strings.ButtonResetAppearance;
        ResetPositionButton.Content = strings.ButtonResetPosition;
        AutoSaveStatusText.Text = strings.AutoSavedStatus;
    }

    private void BuildThemeButtons(LocalizedStrings strings)
    {
        ThemeGrid.Children.Clear();
        _themeButtons.Clear();
        var themeCardStyle = (Style)FindResource("ThemeCardButtonStyle");

        foreach (var theme in ThemeCatalog.Themes)
        {
            var (displayName, description) = LocalizationService.GetThemeText(theme.Id, strings);
            var previewRgb = AppSettings.ParseRgbHexOrFallback(theme.BackgroundHex, (20, 22, 27));
            var previewAlpha = (byte)Math.Round(Math.Clamp(theme.BackgroundOpacity, 0.0, 1.0) * 255.0);
            var borderRgb = AppSettings.ParseRgbHexOrFallback(theme.BorderHex, (255, 255, 255));
            var borderAlpha = (byte)Math.Round(Math.Clamp(theme.BorderOpacity, 0.0, 1.0) * 255.0);
            var foregroundRgb = AppSettings.ParseRgbHexOrFallback(theme.ForegroundHex, (248, 250, 252));

            var previewText = new TextBlock
            {
                Text = "128 APM",
                FontFamily = FontCatalog.ResolveOverlayFontFamily(_workingSettings.FontPreset),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Center,
                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(foregroundRgb.Red, foregroundRgb.Green, foregroundRgb.Blue))
            };

            if (theme.TextShadowOpacity > 0.01 && theme.TextShadowBlurRadius > 0.0)
            {
                var shadowRgb = AppSettings.ParseRgbHexOrFallback(theme.TextShadowHex, (0, 0, 0));
                previewText.Effect = new DropShadowEffect
                {
                    Color = System.Windows.Media.Color.FromRgb(shadowRgb.Red, shadowRgb.Green, shadowRgb.Blue),
                    Opacity = theme.TextShadowOpacity,
                    BlurRadius = Math.Min(6.0, theme.TextShadowBlurRadius),
                    ShadowDepth = 0.0
                };
            }

            var previewPill = new Border
            {
                Width = 68,
                Padding = new Thickness(8, 0, 8, 0),
                Height = 26,
                CornerRadius = new CornerRadius(7),
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(previewAlpha, previewRgb.Red, previewRgb.Green, previewRgb.Blue)),
                BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(borderAlpha, borderRgb.Red, borderRgb.Green, borderRgb.Blue)),
                BorderThickness = new Thickness(theme.BorderThickness),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                Child = previewText
            };

            var previewBackdrop = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(4),
                Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(42, 49, 64)),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 6),
                Child = previewPill
            };

            var titleText = new TextBlock
            {
                Text = displayName,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(241, 245, 249)),
                TextTrimming = TextTrimming.CharacterEllipsis
            };

            var descriptionText = new TextBlock
            {
                Text = description,
                FontSize = 10.5,
                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184)),
                Margin = new Thickness(0, 2, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };

            var contentStack = new StackPanel();
            contentStack.Children.Add(previewBackdrop);
            contentStack.Children.Add(titleText);
            contentStack.Children.Add(descriptionText);

            var themeButton = new System.Windows.Controls.Button
            {
                Content = contentStack,
                Tag = theme,
                Style = themeCardStyle,
                Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(21, 25, 33)),
                BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(47, 56, 73))
            };

            themeButton.Click += ThemeButton_Click;
            _themeButtons[theme.Id] = themeButton;
            ThemeGrid.Children.Add(themeButton);
        }
    }

    private void BuildStickerModeRadios(LocalizedStrings strings)
    {
        StickerModeGrid.Children.Clear();
        _stickerModeRadios.Clear();
        var radioStyle = (Style)FindResource("SegmentRadioStyle");

        var emojiPreview = AnimatedEmojiRepository.GetSettingsPreviewIcon();
        var flamePreview = AnimatedFlameRepository.GetSettingsPreviewIcon();
        var milkFrogPreview = AnimatedMilkFrogRepository.GetSettingsPreviewIcon();

        (OverlayStickerMode Mode, string Label, ImageSource? Icon)[] options =
        [
            (OverlayStickerMode.None, strings.StickerOff, null),
            (OverlayStickerMode.MoodEmoji, strings.StickerMoodEmoji, emojiPreview),
            (OverlayStickerMode.Flame, strings.StickerDynamicFlame, flamePreview),
            (OverlayStickerMode.MilkFrog, strings.StickerMilkFrog, milkFrogPreview)
        ];

        foreach (var option in options)
        {
            object content;
            if (option.Icon is not null)
            {
                var row = new StackPanel
                {
                    Orientation = System.Windows.Controls.Orientation.Horizontal,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    VerticalAlignment = System.Windows.VerticalAlignment.Center
                };
                row.Children.Add(new System.Windows.Controls.Image
                {
                    Source = option.Icon,
                    Width = 17,
                    Height = 17,
                    Margin = new Thickness(0, 0, 5, 0),
                    VerticalAlignment = System.Windows.VerticalAlignment.Center
                });
                row.Children.Add(new TextBlock
                {
                    Text = option.Label,
                    VerticalAlignment = System.Windows.VerticalAlignment.Center
                });
                content = row;
            }
            else
            {
                content = option.Label;
            }

            var radioButton = new System.Windows.Controls.RadioButton
            {
                Content = content,
                GroupName = "StickerModeGroup",
                Tag = option.Mode,
                Style = radioStyle,
                Margin = new Thickness(3, 0, 3, 0)
            };

            radioButton.Checked += StickerModeRadio_Checked;
            _stickerModeRadios[option.Mode] = radioButton;
            StickerModeGrid.Children.Add(radioButton);
        }
    }

    private void BuildNumberModeRadios(LocalizedStrings strings)
    {
        NumberModeGrid.Children.Clear();
        _numberModeRadios.Clear();
        var radioStyle = (Style)FindResource("SegmentRadioStyle");

        (OverlayNumberMode Mode, string Label)[] options =
        [
            (OverlayNumberMode.None, strings.NumberModeOff),
            (OverlayNumberMode.Number, strings.NumberModeDigits),
            (OverlayNumberMode.ProgressBar, strings.NumberModeProgressBar),
            (OverlayNumberMode.NumberAndBar, strings.NumberModeBoth)
        ];

        foreach (var option in options)
        {
            var radioButton = new System.Windows.Controls.RadioButton
            {
                Content = option.Label,
                GroupName = "OverlayNumberModeGroup",
                Tag = option.Mode,
                Style = radioStyle,
                Margin = new Thickness(2.5, 0, 2.5, 0),
                Padding = new Thickness(6, 6, 6, 6)
            };

            radioButton.Checked += NumberModeRadio_Checked;
            _numberModeRadios[option.Mode] = radioButton;
            NumberModeGrid.Children.Add(radioButton);
        }
    }

    private void BuildChartModeRadios(LocalizedStrings strings)
    {
        ChartModeGrid.Children.Clear();
        _chartModeRadios.Clear();
        var radioStyle = (Style)FindResource("SegmentRadioStyle");

        (OverlayChartMode Mode, string Label)[] options =
        [
            (OverlayChartMode.None, strings.ChartOff),
            (OverlayChartMode.Sparkline3h, strings.ChartSparkline3h)
        ];

        foreach (var option in options)
        {
            var radioButton = new System.Windows.Controls.RadioButton
            {
                Content = option.Label,
                GroupName = "ChartModeGroup",
                Tag = option.Mode,
                Style = radioStyle,
                Margin = new Thickness(3, 0, 3, 0)
            };

            radioButton.Checked += ChartModeRadio_Checked;
            _chartModeRadios[option.Mode] = radioButton;
            ChartModeGrid.Children.Add(radioButton);
        }
    }

    private void BuildColorSwatches()
    {
        SwatchPanel.Children.Clear();
        var swatchStyle = (Style)FindResource("ColorSwatchButtonStyle");
        foreach (var swatchHex in ThemeCatalog.QuickColorSwatches)
        {
            var rgb = AppSettings.ParseRgbHexOrFallback(swatchHex, (20, 22, 27));
            var swatchButton = new System.Windows.Controls.Button
            {
                Tag = swatchHex,
                ToolTip = swatchHex,
                Style = swatchStyle,
                Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(rgb.Red, rgb.Green, rgb.Blue)),
                BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(100, 116, 139))
            };

            swatchButton.Click += SwatchButton_Click;
            SwatchPanel.Children.Add(swatchButton);
        }
    }

    private void BuildSizePresetRadios(LocalizedStrings strings)
    {
        SizePresetGrid.Children.Clear();
        _sizeRadios.Clear();
        var radioStyle = (Style)FindResource("SegmentRadioStyle");

        foreach (var metrics in ThemeCatalog.SizePresets)
        {
            var radioButton = new System.Windows.Controls.RadioButton
            {
                Content = LocalizationService.GetSizeLabel(metrics.Preset, strings),
                GroupName = "OverlaySizeGroup",
                Tag = metrics.Preset,
                Style = radioStyle,
                Margin = new Thickness(3, 0, 3, 0)
            };

            radioButton.Checked += SizeRadio_Checked;
            _sizeRadios[metrics.Preset] = radioButton;
            SizePresetGrid.Children.Add(radioButton);
        }
    }

    private void BuildFontPresetRadios(LocalizedStrings strings)
    {
        FontPresetGrid.Children.Clear();
        _fontRadios.Clear();
        var radioStyle = (Style)FindResource("SegmentRadioStyle");

        foreach (var preset in FontCatalog.Presets)
        {
            var radioButton = new System.Windows.Controls.RadioButton
            {
                Content = LocalizationService.GetFontLabel(preset, strings),
                FontFamily = FontCatalog.ResolveOverlayFontFamily(preset),
                GroupName = "OverlayFontGroup",
                Tag = preset,
                Style = radioStyle,
                Margin = new Thickness(3, 0, 3, 0)
            };

            radioButton.Checked += FontRadio_Checked;
            _fontRadios[preset] = radioButton;
            FontPresetGrid.Children.Add(radioButton);
        }
    }

    private void BuildLanguageRadios()
    {
        LanguageGrid.Children.Clear();
        _languageRadios.Clear();
        var radioStyle = (Style)FindResource("SegmentRadioStyle");

        AppLanguage[] languages = [AppLanguage.Auto, AppLanguage.Chinese, AppLanguage.English];
        foreach (var language in languages)
        {
            var radioButton = new System.Windows.Controls.RadioButton
            {
                GroupName = "AppLanguageGroup",
                Tag = language,
                Style = radioStyle,
                Margin = new Thickness(3, 0, 3, 0)
            };

            radioButton.Checked += LanguageRadio_Checked;
            _languageRadios[language] = radioButton;
            LanguageGrid.Children.Add(radioButton);
        }
    }

    private void BuildCompanionAnchorRadios(LocalizedStrings strings)
    {
        CompanionAnchorGrid.Children.Clear();
        _companionAnchorRadios.Clear();
        var radioStyle = (Style)FindResource("SegmentRadioStyle");

        (CompanionAnchorMode Mode, string Label)[] options =
        [
            (CompanionAnchorMode.InputBoxEnd, strings.CompanionAnchorInputBoxEnd),
            (CompanionAnchorMode.AboveCaret, strings.CompanionAnchorAboveCaret)
        ];

        foreach (var (mode, label) in options)
        {
            var radioButton = new System.Windows.Controls.RadioButton
            {
                Content = label,
                GroupName = "CompanionAnchorGroup",
                Tag = mode,
                Style = radioStyle,
                Margin = new Thickness(3, 0, 3, 0)
            };

            radioButton.Checked += CompanionAnchorRadio_Checked;
            _companionAnchorRadios[mode] = radioButton;
            CompanionAnchorGrid.Children.Add(radioButton);
        }
    }

    private void UpdateLanguageRadioLabels(LocalizedStrings strings)
    {
        if (_languageRadios.TryGetValue(AppLanguage.Auto, out var autoRadio))
        {
            autoRadio.Content = strings.LanguageAuto;
        }

        if (_languageRadios.TryGetValue(AppLanguage.Chinese, out var zhRadio))
        {
            zhRadio.Content = strings.LanguageChinese;
        }

        if (_languageRadios.TryGetValue(AppLanguage.English, out var enRadio))
        {
            enRadio.Content = strings.LanguageEnglish;
        }
    }

    private void BuildWindowSecondsRadios(LocalizedStrings strings)
    {
        WindowSecondsGrid.Children.Clear();
        _windowRadios.Clear();
        var radioStyle = (Style)FindResource("SegmentRadioStyle");

        foreach (var seconds in AppSettings.SupportedWindowSeconds)
        {
            var radioButton = new System.Windows.Controls.RadioButton
            {
                Content = $"{seconds}{strings.SecondsUnitSuffix}",
                GroupName = "WindowSecondsGroup",
                Tag = seconds,
                Style = radioStyle,
                Margin = new Thickness(3, 0, 3, 0)
            };

            radioButton.Checked += WindowSecondsRadio_Checked;
            _windowRadios[seconds] = radioButton;
            WindowSecondsGrid.Children.Add(radioButton);
        }
    }

    private void SyncControlsFromSettings(AppSettings settings)
    {
        _isSyncingUi = true;
        try
        {
            foreach (var entry in _themeButtons)
            {
                var isSelected = string.Equals(entry.Key, settings.ThemeId, StringComparison.OrdinalIgnoreCase);
                entry.Value.BorderBrush = isSelected
                    ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(34, 245, 200))
                    : new SolidColorBrush(System.Windows.Media.Color.FromRgb(47, 56, 73));
                entry.Value.Background = isSelected
                    ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(25, 42, 46))
                    : new SolidColorBrush(System.Windows.Media.Color.FromRgb(21, 25, 33));
            }

            HexColorTextBox.Text = settings.BackgroundColorHex;
            HexColorTextBox.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(51, 65, 85));
            UpdateColorPreviewSwatch(settings.BackgroundColorHex, settings.BackgroundOpacity);

            var opacityPercent = (int)Math.Round(settings.BackgroundOpacity * 100.0);
            OpacitySlider.Value = opacityPercent;
            OpacityPercentText.Text = $"{opacityPercent}%";
            EnableFrostedGlassCheckBox.IsChecked = settings.EnableFrostedGlass;

            if (_stickerModeRadios.TryGetValue(settings.StickerMode, out var stickerRadio))
            {
                stickerRadio.IsChecked = true;
            }

            if (_numberModeRadios.TryGetValue(settings.NumberMode, out var numberRadio))
            {
                numberRadio.IsChecked = true;
            }

            if (_chartModeRadios.TryGetValue(settings.ChartMode, out var chartRadio))
            {
                chartRadio.IsChecked = true;
            }

            if (_sizeRadios.TryGetValue(settings.SizePreset, out var sizeRadio))
            {
                sizeRadio.IsChecked = true;
            }

            if (_fontRadios.TryGetValue(settings.FontPreset, out var fontRadio))
            {
                fontRadio.IsChecked = true;
            }

            if (_languageRadios.TryGetValue(settings.Language, out var languageRadio))
            {
                languageRadio.IsChecked = true;
            }

            if (_windowRadios.TryGetValue(settings.WindowSeconds, out var windowRadio))
            {
                windowRadio.IsChecked = true;
            }

            ShowApmUnitCheckBox.IsChecked = settings.ShowApmUnit;
            ShowApmUnitCheckBox.IsEnabled = settings.ShowApmNumber;
            SpeedColoringCheckBox.IsChecked = settings.EnableSpeedColoring;
            IgnoreRepeatedSameKeyCheckBox.IsChecked = settings.IgnoreRepeatedSameKey;
            SnapToEdgesCheckBox.IsChecked = settings.SnapToScreenEdges;
            AutoHideAtEdgeCheckBox.IsChecked = settings.AutoHideAtScreenEdge;
            FollowTypingCaretCheckBox.IsChecked = settings.FollowTypingCaret;
            if (_companionAnchorRadios.TryGetValue(settings.CompanionAnchor, out var companionAnchorRadio))
            {
                companionAnchorRadio.IsChecked = true;
            }

            CompanionAnchorRow.IsEnabled = settings.FollowTypingCaret;
            CompanionAnchorRow.Opacity = settings.FollowTypingCaret ? 1.0 : 0.45;
            HideInFullscreenCheckBox.IsChecked = settings.HideInFullscreen;
            ClickThroughCheckBox.IsChecked = settings.IsClickThroughLocked;
            AutoStartCheckBox.IsChecked = settings.AutoStartEnabled;
            AutoCheckUpdatesCheckBox.IsChecked = settings.AutoCheckUpdates;
        }
        finally
        {
            _isSyncingUi = false;
        }
    }

    private void UpdateColorPreviewSwatch(string hexColor, double opacity)
    {
        var rgb = AppSettings.ParseRgbHexOrFallback(hexColor, (20, 22, 27));
        var alpha = (byte)Math.Round(Math.Clamp(opacity, 0.0, 1.0) * 255.0);
        CurrentColorPreview.Background = new SolidColorBrush(
            System.Windows.Media.Color.FromArgb(alpha, rgb.Red, rgb.Green, rgb.Blue));
    }

    private void NotifySettingsChanged(bool persist)
    {
        SettingsChanged?.Invoke(this, (_workingSettings.Clone(), persist));
    }

    private void ThemeButton_Click(object sender, RoutedEventArgs args)
    {
        if (sender is System.Windows.Controls.Button { Tag: ThemePreset theme })
        {
            _workingSettings.ApplyThemeDefaults(theme);
            SyncControlsFromSettings(_workingSettings);
            NotifySettingsChanged(persist: true);
        }
    }

    private void SwatchButton_Click(object sender, RoutedEventArgs args)
    {
        if (sender is System.Windows.Controls.Button { Tag: string swatchHex })
        {
            _workingSettings.BackgroundColorHex = swatchHex;
            if (_workingSettings.BackgroundOpacity <= 0.01)
            {
                _workingSettings.BackgroundOpacity = AppSettings.DefaultBackgroundOpacity;
            }

            SyncControlsFromSettings(_workingSettings);
            NotifySettingsChanged(persist: true);
        }
    }

    private void HexColorTextBox_TextChanged(object sender, TextChangedEventArgs args)
    {
        if (_isSyncingUi)
        {
            return;
        }

        if (AppSettings.TryNormalizeRgbHex(HexColorTextBox.Text, out var normalizedHex))
        {
            _workingSettings.BackgroundColorHex = normalizedHex;
            HexColorTextBox.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(51, 65, 85));
            UpdateColorPreviewSwatch(normalizedHex, _workingSettings.BackgroundOpacity);
            NotifySettingsChanged(persist: true);
        }
        else
        {
            HexColorTextBox.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(239, 68, 68));
        }
    }

    private void HexColorTextBox_LostFocus(object sender, RoutedEventArgs args)
    {
        if (!AppSettings.TryNormalizeRgbHex(HexColorTextBox.Text, out var normalizedHex))
        {
            SyncControlsFromSettings(_workingSettings);
        }
        else if (!string.Equals(HexColorTextBox.Text, normalizedHex, StringComparison.Ordinal))
        {
            _isSyncingUi = true;
            HexColorTextBox.Text = normalizedHex;
            _isSyncingUi = false;
        }
    }

    private void ColorPickerButton_Click(object sender, RoutedEventArgs args)
    {
        var currentRgb = AppSettings.ParseRgbHexOrFallback(_workingSettings.BackgroundColorHex, (20, 22, 27));
        using var dialog = new System.Windows.Forms.ColorDialog
        {
            AllowFullOpen = true,
            FullOpen = true,
            Color = System.Drawing.Color.FromArgb(currentRgb.Red, currentRgb.Green, currentRgb.Blue)
        };

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            var picked = dialog.Color;
            _workingSettings.BackgroundColorHex = string.Format(
                CultureInfo.InvariantCulture,
                "#{0:X2}{1:X2}{2:X2}",
                picked.R,
                picked.G,
                picked.B);

            if (_workingSettings.BackgroundOpacity <= 0.01)
            {
                _workingSettings.BackgroundOpacity = AppSettings.DefaultBackgroundOpacity;
            }

            SyncControlsFromSettings(_workingSettings);
            NotifySettingsChanged(persist: true);
        }
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> args)
    {
        if (_isSyncingUi)
        {
            return;
        }

        var percent = (int)Math.Round(OpacitySlider.Value);
        _workingSettings.BackgroundOpacity = percent / 100.0;
        OpacityPercentText.Text = $"{percent}%";
        UpdateColorPreviewSwatch(_workingSettings.BackgroundColorHex, _workingSettings.BackgroundOpacity);
        NotifySettingsChanged(persist: false);
        _opacitySaveDebounceTimer.Stop();
        _opacitySaveDebounceTimer.Start();
    }

    private void OpacitySlider_CommitRequested(object sender, MouseButtonEventArgs args)
    {
        if (!_isSyncingUi)
        {
            _opacitySaveDebounceTimer.Stop();
            NotifySettingsChanged(persist: true);
        }
    }

    private void OpacitySlider_KeyUp(object sender, System.Windows.Input.KeyEventArgs args)
    {
        if (!_isSyncingUi)
        {
            _opacitySaveDebounceTimer.Stop();
            NotifySettingsChanged(persist: true);
        }
    }

    private void SizeRadio_Checked(object sender, RoutedEventArgs args)
    {
        if (_isSyncingUi)
        {
            return;
        }

        if (sender is System.Windows.Controls.RadioButton { Tag: OverlaySizePreset preset })
        {
            _workingSettings.SizePreset = preset;
            NotifySettingsChanged(persist: true);
        }
    }

    private void FontRadio_Checked(object sender, RoutedEventArgs args)
    {
        if (_isSyncingUi)
        {
            return;
        }

        if (sender is System.Windows.Controls.RadioButton { Tag: OverlayFontPreset preset })
        {
            _workingSettings.FontPreset = preset;
            NotifySettingsChanged(persist: true);
        }
    }

    private void LanguageRadio_Checked(object sender, RoutedEventArgs args)
    {
        if (_isSyncingUi)
        {
            return;
        }

        if (sender is System.Windows.Controls.RadioButton { Tag: AppLanguage language })
        {
            _workingSettings.Language = language;
            RebuildLocalizedControls(_workingSettings);
            SyncControlsFromSettings(_workingSettings);
            NotifySettingsChanged(persist: true);
        }
    }

    private void EnableFrostedGlassCheckBox_Changed(object sender, RoutedEventArgs args)
    {
        if (_isSyncingUi)
        {
            return;
        }

        _workingSettings.EnableFrostedGlass = EnableFrostedGlassCheckBox.IsChecked == true;
        NotifySettingsChanged(persist: true);
    }

    private void StickerModeRadio_Checked(object sender, RoutedEventArgs args)
    {
        if (_isSyncingUi)
        {
            return;
        }

        if (sender is System.Windows.Controls.RadioButton { Tag: OverlayStickerMode mode })
        {
            _workingSettings.StickerMode = mode;
            _workingSettings.Normalize();
            SyncControlsFromSettings(_workingSettings);
            NotifySettingsChanged(persist: true);
        }
    }

    private void NumberModeRadio_Checked(object sender, RoutedEventArgs args)
    {
        if (_isSyncingUi)
        {
            return;
        }

        if (sender is System.Windows.Controls.RadioButton { Tag: OverlayNumberMode mode })
        {
            _workingSettings.NumberMode = mode;
            _workingSettings.Normalize();
            SyncControlsFromSettings(_workingSettings);
            NotifySettingsChanged(persist: true);
        }
    }

    private void ChartModeRadio_Checked(object sender, RoutedEventArgs args)
    {
        if (_isSyncingUi)
        {
            return;
        }

        if (sender is System.Windows.Controls.RadioButton { Tag: OverlayChartMode mode })
        {
            _workingSettings.ChartMode = mode;
            _workingSettings.Normalize();
            SyncControlsFromSettings(_workingSettings);
            NotifySettingsChanged(persist: true);
        }
    }

    private void WindowSecondsRadio_Checked(object sender, RoutedEventArgs args)
    {
        if (_isSyncingUi)
        {
            return;
        }

        if (sender is System.Windows.Controls.RadioButton { Tag: int seconds })
        {
            _workingSettings.WindowSeconds = seconds;
            NotifySettingsChanged(persist: true);
        }
    }

    private void ShowApmUnitCheckBox_Changed(object sender, RoutedEventArgs args)
    {
        if (_isSyncingUi)
        {
            return;
        }

        _workingSettings.ShowApmUnit = ShowApmUnitCheckBox.IsChecked == true;
        NotifySettingsChanged(persist: true);
    }

    private void SpeedColoringCheckBox_Changed(object sender, RoutedEventArgs args)
    {
        if (_isSyncingUi)
        {
            return;
        }

        _workingSettings.EnableSpeedColoring = SpeedColoringCheckBox.IsChecked == true;
        NotifySettingsChanged(persist: true);
    }

    private void IgnoreRepeatedSameKeyCheckBox_Changed(object sender, RoutedEventArgs args)
    {
        if (_isSyncingUi)
        {
            return;
        }

        _workingSettings.IgnoreRepeatedSameKey = IgnoreRepeatedSameKeyCheckBox.IsChecked == true;
        NotifySettingsChanged(persist: true);
    }

    private void SnapToEdgesCheckBox_Changed(object sender, RoutedEventArgs args)
    {
        if (_isSyncingUi)
        {
            return;
        }

        _workingSettings.SnapToScreenEdges = SnapToEdgesCheckBox.IsChecked == true;
        NotifySettingsChanged(persist: true);
    }

    private void AutoHideAtEdgeCheckBox_Changed(object sender, RoutedEventArgs args)
    {
        if (_isSyncingUi)
        {
            return;
        }

        _workingSettings.AutoHideAtScreenEdge = AutoHideAtEdgeCheckBox.IsChecked == true;
        NotifySettingsChanged(persist: true);
    }

    private void FollowTypingCaretCheckBox_Changed(object sender, RoutedEventArgs args)
    {
        if (_isSyncingUi)
        {
            return;
        }

        _workingSettings.FollowTypingCaret = FollowTypingCaretCheckBox.IsChecked == true;
        CompanionAnchorRow.IsEnabled = _workingSettings.FollowTypingCaret;
        CompanionAnchorRow.Opacity = _workingSettings.FollowTypingCaret ? 1.0 : 0.45;
        NotifySettingsChanged(persist: true);
    }

    private void CompanionAnchorRadio_Checked(object sender, RoutedEventArgs args)
    {
        if (_isSyncingUi)
        {
            return;
        }

        if (sender is System.Windows.Controls.RadioButton { Tag: CompanionAnchorMode mode })
        {
            _workingSettings.CompanionAnchor = mode;
            NotifySettingsChanged(persist: true);
        }
    }

    private void HideInFullscreenCheckBox_Changed(object sender, RoutedEventArgs args)
    {
        if (_isSyncingUi)
        {
            return;
        }

        _workingSettings.HideInFullscreen = HideInFullscreenCheckBox.IsChecked == true;
        NotifySettingsChanged(persist: true);
    }

    private void ClickThroughCheckBox_Changed(object sender, RoutedEventArgs args)
    {
        if (_isSyncingUi)
        {
            return;
        }

        _workingSettings.IsClickThroughLocked = ClickThroughCheckBox.IsChecked == true;
        NotifySettingsChanged(persist: true);
    }

    private void AutoStartCheckBox_Changed(object sender, RoutedEventArgs args)
    {
        if (_isSyncingUi)
        {
            return;
        }

        var desired = AutoStartCheckBox.IsChecked == true;
        AutoStartToggled?.Invoke(this, desired);
    }

    private void AutoCheckUpdatesCheckBox_Changed(object sender, RoutedEventArgs args)
    {
        if (_isSyncingUi)
        {
            return;
        }

        _workingSettings.AutoCheckUpdates = AutoCheckUpdatesCheckBox.IsChecked == true;
        NotifySettingsChanged(persist: true);
    }

    private void CheckUpdatesButton_Click(object sender, RoutedEventArgs args)
    {
        CheckForUpdatesRequested?.Invoke(this, EventArgs.Empty);
    }

    private void ResetAppearanceButton_Click(object sender, RoutedEventArgs args)
    {
        var defaultSettings = AppSettings.CreateDefault();
        _workingSettings.ThemeId = defaultSettings.ThemeId;
        _workingSettings.BackgroundColorHex = defaultSettings.BackgroundColorHex;
        _workingSettings.BackgroundOpacity = defaultSettings.BackgroundOpacity;
        _workingSettings.EnableFrostedGlass = defaultSettings.EnableFrostedGlass;
        _workingSettings.SizePreset = defaultSettings.SizePreset;
        _workingSettings.FontPreset = defaultSettings.FontPreset;
        _workingSettings.StickerMode = defaultSettings.StickerMode;
        _workingSettings.NumberMode = defaultSettings.NumberMode;
        _workingSettings.ShowApmUnit = defaultSettings.ShowApmUnit;
        _workingSettings.ChartMode = defaultSettings.ChartMode;
        _workingSettings.WindowSeconds = defaultSettings.WindowSeconds;
        _workingSettings.EnableSpeedColoring = defaultSettings.EnableSpeedColoring;

        SyncControlsFromSettings(_workingSettings);
        NotifySettingsChanged(persist: true);
    }

    private void ResetPositionButton_Click(object sender, RoutedEventArgs args)
    {
        ResetPositionRequested?.Invoke(this, EventArgs.Empty);
    }

    private void SettingsWindow_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs args)
    {
        if (args.Key == Key.Escape && !HexColorTextBox.IsKeyboardFocused)
        {
            args.Handled = true;
            Close();
        }
    }

    protected override void OnClosed(EventArgs args)
    {
        _opacitySaveDebounceTimer.Stop();
        base.OnClosed(args);
    }
}

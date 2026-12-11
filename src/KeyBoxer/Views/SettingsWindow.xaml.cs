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
    private readonly Dictionary<OverlayChartMode, System.Windows.Controls.RadioButton> _chartModeRadios = new();
    private readonly Dictionary<OverlaySizePreset, System.Windows.Controls.RadioButton> _sizeRadios = new();
    private readonly Dictionary<int, System.Windows.Controls.RadioButton> _windowRadios = new();

    private AppSettings _workingSettings;
    private bool _isSyncingUi;

    public SettingsWindow(AppSettings currentSettings)
    {
        InitializeComponent();
        Icon = TrayIconFactory.CreateWindowIconSource();

        _workingSettings = currentSettings.Clone();
        _workingSettings.Normalize();

        BuildThemeButtons();
        BuildColorSwatches();
        BuildStickerModeRadios();
        BuildChartModeRadios();
        BuildSizePresetRadios();
        BuildWindowSecondsRadios();
        SyncControlsFromSettings(_workingSettings);
    }

    public event EventHandler<(AppSettings Settings, bool Persist)>? SettingsChanged;
    public event EventHandler<bool>? AutoStartToggled;
    public event EventHandler? ResetPositionRequested;

    public void SyncExternalSettings(AppSettings updatedSettings)
    {
        _workingSettings = updatedSettings.Clone();
        _workingSettings.Normalize();
        SyncControlsFromSettings(_workingSettings);
    }

    private void BuildThemeButtons()
    {
        ThemeGrid.Children.Clear();
        _themeButtons.Clear();
        var themeCardStyle = (Style)FindResource("ThemeCardButtonStyle");

        foreach (var theme in ThemeCatalog.Themes)
        {
            var previewRgb = AppSettings.ParseRgbHexOrFallback(theme.BackgroundHex, (20, 22, 27));
            var previewAlpha = (byte)Math.Round(Math.Clamp(theme.BackgroundOpacity, 0.0, 1.0) * 255.0);
            var borderRgb = AppSettings.ParseRgbHexOrFallback(theme.BorderHex, (255, 255, 255));
            var borderAlpha = (byte)Math.Round(Math.Clamp(theme.BorderOpacity, 0.0, 1.0) * 255.0);
            var foregroundRgb = AppSettings.ParseRgbHexOrFallback(theme.ForegroundHex, (248, 250, 252));

            var previewText = new TextBlock
            {
                Text = "128 APM",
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
                Text = theme.DisplayName,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(241, 245, 249)),
                TextTrimming = TextTrimming.CharacterEllipsis
            };

            var descriptionText = new TextBlock
            {
                Text = theme.Description,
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

    private void BuildStickerModeRadios()
    {
        StickerModeGrid.Children.Clear();
        _stickerModeRadios.Clear();
        var radioStyle = (Style)FindResource("SegmentRadioStyle");

        var emojiPreview = AnimatedEmojiRepository.GetStrip(MoodEmojiStage.Furious).PreviewFrame;
        var flamePreview = AnimatedFlameRepository.GetStrip(FlameTier.Inferno).PreviewFrame;

        (OverlayStickerMode Mode, string Label, ImageSource? Icon)[] options =
        [
            (OverlayStickerMode.None, "关闭", null),
            (OverlayStickerMode.MoodEmoji, "情绪 Emoji", emojiPreview),
            (OverlayStickerMode.Flame, "动态火焰", flamePreview)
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

    private void BuildChartModeRadios()
    {
        ChartModeGrid.Children.Clear();
        _chartModeRadios.Clear();
        var radioStyle = (Style)FindResource("SegmentRadioStyle");

        (OverlayChartMode Mode, string Label)[] options =
        [
            (OverlayChartMode.None, "关闭"),
            (OverlayChartMode.Sparkline3h, "3h 峰值折线图")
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

    private void BuildSizePresetRadios()
    {
        SizePresetGrid.Children.Clear();
        _sizeRadios.Clear();
        var radioStyle = (Style)FindResource("SegmentRadioStyle");

        foreach (var metrics in ThemeCatalog.SizePresets)
        {
            var radioButton = new System.Windows.Controls.RadioButton
            {
                Content = metrics.DisplayName,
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

    private void BuildWindowSecondsRadios()
    {
        WindowSecondsGrid.Children.Clear();
        _windowRadios.Clear();
        var radioStyle = (Style)FindResource("SegmentRadioStyle");

        foreach (var seconds in AppSettings.SupportedWindowSeconds)
        {
            var radioButton = new System.Windows.Controls.RadioButton
            {
                Content = $"{seconds} 秒",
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

            if (_stickerModeRadios.TryGetValue(settings.StickerMode, out var stickerRadio))
            {
                stickerRadio.IsChecked = true;
            }

            if (_chartModeRadios.TryGetValue(settings.ChartMode, out var chartRadio))
            {
                chartRadio.IsChecked = true;
            }

            if (_sizeRadios.TryGetValue(settings.SizePreset, out var sizeRadio))
            {
                sizeRadio.IsChecked = true;
            }

            if (_windowRadios.TryGetValue(settings.WindowSeconds, out var windowRadio))
            {
                windowRadio.IsChecked = true;
            }

            ShowApmNumberCheckBox.IsChecked = settings.ShowApmNumber;
            ShowApmUnitCheckBox.IsChecked = settings.ShowApmUnit;
            ShowApmUnitCheckBox.IsEnabled = settings.ShowApmNumber;
            SpeedColoringCheckBox.IsChecked = settings.EnableSpeedColoring;
            IgnoreRepeatedSameKeyCheckBox.IsChecked = settings.IgnoreRepeatedSameKey;
            SnapToEdgesCheckBox.IsChecked = settings.SnapToScreenEdges;
            ClickThroughCheckBox.IsChecked = settings.IsClickThroughLocked;
            AutoStartCheckBox.IsChecked = settings.AutoStartEnabled;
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
    }

    private void OpacitySlider_CommitRequested(object sender, MouseButtonEventArgs args)
    {
        if (!_isSyncingUi)
        {
            NotifySettingsChanged(persist: true);
        }
    }

    private void OpacitySlider_KeyUp(object sender, System.Windows.Input.KeyEventArgs args)
    {
        if (!_isSyncingUi)
        {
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

    private void ShowApmNumberCheckBox_Changed(object sender, RoutedEventArgs args)
    {
        if (_isSyncingUi)
        {
            return;
        }

        _workingSettings.ShowApmNumber = ShowApmNumberCheckBox.IsChecked == true;
        _workingSettings.Normalize();
        SyncControlsFromSettings(_workingSettings);
        NotifySettingsChanged(persist: true);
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

    private void ResetAppearanceButton_Click(object sender, RoutedEventArgs args)
    {
        var defaultSettings = AppSettings.CreateDefault();
        _workingSettings.ThemeId = defaultSettings.ThemeId;
        _workingSettings.BackgroundColorHex = defaultSettings.BackgroundColorHex;
        _workingSettings.BackgroundOpacity = defaultSettings.BackgroundOpacity;
        _workingSettings.SizePreset = defaultSettings.SizePreset;
        _workingSettings.StickerMode = defaultSettings.StickerMode;
        _workingSettings.ShowApmNumber = defaultSettings.ShowApmNumber;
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

    private void CloseButton_Click(object sender, RoutedEventArgs args)
    {
        NotifySettingsChanged(persist: true);
        Close();
    }
}

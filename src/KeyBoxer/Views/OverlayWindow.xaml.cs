using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using KeyBoxer.Interop;
using KeyBoxer.Models;
using KeyBoxer.Services;
using Microsoft.Win32;

namespace KeyBoxer.Views;

public partial class OverlayWindow : Window
{
    private static readonly TimeSpan PeakHistorySaveInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ActiveRefreshInterval = TimeSpan.FromMilliseconds(33);
    private static readonly TimeSpan IdleStickerRefreshInterval = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan BackgroundCheckInterval = TimeSpan.FromMilliseconds(500);
    private const int TopmostAssertEveryNTicks = 4;

    private readonly Stopwatch _monotonicClock = Stopwatch.StartNew();
    private readonly KeyRepeatFilter _repeatFilter = new();
    private readonly ApmCalculator _apmCalculator = new();
    private readonly PeakHistoryStore _peakHistoryStore;
    private readonly HourlyPeakHistory _peakHistory;
    private readonly DispatcherTimer _refreshTimer;
    private readonly DispatcherTimer _topmostTimer;

    private RawKeyboardListener? _keyboardListener;
    private ForegroundWindowMonitor? _foregroundMonitor;
    private HwndSource? _hwndSource;
    private IntPtr _windowHandle;
    private AppSettings _currentSettings;
    private ThemePreset _currentTheme;
    private OverlaySizeMetrics _currentSizeMetrics;
    private int _lastDisplayedApm = -1;
    private string _lastAppliedForegroundHex = string.Empty;
    private MoodEmojiState _currentMoodState = MoodEmojiResolver.IdleState;
    private FlameTier _currentFlameTier = FlameTier.Ember;
    private AnimatedEmojiStrip? _currentStickerStrip;
    private TimeSpan _lastFrameTickTime;
    private double _stickerPhaseMs;
    private double _currentFlameScale = FlameVisualResolver.EmberScale;
    private double _currentFlameOpacity = FlameVisualResolver.EmberOpacity;
    private int _lastStickerFrameIndex = -1;
    private bool _hasInitializedStickerState;
    private DateTimeOffset _lastChartBucketUtc = DateTimeOffset.MinValue;
    private DateTimeOffset _lastPeakSaveUtc = DateTimeOffset.MinValue;
    private bool _isPeakHistoryDirty;
    private bool _isDragging;
    private bool _isContextMenuOpen;
    private bool _isPositionInitialized;
    private bool _isHiddenForFullscreen;
    private string? _availableUpdateTag;
    private int _topmostTickCounter;
    private System.Windows.Point _dragStartCursorScreenPx;
    private WindowPoint _dragStartWindowPosition;
    private IReadOnlyList<ScreenRect> _dragWorkAreas = [];
    private ScreenRect _dragPrimaryWorkArea;

    public OverlayWindow(AppSettings initialSettings, PeakHistoryStore? peakHistoryStore = null)
    {
        InitializeComponent();

        _currentSettings = initialSettings.Clone();
        _currentSettings.Normalize();
        _currentTheme = ThemeCatalog.GetByIdOrDefault(_currentSettings.ThemeId);
        _currentSizeMetrics = ThemeCatalog.GetSizeMetrics(_currentSettings.SizePreset);

        _peakHistoryStore = peakHistoryStore ?? new PeakHistoryStore();
        _peakHistory = _peakHistoryStore.Load(DateTimeOffset.UtcNow);

        _refreshTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = ActiveRefreshInterval
        };
        _refreshTimer.Tick += RefreshTimer_Tick;

        _topmostTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = BackgroundCheckInterval
        };
        _topmostTimer.Tick += TopmostTimer_Tick;

        ApplySettings(_currentSettings);

        Loaded += OverlayWindow_Loaded;
        SizeChanged += OverlayWindow_SizeChanged;
        SystemEvents.DisplaySettingsChanged += SystemEvents_DisplaySettingsChanged;
        SystemEvents.SessionSwitch += SystemEvents_SessionSwitch;
    }

    public event EventHandler? OpenSettingsRequested;
    public event EventHandler<OverlayStickerMode>? SelectStickerModeRequested;
    public event EventHandler? ToggleApmNumberRequested;
    public event EventHandler? ToggleChartModeRequested;
    public event EventHandler? ToggleClickThroughRequested;
    public event EventHandler? ResetPositionRequested;
    public event EventHandler? ToggleAutoStartRequested;
    public event EventHandler? CheckForUpdatesRequested;
    public event EventHandler? ExitRequested;
    public event EventHandler<WindowPoint>? PositionCommitted;

    public void ApplySettings(AppSettings settings)
    {
        _currentSettings = settings.Clone();
        _currentSettings.Normalize();

        _currentTheme = ThemeCatalog.GetByIdOrDefault(_currentSettings.ThemeId);
        _currentSizeMetrics = ThemeCatalog.GetSizeMetrics(_currentSettings.SizePreset);

        _apmCalculator.WindowSeconds = _currentSettings.WindowSeconds;
        _repeatFilter.IgnoreRepeatedSameKey = _currentSettings.IgnoreRepeatedSameKey;

        var backgroundRgb = AppSettings.ParseRgbHexOrFallback(_currentSettings.BackgroundColorHex, (20, 22, 27));
        var backgroundAlpha = (byte)Math.Round(Math.Clamp(_currentSettings.BackgroundOpacity, 0.0, 1.0) * 255.0);
        if (backgroundAlpha == 0 && !_currentSettings.IsClickThroughLocked)
        {
            backgroundAlpha = 1;
        }

        var backgroundBrush = new SolidColorBrush(
            System.Windows.Media.Color.FromArgb(backgroundAlpha, backgroundRgb.Red, backgroundRgb.Green, backgroundRgb.Blue));
        backgroundBrush.Freeze();
        CapsuleBorder.Background = backgroundBrush;

        var borderRgb = AppSettings.ParseRgbHexOrFallback(_currentTheme.BorderHex, (255, 255, 255));
        var borderAlpha = (byte)Math.Round(Math.Clamp(_currentTheme.BorderOpacity, 0.0, 1.0) * 255.0);
        var borderBrush = new SolidColorBrush(
            System.Windows.Media.Color.FromArgb(borderAlpha, borderRgb.Red, borderRgb.Green, borderRgb.Blue));
        borderBrush.Freeze();
        CapsuleBorder.BorderBrush = borderBrush;
        CapsuleBorder.BorderThickness = new Thickness(_currentTheme.BorderThickness);

        CapsuleBorder.Padding = new Thickness(
            _currentSizeMetrics.HorizontalPadding,
            _currentSizeMetrics.VerticalPadding,
            _currentSizeMetrics.HorizontalPadding,
            _currentSizeMetrics.VerticalPadding);
        CapsuleBorder.CornerRadius = new CornerRadius(_currentSizeMetrics.CornerRadius);
        CapsuleBorder.MinWidth = _currentSizeMetrics.MinWidth;
        CapsuleBorder.Cursor = _currentSettings.IsClickThroughLocked
            ? System.Windows.Input.Cursors.Arrow
            : System.Windows.Input.Cursors.SizeAll;

        ApmTextBlock.FontSize = _currentSizeMetrics.FontSize;
        ApmUnitTextBlock.FontSize = _currentSizeMetrics.UnitFontSize;
        var hudFontFamily = FontCatalog.ResolveOverlayFontFamily(_currentSettings.FontPreset);
        ApmTextBlock.FontFamily = hudFontFamily;
        ApmUnitTextBlock.FontFamily = hudFontFamily;
        PeakLabelTextBlock.FontFamily = hudFontFamily;
        PeakApmTextBlock.FontFamily = hudFontFamily;
        ApmUnitTextBlock.Margin = new Thickness(
            _currentSizeMetrics.Preset == OverlaySizePreset.Small ? 3.0 : 4.0,
            0.0,
            0.0,
            _currentSizeMetrics.Preset == OverlaySizePreset.Large ? 3.5 : 2.0);
        ApmNumberPanel.Visibility = _currentSettings.ShowApmNumber ? Visibility.Visible : Visibility.Collapsed;
        ApmUnitTextBlock.Visibility = _currentSettings.ShowApmUnit ? Visibility.Visible : Visibility.Collapsed;

        var hasSticker = _currentSettings.StickerMode != OverlayStickerMode.None;
        var hasChart = _currentSettings.ChartMode != OverlayChartMode.None;
        var hasNumber = _currentSettings.ShowApmNumber;

        StickerImage.Visibility = hasSticker ? Visibility.Visible : Visibility.Collapsed;
        StickerImage.Width = _currentSizeMetrics.EmojiFontSize;
        StickerImage.Height = _currentSizeMetrics.EmojiFontSize;
        StickerImage.Margin = new Thickness(
            0.0,
            0.0,
            hasNumber ? (_currentSizeMetrics.Preset == OverlaySizePreset.Small ? 5.5 : 7.0) : 0.0,
            0.0);

        StickerScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        StickerScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        StickerScaleTransform.ScaleX = 1.0;
        StickerScaleTransform.ScaleY = 1.0;
        StickerShakeTransform.X = 0.0;
        StickerShakeTransform.Y = 0.0;
        StickerImage.Opacity = 1.0;
        StickerImage.RenderTransformOrigin = _currentSettings.StickerMode == OverlayStickerMode.Flame
            ? new System.Windows.Point(0.5, 0.90)
            : new System.Windows.Point(0.5, 0.5);

        if (!hasSticker)
        {
            _currentStickerStrip = null;
            _lastStickerFrameIndex = -1;
        }

        if (_currentSettings.StickerMode != OverlayStickerMode.MoodEmoji)
        {
            AnimatedEmojiRepository.ReleaseAll();
        }

        if (_currentSettings.StickerMode != OverlayStickerMode.Flame)
        {
            AnimatedFlameRepository.ReleaseAll();
        }

        StandardChartPanel.Visibility = hasChart ? Visibility.Visible : Visibility.Collapsed;
        ChartDivider.Visibility = hasChart && (hasSticker || hasNumber)
            ? Visibility.Visible
            : Visibility.Collapsed;
        PeakLabelTextBlock.FontSize = _currentSizeMetrics.PeakFontSize;
        PeakApmTextBlock.FontSize = _currentSizeMetrics.PeakFontSize;
        SparklineCanvas.Width = _currentSizeMetrics.ChartWidth;
        SparklineCanvas.Height = _currentSizeMetrics.ChartHeight;

        if (_currentTheme.TextShadowOpacity > 0.01 && _currentTheme.TextShadowBlurRadius > 0.0)
        {
            var shadowRgb = AppSettings.ParseRgbHexOrFallback(_currentTheme.TextShadowHex, (0, 0, 0));
            var shadowEffect = new DropShadowEffect
            {
                Color = System.Windows.Media.Color.FromRgb(shadowRgb.Red, shadowRgb.Green, shadowRgb.Blue),
                Opacity = _currentTheme.TextShadowOpacity,
                BlurRadius = _currentTheme.TextShadowBlurRadius,
                ShadowDepth = 0.0,
                RenderingBias = RenderingBias.Quality
            };
            shadowEffect.Freeze();
            HudMetricsPanel.Effect = shadowEffect;
        }
        else
        {
            HudMetricsPanel.Effect = null;
        }

        ApplyContextMenuLocalization(LocalizationService.GetStrings(_currentSettings.Language));

        StickerNoneMenuItem.IsChecked = _currentSettings.StickerMode == OverlayStickerMode.None;
        StickerEmojiMenuItem.IsChecked = _currentSettings.StickerMode == OverlayStickerMode.MoodEmoji;
        StickerFlameMenuItem.IsChecked = _currentSettings.StickerMode == OverlayStickerMode.Flame;
        ShowApmNumberMenuItem.IsChecked = _currentSettings.ShowApmNumber;
        ChartSparklineMenuItem.IsChecked = hasChart;
        LockMenuItem.IsChecked = _currentSettings.IsClickThroughLocked;
        AutoStartMenuItem.IsChecked = _currentSettings.AutoStartEnabled;

        _lastAppliedForegroundHex = string.Empty;
        _hasInitializedStickerState = false;
        _lastFrameTickTime = _monotonicClock.Elapsed;
        var displayedApm = Math.Max(0, _lastDisplayedApm);
        ApplyDynamicForeground(displayedApm);
        UpdateStickerForSettingsOrApm(displayedApm, _apmCalculator.DisplayedApm, animateTransition: false);
        RenderPeakSparkline(DateTimeOffset.UtcNow);

        ApplyWindowClickThroughStyle(_currentSettings.IsClickThroughLocked);
        UpdateRefreshTimerSchedule(displayedApm, _apmCalculator.RawApm);
        UpdateFullscreenVisibility();

        if (_isPositionInitialized)
        {
            Dispatcher.BeginInvoke(() => ClampCurrentPosition(persistIfMoved: false), DispatcherPriority.Loaded);
        }
    }

    private void ApplyContextMenuLocalization(LocalizedStrings strings)
    {
        OpenSettingsMenuItem.Header = strings.MenuOpenSettings;
        StickerMenuHeader.Header = strings.MenuSticker;
        StickerNoneMenuItem.Header = strings.MenuOff;
        StickerEmojiMenuItem.Header = strings.MenuMoodEmoji;
        StickerFlameMenuItem.Header = strings.MenuDynamicFlame;
        ShowApmNumberMenuItem.Header = strings.MenuShowApmNumber;
        ChartSparklineMenuItem.Header = strings.MenuChartSparkline;
        LockMenuItem.Header = strings.MenuLockClickThrough;
        ResetPositionMenuItem.Header = strings.MenuResetPosition;
        AutoStartMenuItem.Header = strings.MenuAutoStart;
        ApplyUpdateMenuHeader(strings);
        ExitMenuItem.Header = strings.MenuExit;
    }

    public void SetAvailableUpdate(string? versionTag)
    {
        _availableUpdateTag = string.IsNullOrWhiteSpace(versionTag) ? null : versionTag;
        ApplyUpdateMenuHeader(LocalizationService.GetStrings(_currentSettings.Language));
    }

    private void ApplyUpdateMenuHeader(LocalizedStrings strings)
    {
        CheckUpdatesMenuItem.Header = string.IsNullOrWhiteSpace(_availableUpdateTag)
            ? strings.MenuCheckForUpdates
            : string.Format(CultureInfo.CurrentUICulture, strings.MenuUpdateAvailableFormat, _availableUpdateTag);
    }

    public void ResetToDefaultPosition()
    {
        var visual = MeasureVisualCapsule();
        var primaryWorkArea = GetPrimaryWorkArea();
        var defaultCapsulePoint = WindowPositionClamper.GetDefaultPosition(
            primaryWorkArea,
            visual.Width,
            visual.Height);
        var windowPoint = new WindowPoint(
            defaultCapsulePoint.Left - visual.OffsetLeft,
            defaultCapsulePoint.Top - visual.OffsetTop);
        Left = windowPoint.Left;
        Top = windowPoint.Top;
        PositionCommitted?.Invoke(this, windowPoint);
        UpdateFullscreenVisibility();
    }

    protected override void OnSourceInitialized(EventArgs args)
    {
        base.OnSourceInitialized(args);

        _windowHandle = new WindowInteropHelper(this).Handle;
        if (_windowHandle != IntPtr.Zero)
        {
            var existingStyle = NativeMethods.GetWindowLongPtr(_windowHandle, NativeMethods.GwlExStyle);
            var updatedStyle = existingStyle | NativeMethods.WsExToolWindow | NativeMethods.WsExNoActivate;
            if (_currentSettings.IsClickThroughLocked)
            {
                updatedStyle |= NativeMethods.WsExTransparent;
            }

            NativeMethods.SetWindowLongPtr(_windowHandle, NativeMethods.GwlExStyle, updatedStyle);

            if (HwndSource.FromHwnd(_windowHandle) is HwndSource hwndSource)
            {
                _hwndSource = hwndSource;
                _hwndSource.AddHook(WindowMessageHook);
                _keyboardListener = new RawKeyboardListener(hwndSource, HandleRawKeyEvent);
                _foregroundMonitor = new ForegroundWindowMonitor(OnForegroundWindowChanged);
            }
        }
    }

    protected override void OnClosed(EventArgs args)
    {
        _refreshTimer.Stop();
        _topmostTimer.Stop();
        SystemEvents.DisplaySettingsChanged -= SystemEvents_DisplaySettingsChanged;
        SystemEvents.SessionSwitch -= SystemEvents_SessionSwitch;
        if (_hwndSource is not null)
        {
            _hwndSource.RemoveHook(WindowMessageHook);
            _hwndSource = null;
        }

        _keyboardListener?.Dispose();
        _keyboardListener = null;
        _foregroundMonitor?.Dispose();
        _foregroundMonitor = null;

        if (_isPeakHistoryDirty)
        {
            _peakHistoryStore.Save(_peakHistory, DateTimeOffset.UtcNow);
            _isPeakHistoryDirty = false;
        }

        base.OnClosed(args);
    }

    private IntPtr WindowMessageHook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == NativeMethods.WmGetMinMaxInfo && lParam != IntPtr.Zero)
        {
            var minMaxInfo = Marshal.PtrToStructure<NativeMethods.MinMaxInfo>(lParam);
            minMaxInfo.MinTrackSize = new NativeMethods.NativePoint { X = 1, Y = 1 };
            Marshal.StructureToPtr(minMaxInfo, lParam, fDeleteOld: false);
            handled = true;
        }

        return IntPtr.Zero;
    }

    private void OverlayWindow_Loaded(object sender, RoutedEventArgs args)
    {
        ApplyInitialPosition();
        _isPositionInitialized = true;
        UpdateFullscreenVisibility();
        UpdateRefreshTimerSchedule(Math.Max(0, _lastDisplayedApm), _apmCalculator.RawApm);
        _topmostTimer.Start();
        if (!_isHiddenForFullscreen)
        {
            AssertTopMost();
        }
    }

    private void OverlayWindow_SizeChanged(object sender, SizeChangedEventArgs args)
    {
        if (_isPositionInitialized && !_isDragging)
        {
            ClampCurrentPosition(persistIfMoved: false);
        }
    }

    private void HandleRawKeyEvent(RawKeyEvent keyEvent)
    {
        var now = _monotonicClock.Elapsed;
        if (_repeatFilter.ProcessEvent(keyEvent, now))
        {
            _apmCalculator.RecordKeyPress(now);
            if (_isHiddenForFullscreen)
            {
                var displayedApm = _apmCalculator.Update(now);
                if (_peakHistory.RecordApm(displayedApm, DateTimeOffset.UtcNow))
                {
                    _isPeakHistoryDirty = true;
                }
            }
            else
            {
                EnsureActiveRefreshTimerRunning();
            }
        }
    }

    private void RefreshTimer_Tick(object? sender, EventArgs args)
    {
        var elapsed = _monotonicClock.Elapsed;
        var deltaSeconds = _lastFrameTickTime == TimeSpan.Zero
            ? 0.033
            : Math.Clamp((elapsed - _lastFrameTickTime).TotalSeconds, 0.0, 0.25);
        _lastFrameTickTime = elapsed;

        var displayedApm = _apmCalculator.Update(elapsed);
        var smoothApm = _apmCalculator.DisplayedApm;
        var nowUtc = DateTimeOffset.UtcNow;
        var currentBucketUtc = HourlyPeakHistory.TruncateToBucket(nowUtc);

        if (displayedApm != _lastDisplayedApm)
        {
            _lastDisplayedApm = displayedApm;
            ApmTextBlock.Text = displayedApm.ToString(CultureInfo.InvariantCulture);
            ApplyDynamicForeground(displayedApm);
            UpdateStickerForSettingsOrApm(displayedApm, smoothApm, animateTransition: true);
        }

        if (_currentSettings.StickerMode == OverlayStickerMode.MoodEmoji)
        {
            AdvanceStickerFrame(deltaSeconds, playbackSpeed: 1.0);
            UpdateMoodEmojiShake(elapsed.TotalSeconds);
        }
        else if (_currentSettings.StickerMode == OverlayStickerMode.Flame)
        {
            UpdateFlameAnimation(smoothApm, deltaSeconds, elapsed.TotalSeconds);
        }

        var peakChanged = _peakHistory.RecordApm(displayedApm, nowUtc);
        if (peakChanged)
        {
            _isPeakHistoryDirty = true;
        }

        if (peakChanged || currentBucketUtc != _lastChartBucketUtc)
        {
            _lastChartBucketUtc = currentBucketUtc;
            if (_currentSettings.ChartMode != OverlayChartMode.None)
            {
                RenderPeakSparkline(nowUtc);
            }
        }

        if (_isPeakHistoryDirty && nowUtc - _lastPeakSaveUtc >= PeakHistorySaveInterval)
        {
            _peakHistoryStore.Save(_peakHistory, nowUtc);
            _lastPeakSaveUtc = nowUtc;
            _isPeakHistoryDirty = false;
        }

        UpdateRefreshTimerSchedule(displayedApm, _apmCalculator.RawApm);
    }

    private void EnsureActiveRefreshTimerRunning()
    {
        if (_refreshTimer.Interval != ActiveRefreshInterval)
        {
            _refreshTimer.Interval = ActiveRefreshInterval;
        }

        if (!_refreshTimer.IsEnabled)
        {
            _lastFrameTickTime = _monotonicClock.Elapsed;
            _refreshTimer.Start();
        }
    }

    private void UpdateRefreshTimerSchedule(int displayedApm, double rawApm)
    {
        if (!_isPositionInitialized || _isHiddenForFullscreen)
        {
            if (_refreshTimer.IsEnabled)
            {
                _refreshTimer.Stop();
            }

            return;
        }

        var isTypingOrDecaying = displayedApm > 0 || rawApm > 0.0 || _apmCalculator.DisplayedApm > 0.01;
        if (isTypingOrDecaying)
        {
            EnsureActiveRefreshTimerRunning();
            return;
        }

        if (_currentSettings.StickerMode == OverlayStickerMode.None)
        {
            if (_refreshTimer.IsEnabled)
            {
                _refreshTimer.Stop();
            }

            return;
        }

        if (_refreshTimer.Interval != IdleStickerRefreshInterval)
        {
            _refreshTimer.Interval = IdleStickerRefreshInterval;
        }

        if (!_refreshTimer.IsEnabled)
        {
            _lastFrameTickTime = _monotonicClock.Elapsed;
            _refreshTimer.Start();
        }
    }

    private void ApplyDynamicForeground(int displayedApm)
    {
        var resolvedColor = ApmColorResolver.Resolve(displayedApm, _currentSettings, _currentTheme);
        if (string.Equals(resolvedColor.ForegroundHex, _lastAppliedForegroundHex, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _lastAppliedForegroundHex = resolvedColor.ForegroundHex;
        var foregroundRgb = AppSettings.ParseRgbHexOrFallback(resolvedColor.ForegroundHex, (248, 250, 252));
        var foregroundBrush = new SolidColorBrush(
            System.Windows.Media.Color.FromRgb(foregroundRgb.Red, foregroundRgb.Green, foregroundRgb.Blue));
        foregroundBrush.Freeze();

        ApmTextBlock.Foreground = foregroundBrush;
        ApmUnitTextBlock.Foreground = foregroundBrush;
        ChartDivider.Background = foregroundBrush;
        PeakLabelTextBlock.Foreground = foregroundBrush;
        PeakApmTextBlock.Foreground = foregroundBrush;
        SparklineBaseline.Stroke = foregroundBrush;
        SparklineLine.Stroke = foregroundBrush;
        SparklineFill.Fill = foregroundBrush;
        SparklinePeakDot.Fill = foregroundBrush;
    }

    private void UpdateStickerForSettingsOrApm(int displayedApm, double smoothApm, bool animateTransition)
    {
        if (_currentSettings.StickerMode == OverlayStickerMode.None)
        {
            return;
        }

        if (_currentSettings.StickerMode == OverlayStickerMode.MoodEmoji)
        {
            var nextMood = MoodEmojiResolver.Resolve(displayedApm);
            var stageChanged = !_hasInitializedStickerState || nextMood.Stage != _currentMoodState.Stage;
            _currentMoodState = nextMood;
            _hasInitializedStickerState = true;

            if (!stageChanged)
            {
                return;
            }

            _currentStickerStrip = AnimatedEmojiRepository.GetStrip(nextMood.Stage);
            _stickerPhaseMs = 0.0;
            _lastStickerFrameIndex = -1;
            AdvanceStickerFrame(deltaSeconds: 0.0, playbackSpeed: 1.0);

            if (nextMood.ShakeAmplitude <= 0.0)
            {
                StickerShakeTransform.X = 0.0;
                StickerShakeTransform.Y = 0.0;
            }

            if (animateTransition)
            {
                TriggerEmojiPopAnimation();
            }

            return;
        }

        if (_currentSettings.StickerMode == OverlayStickerMode.Flame)
        {
            var flameState = FlameVisualResolver.Resolve(Math.Max(displayedApm, smoothApm));
            var tierChanged = !_hasInitializedStickerState || flameState.Tier != _currentFlameTier;
            var crossedEmberBoundary = !_hasInitializedStickerState
                || (_currentFlameTier == FlameTier.Ember) != (flameState.Tier == FlameTier.Ember);
            if (crossedEmberBoundary)
            {
                _currentFlameScale = flameState.Scale;
                _currentFlameOpacity = flameState.Opacity;
                _stickerPhaseMs = 0.0;
            }

            _currentFlameTier = flameState.Tier;
            _hasInitializedStickerState = true;

            if (tierChanged)
            {
                _currentStickerStrip = AnimatedFlameRepository.GetStrip(flameState.Tier);
                _lastStickerFrameIndex = -1;
            }

            StickerScaleTransform.ScaleX = _currentFlameScale;
            StickerScaleTransform.ScaleY = _currentFlameScale;
            StickerImage.Opacity = _currentFlameOpacity;
            AdvanceStickerFrame(deltaSeconds: 0.0, playbackSpeed: flameState.PlaybackSpeed);
        }
    }

    private void UpdateFlameAnimation(double smoothApm, double deltaSeconds, double elapsedSeconds)
    {
        var targetFlame = FlameVisualResolver.Resolve(smoothApm);
        if (!_hasInitializedStickerState || targetFlame.Tier != _currentFlameTier)
        {
            var crossedEmberBoundary = !_hasInitializedStickerState
                || (_currentFlameTier == FlameTier.Ember) != (targetFlame.Tier == FlameTier.Ember);
            _currentFlameTier = targetFlame.Tier;
            _hasInitializedStickerState = true;
            _currentStickerStrip = AnimatedFlameRepository.GetStrip(targetFlame.Tier);
            _lastStickerFrameIndex = -1;
            if (crossedEmberBoundary)
            {
                _currentFlameScale = targetFlame.Scale;
                _currentFlameOpacity = targetFlame.Opacity;
                _stickerPhaseMs = 0.0;
            }
        }

        var easeAlpha = 1.0 - Math.Exp(-deltaSeconds / 0.14);
        _currentFlameScale += (targetFlame.Scale - _currentFlameScale) * easeAlpha;
        _currentFlameOpacity += (targetFlame.Opacity - _currentFlameOpacity) * easeAlpha;

        StickerScaleTransform.ScaleX = _currentFlameScale;
        StickerScaleTransform.ScaleY = _currentFlameScale;
        StickerImage.Opacity = _currentFlameOpacity;

        if (targetFlame.SwayAmplitude > 0.0)
        {
            var angle = elapsedSeconds * 18.0 * Math.PI * 2.0;
            StickerShakeTransform.X = Math.Sin(angle) * targetFlame.SwayAmplitude;
            StickerShakeTransform.Y = Math.Cos(angle * 1.3) * (targetFlame.SwayAmplitude * 0.4);
        }
        else if (StickerShakeTransform.X != 0.0 || StickerShakeTransform.Y != 0.0)
        {
            StickerShakeTransform.X = 0.0;
            StickerShakeTransform.Y = 0.0;
        }

        AdvanceStickerFrame(deltaSeconds, targetFlame.PlaybackSpeed);
    }

    private void AdvanceStickerFrame(double deltaSeconds, double playbackSpeed)
    {
        if (_currentStickerStrip is null || _currentStickerStrip.Frames.Count == 0)
        {
            return;
        }

        _stickerPhaseMs += deltaSeconds * 1000.0 * Math.Max(0.1, playbackSpeed);
        var loopDurationMs = (double)_currentStickerStrip.Frames.Count * _currentStickerStrip.FrameDurationMs;
        if (loopDurationMs > 0.0 && _stickerPhaseMs >= loopDurationMs)
        {
            _stickerPhaseMs %= loopDurationMs;
        }

        var frameIndex = AnimatedEmojiStrip.ComputeFrameIndex(
            _stickerPhaseMs,
            _currentStickerStrip.Frames.Count,
            _currentStickerStrip.FrameDurationMs);

        if (frameIndex != _lastStickerFrameIndex)
        {
            _lastStickerFrameIndex = frameIndex;
            StickerImage.Source = _currentStickerStrip.Frames[frameIndex];
        }
    }

    private void UpdateMoodEmojiShake(double elapsedSeconds)
    {
        var amplitude = _currentMoodState.ShakeAmplitude;
        if (amplitude <= 0.0)
        {
            if (StickerShakeTransform.X != 0.0 || StickerShakeTransform.Y != 0.0)
            {
                StickerShakeTransform.X = 0.0;
                StickerShakeTransform.Y = 0.0;
            }

            return;
        }

        var angle = elapsedSeconds * _currentMoodState.ShakeFrequencyHz * Math.PI * 2.0;
        StickerShakeTransform.X = Math.Sin(angle) * amplitude;
        StickerShakeTransform.Y = Math.Cos(angle * 1.37) * (amplitude * 0.55);
    }

    private void TriggerEmojiPopAnimation()
    {
        var scaleAnimation = new DoubleAnimationUsingKeyFrames();
        scaleAnimation.KeyFrames.Add(new EasingDoubleKeyFrame(1.26, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(75)))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        });
        scaleAnimation.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(185)))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
        });

        StickerScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnimation);
        StickerScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnimation);
    }

    private void RenderPeakSparkline(DateTimeOffset nowUtc)
    {
        var snapshot = _peakHistory.GetSnapshot(nowUtc);
        _lastChartBucketUtc = snapshot.CurrentBucketUtc;
        PeakApmTextBlock.Text = snapshot.MaxPeakApm.ToString(CultureInfo.InvariantCulture);

        var width = _currentSizeMetrics.ChartWidth;
        var height = _currentSizeMetrics.ChartHeight;
        const double horizontalInset = 2.0;
        const double topInset = 2.5;
        const double bottomInset = 2.0;

        var usableWidth = Math.Max(1.0, width - horizontalInset * 2.0);
        var usableHeight = Math.Max(1.0, height - topInset - bottomInset);
        var baselineY = height - bottomInset;

        SparklineBaseline.X1 = horizontalInset;
        SparklineBaseline.X2 = width - horizontalInset;
        SparklineBaseline.Y1 = baselineY;
        SparklineBaseline.Y2 = baselineY;

        var linePoints = new PointCollection(snapshot.BucketPeaks.Count);
        var fillPoints = new PointCollection(snapshot.BucketPeaks.Count + 2);
        var pointCount = snapshot.BucketPeaks.Count;
        var denominator = Math.Max(1, pointCount - 1);

        var peakPoint = new System.Windows.Point(width - horizontalInset, baselineY);

        for (var index = 0; index < pointCount; index++)
        {
            var pointX = horizontalInset + usableWidth * index / denominator;
            var ratio = snapshot.MaxPeakApm > 0
                ? (double)snapshot.BucketPeaks[index] / snapshot.MaxPeakApm
                : 0.0;
            var pointY = baselineY - ratio * usableHeight;
            var point = new System.Windows.Point(pointX, pointY);
            linePoints.Add(point);
            fillPoints.Add(point);

            if (index == snapshot.PeakBucketIndex)
            {
                peakPoint = point;
            }
        }

        fillPoints.Add(new System.Windows.Point(horizontalInset + usableWidth, baselineY));
        fillPoints.Add(new System.Windows.Point(horizontalInset, baselineY));

        SparklineLine.Points = linePoints;
        SparklineFill.Points = fillPoints;

        var dotSize = SparklinePeakDot.Width;
        if (snapshot.MaxPeakApm > 0 && snapshot.PeakBucketIndex >= 0)
        {
            Canvas.SetLeft(SparklinePeakDot, peakPoint.X - dotSize / 2.0);
            Canvas.SetTop(SparklinePeakDot, peakPoint.Y - dotSize / 2.0);
            SparklinePeakDot.Opacity = 1.0;
            SparklinePeakDot.Visibility = Visibility.Visible;
        }
        else
        {
            Canvas.SetLeft(SparklinePeakDot, horizontalInset + usableWidth - dotSize / 2.0);
            Canvas.SetTop(SparklinePeakDot, baselineY - dotSize / 2.0);
            SparklinePeakDot.Opacity = 0.55;
            SparklinePeakDot.Visibility = Visibility.Visible;
        }
    }

    private void TopmostTimer_Tick(object? sender, EventArgs args)
    {
        UpdateFullscreenVisibility();

        if (!_refreshTimer.IsEnabled)
        {
            var nowUtc = DateTimeOffset.UtcNow;
            if (!_isHiddenForFullscreen && _currentSettings.ChartMode != OverlayChartMode.None)
            {
                var currentBucketUtc = HourlyPeakHistory.TruncateToBucket(nowUtc);
                if (currentBucketUtc != _lastChartBucketUtc)
                {
                    RenderPeakSparkline(nowUtc);
                }
            }

            if (_isPeakHistoryDirty && nowUtc - _lastPeakSaveUtc >= PeakHistorySaveInterval)
            {
                _peakHistoryStore.Save(_peakHistory, nowUtc);
                _lastPeakSaveUtc = nowUtc;
                _isPeakHistoryDirty = false;
            }
        }

        _topmostTickCounter++;
        if (_topmostTickCounter < TopmostAssertEveryNTicks)
        {
            return;
        }

        _topmostTickCounter = 0;
        if (_isHiddenForFullscreen || _isDragging || _isContextMenuOpen)
        {
            return;
        }

        AssertTopMost();
    }

    private void OnForegroundWindowChanged()
    {
        if (!_isPositionInitialized)
        {
            return;
        }

        UpdateFullscreenVisibility();
    }

    private void UpdateFullscreenVisibility()
    {
        if (!_isPositionInitialized || _windowHandle == IntPtr.Zero)
        {
            return;
        }

        if (!_currentSettings.HideInFullscreen)
        {
            if (_isHiddenForFullscreen)
            {
                RestoreOverlayFromFullscreen();
            }

            return;
        }

        if (_isDragging || _isContextMenuOpen)
        {
            return;
        }

        var shouldHide = FullscreenAppDetector.IsFullscreenAppCoveringOverlay(_windowHandle);
        if (shouldHide == _isHiddenForFullscreen)
        {
            return;
        }

        if (shouldHide)
        {
            _isHiddenForFullscreen = true;
            if (_refreshTimer.IsEnabled)
            {
                _refreshTimer.Stop();
            }

            Visibility = Visibility.Hidden;
            return;
        }

        RestoreOverlayFromFullscreen();
    }

    private void RestoreOverlayFromFullscreen()
    {
        _isHiddenForFullscreen = false;
        var elapsed = _monotonicClock.Elapsed;
        _lastFrameTickTime = elapsed;
        var displayedApm = _apmCalculator.Update(elapsed);
        var smoothApm = _apmCalculator.DisplayedApm;

        _lastDisplayedApm = displayedApm;
        ApmTextBlock.Text = displayedApm.ToString(CultureInfo.InvariantCulture);
        ApplyDynamicForeground(displayedApm);
        UpdateStickerForSettingsOrApm(displayedApm, smoothApm, animateTransition: false);

        if (_currentSettings.ChartMode != OverlayChartMode.None)
        {
            RenderPeakSparkline(DateTimeOffset.UtcNow);
        }

        Visibility = Visibility.Visible;
        AssertTopMost();
        UpdateRefreshTimerSchedule(displayedApm, _apmCalculator.RawApm);
    }

    private void AssertTopMost()
    {
        if (_windowHandle == IntPtr.Zero)
        {
            return;
        }

        NativeMethods.SetWindowPos(
            _windowHandle,
            NativeMethods.HwndTopMost,
            0,
            0,
            0,
            0,
            NativeMethods.SwpNoMove | NativeMethods.SwpNoSize | NativeMethods.SwpNoActivate);
    }

    private void ApplyWindowClickThroughStyle(bool enabled)
    {
        if (_windowHandle == IntPtr.Zero)
        {
            return;
        }

        var existingStyle = NativeMethods.GetWindowLongPtr(_windowHandle, NativeMethods.GwlExStyle);
        var updatedStyle = enabled
            ? existingStyle | NativeMethods.WsExTransparent
            : existingStyle & ~NativeMethods.WsExTransparent;

        if (updatedStyle != existingStyle)
        {
            NativeMethods.SetWindowLongPtr(_windowHandle, NativeMethods.GwlExStyle, updatedStyle);
        }
    }

    private void ApplyInitialPosition()
    {
        var visual = MeasureVisualCapsule();
        var primaryWorkArea = GetPrimaryWorkArea();
        var allWorkAreas = GetAllScreenWorkAreas(primaryWorkArea);

        WindowPoint targetPoint;
        if (_currentSettings.WindowLeft.HasValue && _currentSettings.WindowTop.HasValue)
        {
            var desiredCapsule = new WindowPoint(
                _currentSettings.WindowLeft.Value + visual.OffsetLeft,
                _currentSettings.WindowTop.Value + visual.OffsetTop);
            var clampedCapsule = WindowPositionClamper.Clamp(
                desiredCapsule,
                visual.Width,
                visual.Height,
                allWorkAreas,
                primaryWorkArea);
            targetPoint = new WindowPoint(
                clampedCapsule.Left - visual.OffsetLeft,
                clampedCapsule.Top - visual.OffsetTop);
        }
        else
        {
            var defaultCapsule = WindowPositionClamper.GetDefaultPosition(
                primaryWorkArea,
                visual.Width,
                visual.Height);
            targetPoint = new WindowPoint(
                defaultCapsule.Left - visual.OffsetLeft,
                defaultCapsule.Top - visual.OffsetTop);
        }

        Left = targetPoint.Left;
        Top = targetPoint.Top;
    }

    private void ClampCurrentPosition(bool persistIfMoved)
    {
        var visual = MeasureVisualCapsule();
        var primaryWorkArea = GetPrimaryWorkArea();
        var allWorkAreas = GetAllScreenWorkAreas(primaryWorkArea);

        var currentCapsule = new WindowPoint(Left + visual.OffsetLeft, Top + visual.OffsetTop);
        var clampedCapsule = WindowPositionClamper.Clamp(
            currentCapsule,
            visual.Width,
            visual.Height,
            allWorkAreas,
            primaryWorkArea);
        var clampedWindow = new WindowPoint(
            clampedCapsule.Left - visual.OffsetLeft,
            clampedCapsule.Top - visual.OffsetTop);

        var moved = Math.Abs(clampedWindow.Left - Left) > 0.5 || Math.Abs(clampedWindow.Top - Top) > 0.5;
        if (moved)
        {
            Left = clampedWindow.Left;
            Top = clampedWindow.Top;
            if (persistIfMoved)
            {
                PositionCommitted?.Invoke(this, clampedWindow);
            }
        }
    }

    private (double OffsetLeft, double OffsetTop, double Width, double Height) MeasureVisualCapsule()
    {
        UpdateLayout();
        var capsuleWidth = CapsuleBorder.ActualWidth > 1.0 ? CapsuleBorder.ActualWidth : _currentSizeMetrics.MinWidth;
        var capsuleHeight = CapsuleBorder.ActualHeight > 1.0 ? CapsuleBorder.ActualHeight : 34.0;

        double offsetLeft = 4.0;
        double offsetTop = 4.0;
        if (CapsuleBorder.IsLoaded && ActualWidth > 1.0 && ActualHeight > 1.0)
        {
            var origin = CapsuleBorder.TranslatePoint(new System.Windows.Point(0, 0), this);
            offsetLeft = origin.X;
            offsetTop = origin.Y;
        }

        return (offsetLeft, offsetTop, capsuleWidth, capsuleHeight);
    }

    private static ScreenRect GetPrimaryWorkArea()
    {
        var area = SystemParameters.WorkArea;
        return new ScreenRect(area.Left, area.Top, area.Width, area.Height);
    }

    private IReadOnlyList<ScreenRect> GetAllScreenWorkAreas(ScreenRect primaryWorkArea)
    {
        var screens = System.Windows.Forms.Screen.AllScreens;
        if (screens.Length <= 1)
        {
            return [primaryWorkArea];
        }

        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget is null)
        {
            return [primaryWorkArea];
        }

        var transform = source.CompositionTarget.TransformFromDevice;
        var result = new List<ScreenRect>(screens.Length);

        foreach (var screen in screens)
        {
            var area = screen.WorkingArea;
            var topLeft = transform.Transform(new System.Windows.Point(area.Left, area.Top));
            var bottomRight = transform.Transform(new System.Windows.Point(area.Right, area.Bottom));
            result.Add(new ScreenRect(
                topLeft.X,
                topLeft.Y,
                Math.Max(1.0, bottomRight.X - topLeft.X),
                Math.Max(1.0, bottomRight.Y - topLeft.Y)));
        }

        return result;
    }

    private void CapsuleBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs args)
    {
        if (_currentSettings.IsClickThroughLocked || args.ChangedButton != MouseButton.Left)
        {
            return;
        }

        _isDragging = true;
        _dragStartCursorScreenPx = PointToScreen(args.GetPosition(this));
        _dragStartWindowPosition = new WindowPoint(Left, Top);
        _dragPrimaryWorkArea = GetPrimaryWorkArea();
        _dragWorkAreas = GetAllScreenWorkAreas(_dragPrimaryWorkArea);
        CapsuleBorder.CaptureMouse();
        args.Handled = true;
    }

    private void CapsuleBorder_MouseMove(object sender, System.Windows.Input.MouseEventArgs args)
    {
        if (!_isDragging || args.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var currentCursorScreenPx = PointToScreen(args.GetPosition(this));
        var deltaPxX = currentCursorScreenPx.X - _dragStartCursorScreenPx.X;
        var deltaPxY = currentCursorScreenPx.Y - _dragStartCursorScreenPx.Y;

        var dpiScale = VisualTreeHelper.GetDpi(this);
        var scaleX = dpiScale.DpiScaleX > 0.0 ? dpiScale.DpiScaleX : 1.0;
        var scaleY = dpiScale.DpiScaleY > 0.0 ? dpiScale.DpiScaleY : 1.0;

        var desiredPosition = new WindowPoint(
            _dragStartWindowPosition.Left + deltaPxX / scaleX,
            _dragStartWindowPosition.Top + deltaPxY / scaleY);

        var visual = MeasureVisualCapsule();
        var desiredCapsule = new WindowPoint(
            desiredPosition.Left + visual.OffsetLeft,
            desiredPosition.Top + visual.OffsetTop);
        var snappedCapsule = WindowPositionClamper.SnapAndClamp(
            desiredCapsule,
            visual.Width,
            visual.Height,
            _dragWorkAreas,
            _dragPrimaryWorkArea,
            snapToEdges: _currentSettings.SnapToScreenEdges);

        Left = snappedCapsule.Left - visual.OffsetLeft;
        Top = snappedCapsule.Top - visual.OffsetTop;
    }

    private void CapsuleBorder_MouseLeftButtonUp(object sender, MouseButtonEventArgs args)
    {
        if (!_isDragging)
        {
            return;
        }

        FinishDrag();
        args.Handled = true;
    }

    private void CapsuleBorder_LostMouseCapture(object sender, System.Windows.Input.MouseEventArgs args)
    {
        if (_isDragging)
        {
            FinishDrag();
        }
    }

    private void FinishDrag()
    {
        _isDragging = false;
        if (CapsuleBorder.IsMouseCaptured)
        {
            CapsuleBorder.ReleaseMouseCapture();
        }

        ClampCurrentPosition(persistIfMoved: false);
        PositionCommitted?.Invoke(this, new WindowPoint(Left, Top));
    }

    private void OverlayContextMenu_Opened(object sender, RoutedEventArgs args)
    {
        _isContextMenuOpen = true;
    }

    private void OverlayContextMenu_Closed(object sender, RoutedEventArgs args)
    {
        _isContextMenuOpen = false;
    }

    private void OpenSettingsMenuItem_Click(object sender, RoutedEventArgs args)
    {
        OpenSettingsRequested?.Invoke(this, EventArgs.Empty);
    }

    private void StickerNoneMenuItem_Click(object sender, RoutedEventArgs args)
    {
        SelectStickerModeRequested?.Invoke(this, OverlayStickerMode.None);
    }

    private void StickerEmojiMenuItem_Click(object sender, RoutedEventArgs args)
    {
        SelectStickerModeRequested?.Invoke(this, OverlayStickerMode.MoodEmoji);
    }

    private void StickerFlameMenuItem_Click(object sender, RoutedEventArgs args)
    {
        SelectStickerModeRequested?.Invoke(this, OverlayStickerMode.Flame);
    }

    private void ToggleApmNumberMenuItem_Click(object sender, RoutedEventArgs args)
    {
        ToggleApmNumberRequested?.Invoke(this, EventArgs.Empty);
    }

    private void ToggleChartModeMenuItem_Click(object sender, RoutedEventArgs args)
    {
        ToggleChartModeRequested?.Invoke(this, EventArgs.Empty);
    }

    private void ToggleLockMenuItem_Click(object sender, RoutedEventArgs args)
    {
        ToggleClickThroughRequested?.Invoke(this, EventArgs.Empty);
    }

    private void ResetPositionMenuItem_Click(object sender, RoutedEventArgs args)
    {
        ResetPositionRequested?.Invoke(this, EventArgs.Empty);
    }

    private void ToggleAutoStartMenuItem_Click(object sender, RoutedEventArgs args)
    {
        ToggleAutoStartRequested?.Invoke(this, EventArgs.Empty);
    }

    private void CheckUpdatesMenuItem_Click(object sender, RoutedEventArgs args)
    {
        CheckForUpdatesRequested?.Invoke(this, EventArgs.Empty);
    }

    private void ExitMenuItem_Click(object sender, RoutedEventArgs args)
    {
        ExitRequested?.Invoke(this, EventArgs.Empty);
    }

    private void SystemEvents_DisplaySettingsChanged(object? sender, EventArgs args)
    {
        Dispatcher.BeginInvoke(() =>
        {
            ClampCurrentPosition(persistIfMoved: true);
            UpdateFullscreenVisibility();
        });
    }

    private void SystemEvents_SessionSwitch(object? sender, SessionSwitchEventArgs args)
    {
        Dispatcher.BeginInvoke(() => _repeatFilter.Reset());
    }
}

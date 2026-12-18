using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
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
    private static readonly TimeSpan CollapseSlideDuration = TimeSpan.FromMilliseconds(260);
    private static readonly TimeSpan CollapseFadeDuration = TimeSpan.FromMilliseconds(210);
    private static readonly TimeSpan HandleRevealDelay = TimeSpan.FromMilliseconds(85);
    private static readonly TimeSpan HandleRevealDuration = TimeSpan.FromMilliseconds(220);
    private static readonly TimeSpan ExpandSlideDuration = TimeSpan.FromMilliseconds(240);
    private static readonly TimeSpan ExpandFadeDuration = TimeSpan.FromMilliseconds(190);
    private static readonly TimeSpan HandleHideDuration = TimeSpan.FromMilliseconds(140);
    private static readonly TimeSpan HoverNudgeDuration = TimeSpan.FromMilliseconds(120);
    private static readonly TimeSpan CaretFollowIdleReturnDelay = TimeSpan.FromSeconds(5.0);
    private static readonly TimeSpan CaretFocusLostDebounce = TimeSpan.FromMilliseconds(260);
    private static readonly TimeSpan CompanionTypingTrackingWindow = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan CompanionFadeInDuration = TimeSpan.FromMilliseconds(165);
    private static readonly TimeSpan CompanionFadeOutDuration = TimeSpan.FromMilliseconds(190);
    private const nuint MinMaxSubclassId = 1;
    private static readonly TimeSpan PortalDepartDuration = TimeSpan.FromMilliseconds(75);
    private static readonly TimeSpan PortalArriveDuration = TimeSpan.FromMilliseconds(155);
    private const int TopmostAssertEveryNTicks = 4;

    private static readonly Geometry ChevronLeftGeometry = CreateFrozenGeometry("M 5.5,1 L 1,5.5 L 5.5,10");
    private static readonly Geometry ChevronRightGeometry = CreateFrozenGeometry("M 1,1 L 5.5,5.5 L 1,10");
    private static readonly Geometry ChevronDownGeometry = CreateFrozenGeometry("M 1,1 L 5.5,5.5 L 10,1");
    private static readonly Geometry ChevronUpGeometry = CreateFrozenGeometry("M 1,5.5 L 5.5,1 L 10,5.5");

    private readonly Stopwatch _monotonicClock = Stopwatch.StartNew();
    private readonly KeyRepeatFilter _repeatFilter = new();
    private readonly ApmCalculator _apmCalculator = new();
    private readonly EdgeAutoHideController _edgeAutoHide = new();
    private readonly WindowSpringAnimator _springAnimator = new();
    private readonly PeakHistoryStore _peakHistoryStore;
    private readonly HourlyPeakHistory _peakHistory;
    private readonly DispatcherTimer _refreshTimer;
    private readonly DispatcherTimer _topmostTimer;

    private RawKeyboardListener? _keyboardListener;
    private ForegroundWindowMonitor? _foregroundMonitor;
    private CaretPositionTracker? _caretTracker;
    private NativeMethods.SubclassProc? _minMaxSubclassProc;
    private IntPtr _windowHandle;
    private AppSettings _currentSettings;
    private ThemePreset _currentTheme;
    private OverlaySizeMetrics _currentSizeMetrics;
    private int _lastDisplayedApm = -1;
    private string _lastAppliedForegroundHex = string.Empty;
    private MoodEmojiState _currentMoodState = MoodEmojiResolver.IdleState;
    private FlameTier _currentFlameTier = FlameTier.Ember;
    private MilkFrogState _currentMilkFrogState = MilkFrogResolver.ShushState;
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
    private enum CaretFollowPhase
    {
        AtHome = 0,
        CompanionHidden = 1,
        CompanionVisible = 2
    }

    private bool _isDragging;
    private bool _isContextMenuOpen;
    private bool _isPositionInitialized;
    private bool _isHiddenForFullscreen;
    private bool _isSettingsPreviewActive;
    private bool _isDwmFrostedGlassApplied;
    private bool _canUseDwmAcrylicBackdrop = true;
    private CaretFollowPhase _caretFollowPhase = CaretFollowPhase.AtHome;
    private TimeSpan _lastCaretActivityTime = TimeSpan.MinValue;
    private TimeSpan? _caretLostSince;
    private WindowPoint? _lastCaretCapsulePixelPosition;
    private WindowPoint? _savedHomeWindowPoint;
    private bool _isSpringSubscribed;
    private TimeSpan _lastSpringRenderTime;
    private int _companionFadeGeneration;
    private bool _isCompanionFading;
    private bool _isPortalTransitionActive;
    private int _portalPhase;
    private TimeSpan _portalPhaseStartTime;
    private WindowPoint _portalSegmentStart;
    private WindowPoint _portalSegmentEnd;
    private WindowPoint _portalArriveStart;
    private WindowPoint _portalFinalTarget;
    private IReadOnlyList<ScreenRect>? _cachedScreenWorkAreas;
    private DockedScreenEdge _currentDockedEdge = DockedScreenEdge.None;
    private DockedScreenEdge _collapsedVisualEdge = DockedScreenEdge.None;
    private bool _isEdgeCollapsed;
    private int _edgeAnimationGeneration;
    private bool _isEdgeHandleHovered;
    private System.Windows.Media.Brush _edgeHandleNormalBorderBrush = System.Windows.Media.Brushes.Transparent;
    private System.Windows.Media.Brush _edgeHandleHoverBorderBrush = System.Windows.Media.Brushes.Transparent;
    private string? _availableUpdateTag;
    private int _topmostTickCounter;
    private System.Windows.Point _dragStartCursorScreenPx;
    private WindowPoint _dragStartWindowPosition;
    private IReadOnlyList<ScreenRect> _dragWorkAreas = [];
    private ScreenRect _dragPrimaryWorkArea;

    public OverlayWindow(AppSettings initialSettings, PeakHistoryStore? peakHistoryStore = null)
    {
        InitializeComponent();
        Icon = TrayIconFactory.CreateWindowIconSource();

        _currentSettings = initialSettings.Clone();
        _currentSettings.Normalize();
        _currentTheme = ThemeCatalog.GetByIdOrDefault(_currentSettings.ThemeId);
        _currentSizeMetrics = ThemeCatalog.GetSizeMetrics(_currentSettings.SizePreset);
        _canUseDwmAcrylicBackdrop = FrostedBackdropPolicy.CanUseDwmAcrylic(
            FrostedBackdropPolicy.CaptureCurrentEnvironment());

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
        SystemEvents.UserPreferenceChanged += SystemEvents_UserPreferenceChanged;
    }

    public event EventHandler? OpenSettingsRequested;
    public event EventHandler<OverlayStickerMode>? SelectStickerModeRequested;
    public event EventHandler<OverlayNumberMode>? SelectNumberModeRequested;
    public event EventHandler? ToggleChartModeRequested;
    public event EventHandler? ToggleClickThroughRequested;
    public event EventHandler? ToggleAutoHideAtEdgeRequested;
    public event EventHandler? ToggleFollowTypingCaretRequested;
    public event EventHandler? ResetPositionRequested;
    public event EventHandler? ToggleAutoStartRequested;
    public event EventHandler? CheckForUpdatesRequested;
    public event EventHandler? ExitRequested;
    public event EventHandler<WindowPoint>? PositionCommitted;

    public void ApplySettings(AppSettings settings)
    {
        var previousSettings = _currentSettings;
        _currentSettings = settings.Clone();
        _currentSettings.Normalize();

        var visualAppearanceChanged = previousSettings is not null
            && (!string.Equals(previousSettings.ThemeId, _currentSettings.ThemeId, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(previousSettings.BackgroundColorHex, _currentSettings.BackgroundColorHex, StringComparison.OrdinalIgnoreCase)
                || Math.Abs(previousSettings.BackgroundOpacity - _currentSettings.BackgroundOpacity) > 0.001
                || previousSettings.EnableFrostedGlass != _currentSettings.EnableFrostedGlass
                || previousSettings.SizePreset != _currentSettings.SizePreset
                || previousSettings.FontPreset != _currentSettings.FontPreset
                || previousSettings.StickerMode != _currentSettings.StickerMode
                || previousSettings.NumberMode != _currentSettings.NumberMode
                || previousSettings.ShowApmUnit != _currentSettings.ShowApmUnit
                || previousSettings.ChartMode != _currentSettings.ChartMode
                || previousSettings.EnableSpeedColoring != _currentSettings.EnableSpeedColoring);

        _currentTheme = ThemeCatalog.GetByIdOrDefault(_currentSettings.ThemeId);
        _currentSizeMetrics = ThemeCatalog.GetSizeMetrics(_currentSettings.SizePreset);

        _apmCalculator.WindowSeconds = _currentSettings.WindowSeconds;
        _repeatFilter.IgnoreRepeatedSameKey = _currentSettings.IgnoreRepeatedSameKey;

        var backgroundRgb = AppSettings.ParseRgbHexOrFallback(_currentSettings.BackgroundColorHex, (20, 22, 27));
        var backgroundAlpha = (byte)Math.Round(Math.Clamp(_currentSettings.BackgroundOpacity, 0.0, 1.0) * 255.0);
        ApplyFrostedLayoutMetrics();

        var borderRgb = AppSettings.ParseRgbHexOrFallback(_currentTheme.BorderHex, (255, 255, 255));
        var borderAlpha = (byte)Math.Round(Math.Clamp(_currentTheme.BorderOpacity, 0.0, 1.0) * 255.0);

        ApplyCapsuleSurfaceStyling(backgroundRgb, backgroundAlpha, borderRgb, borderAlpha, useFrostedSurface: ShouldUseDwmFrostedGlassNow());

        CapsuleBorder.Padding = new Thickness(
            _currentSizeMetrics.HorizontalPadding,
            _currentSizeMetrics.VerticalPadding,
            _currentSizeMetrics.HorizontalPadding,
            _currentSizeMetrics.VerticalPadding);
        CapsuleBorder.MinWidth = _currentSizeMetrics.MinWidth;
        CapsuleBorder.Cursor = _currentSettings.IsClickThroughLocked
            ? System.Windows.Input.Cursors.Arrow
            : System.Windows.Input.Cursors.SizeAll;

        ApplyEdgeHandleThemeStyling(backgroundRgb, backgroundAlpha, borderRgb, borderAlpha);

        ApmTextBlock.FontSize = _currentSizeMetrics.FontSize;
        ApmUnitTextBlock.FontSize = _currentSizeMetrics.UnitFontSize;
        var hudFontFamily = FontCatalog.ResolveOverlayFontFamily(_currentSettings.FontPreset);
        ApmTextBlock.FontFamily = hudFontFamily;
        ApmUnitTextBlock.FontFamily = hudFontFamily;
        PeakLabelTextBlock.FontFamily = hudFontFamily;
        PeakApmTextBlock.FontFamily = hudFontFamily;
        var usesTextOutline = _currentTheme.TextShadowOpacity > 0.01 && _currentTheme.TextShadowBlurRadius > 0.0;
        ApmUnitTextBlock.Margin = new Thickness(
            _currentSizeMetrics.Preset == OverlaySizePreset.Small ? 3.0 : 3.5,
            0.0,
            0.0,
            _currentSizeMetrics.Preset switch
            {
                OverlaySizePreset.Small => usesTextOutline ? 2.5 : 1.8,
                OverlaySizePreset.Large => usesTextOutline ? 5.2 : 3.6,
                _ => usesTextOutline ? 3.8 : 2.6
            });
        ApmNumberPanel.Visibility = _currentSettings.ShowApmNumber ? Visibility.Visible : Visibility.Collapsed;
        ApmUnitTextBlock.Visibility = _currentSettings.ShowApmUnit ? Visibility.Visible : Visibility.Collapsed;

        var hasSticker = _currentSettings.StickerMode != OverlayStickerMode.None;
        var hasChart = _currentSettings.ChartMode != OverlayChartMode.None;
        var hasNumber = _currentSettings.ShowApmNumber;
        var hasProgressBar = _currentSettings.NumberMode is OverlayNumberMode.ProgressBar or OverlayNumberMode.NumberAndBar;
        var hasMiddleModule = hasNumber || hasProgressBar;

        var isLightSurface = ApmColorResolver.IsLightSurface(_currentSettings, _currentTheme);
        ApmProgressBar.Visibility = hasProgressBar ? Visibility.Visible : Visibility.Collapsed;
        ApmProgressBar.Margin = new Thickness(
            hasNumber ? (_currentSizeMetrics.Preset == OverlaySizePreset.Small ? 4.0 : 6.0) : 0.0,
            0.0,
            0.0,
            0.0);
        ApmProgressBar.ConfigureMetrics(
            _currentSizeMetrics.Preset,
            isLightSurface,
            _currentSettings.EnableSpeedColoring,
            usesTextOutline);

        var stickerDisplaySize = _currentSettings.StickerMode switch
        {
            OverlayStickerMode.Flame => Math.Round(_currentSizeMetrics.EmojiFontSize * 1.15),
            OverlayStickerMode.MilkFrog => Math.Round(_currentSizeMetrics.EmojiFontSize * 1.32),
            _ => _currentSizeMetrics.EmojiFontSize
        };
        StickerImage.Visibility = hasSticker ? Visibility.Visible : Visibility.Collapsed;
        StickerImage.Width = stickerDisplaySize;
        StickerImage.Height = stickerDisplaySize;
        var rightGap = hasMiddleModule
            ? (_currentSizeMetrics.Preset == OverlaySizePreset.Small ? 4.5 : (_currentSizeMetrics.Preset == OverlaySizePreset.Large ? 7.5 : 6.0))
            : 0.0;
        if (_currentSettings.StickerMode == OverlayStickerMode.MilkFrog)
        {
            var verticalInset = _currentSizeMetrics.Preset == OverlaySizePreset.Small
                ? -2.5
                : (_currentSizeMetrics.Preset == OverlaySizePreset.Large ? -4.5 : -3.5);
            var leftInset = _currentSizeMetrics.Preset == OverlaySizePreset.Small
                ? -4.0
                : (_currentSizeMetrics.Preset == OverlaySizePreset.Large ? -6.5 : -5.0);
            var rightMargin = hasMiddleModule ? Math.Max(3.0, rightGap - 1.0) : leftInset;
            StickerImage.Margin = new Thickness(leftInset, verticalInset, rightMargin, verticalInset);
        }
        else
        {
            StickerImage.Margin = new Thickness(0.0, 0.0, rightGap, 0.0);
        }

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

        if (_currentSettings.StickerMode != OverlayStickerMode.MilkFrog)
        {
            AnimatedMilkFrogRepository.ReleaseAll();
        }

        StandardChartPanel.Visibility = hasChart ? Visibility.Visible : Visibility.Collapsed;
        ChartDivider.Visibility = hasChart && (hasSticker || hasMiddleModule)
            ? Visibility.Visible
            : Visibility.Collapsed;
        PeakLabelTextBlock.FontSize = _currentSizeMetrics.PeakFontSize;
        PeakApmTextBlock.FontSize = _currentSizeMetrics.PeakFontSize;
        SparklineCanvas.Width = _currentSizeMetrics.ChartWidth;
        SparklineCanvas.Height = _currentSizeMetrics.ChartHeight;

        HudMetricsPanel.Effect = null;
        if (usesTextOutline)
        {
            var shadowRgb = AppSettings.ParseRgbHexOrFallback(_currentTheme.TextShadowHex, (0, 0, 0));
            var outlineAlpha = (byte)Math.Round(Math.Clamp(_currentTheme.TextShadowOpacity * 0.78, 0.45, 0.78) * 255.0);
            var outlineBrush = new SolidColorBrush(
                System.Windows.Media.Color.FromArgb(outlineAlpha, shadowRgb.Red, shadowRgb.Green, shadowRgb.Blue));
            outlineBrush.Freeze();

            ApmTextBlock.OutlineBrush = outlineBrush;
            ApmTextBlock.OutlineThickness = Math.Clamp(_currentSizeMetrics.FontSize * 0.105, 1.65, 2.75);
            ApmUnitTextBlock.OutlineBrush = outlineBrush;
            ApmUnitTextBlock.OutlineThickness = Math.Clamp(_currentSizeMetrics.UnitFontSize * 0.15, 1.3, 1.85);
            PeakLabelTextBlock.OutlineBrush = outlineBrush;
            PeakLabelTextBlock.OutlineThickness = 1.35;
            PeakApmTextBlock.OutlineBrush = outlineBrush;
            PeakApmTextBlock.OutlineThickness = 1.35;
            SparklineOutline.Stroke = outlineBrush;
            SparklineOutline.Visibility = Visibility.Visible;
            SparklinePeakDot.Stroke = outlineBrush;
            SparklinePeakDot.StrokeThickness = 1.0;
        }
        else
        {
            ApmTextBlock.OutlineBrush = null;
            ApmTextBlock.OutlineThickness = 0.0;
            ApmUnitTextBlock.OutlineBrush = null;
            ApmUnitTextBlock.OutlineThickness = 0.0;
            PeakLabelTextBlock.OutlineBrush = null;
            PeakLabelTextBlock.OutlineThickness = 0.0;
            PeakApmTextBlock.OutlineBrush = null;
            PeakApmTextBlock.OutlineThickness = 0.0;
            SparklineOutline.Visibility = Visibility.Collapsed;
            SparklinePeakDot.Stroke = null;
            SparklinePeakDot.StrokeThickness = 0.0;
        }

        ApplyContextMenuLocalization(LocalizationService.GetStrings(_currentSettings.Language));

        StickerNoneMenuItem.IsChecked = _currentSettings.StickerMode == OverlayStickerMode.None;
        StickerEmojiMenuItem.IsChecked = _currentSettings.StickerMode == OverlayStickerMode.MoodEmoji;
        StickerFlameMenuItem.IsChecked = _currentSettings.StickerMode == OverlayStickerMode.Flame;
        StickerMilkFrogMenuItem.IsChecked = _currentSettings.StickerMode == OverlayStickerMode.MilkFrog;
        NumberModeNoneMenuItem.IsChecked = _currentSettings.NumberMode == OverlayNumberMode.None;
        NumberModeDigitsMenuItem.IsChecked = _currentSettings.NumberMode == OverlayNumberMode.Number;
        NumberModeBarMenuItem.IsChecked = _currentSettings.NumberMode == OverlayNumberMode.ProgressBar;
        NumberModeBothMenuItem.IsChecked = _currentSettings.NumberMode == OverlayNumberMode.NumberAndBar;
        ChartSparklineMenuItem.IsChecked = hasChart;
        LockMenuItem.IsChecked = _currentSettings.IsClickThroughLocked;
        AutoHideAtEdgeMenuItem.IsChecked = _currentSettings.AutoHideAtScreenEdge;
        FollowTypingCaretMenuItem.IsChecked = _currentSettings.FollowTypingCaret;
        AutoStartMenuItem.IsChecked = _currentSettings.AutoStartEnabled;

        _lastAppliedForegroundHex = string.Empty;
        _hasInitializedStickerState = false;
        _lastFrameTickTime = _monotonicClock.Elapsed;
        var displayedApm = Math.Max(0, _lastDisplayedApm);
        ApplyDynamicForeground(displayedApm);
        UpdateStickerForSettingsOrApm(displayedApm, _apmCalculator.DisplayedApm, animateTransition: false);
        if (hasProgressBar)
        {
            ApmProgressBar.UpdateState(_apmCalculator.DisplayedApm, deltaSeconds: 0.0);
        }

        RenderPeakSparkline(DateTimeOffset.UtcNow);

        ApplyWindowClickThroughStyle(ResolveEffectiveClickThrough());
        SyncFrostedGlassBackdrop();
        UpdateRefreshTimerSchedule(displayedApm, _apmCalculator.RawApm);
        UpdateFullscreenVisibility();

        if (_isPositionInitialized)
        {
            SyncCaretFollowModeState();
            if (!_currentSettings.FollowTypingCaret
                && _isEdgeCollapsed
                && _currentSettings.AutoHideAtScreenEdge
                && visualAppearanceChanged)
            {
                _edgeAutoHide.TriggerManualPeek(_monotonicClock.Elapsed, TimeSpan.FromSeconds(4.0));
            }

            UpdateEdgeAutoHideState(animate: true);
            Dispatcher.BeginInvoke(() =>
            {
                if (!_currentSettings.FollowTypingCaret || _isSettingsPreviewActive)
                {
                    AnchorDockedEdgeAndClamp(persistIfMoved: false);
                    UpdateEdgeAutoHideState(animate: true);
                }
            }, DispatcherPriority.Loaded);
        }
    }

    public void SetSettingsPreviewActive(bool isActive)
    {
        if (_isSettingsPreviewActive == isActive)
        {
            return;
        }

        _isSettingsPreviewActive = isActive;
        if (!_isPositionInitialized)
        {
            return;
        }

        ApplyWindowClickThroughStyle(ResolveEffectiveClickThrough());
        if (_currentSettings.FollowTypingCaret)
        {
            if (isActive)
            {
                _caretTracker?.SetTrackingActive(false);
                ShowHomeForPreviewOrClassicMode();
            }
            else
            {
                HideCompanionOverlay(animate: true);
            }
        }
    }

    private void ApplyContextMenuLocalization(LocalizedStrings strings)
    {
        OpenSettingsMenuItem.Header = strings.MenuOpenSettings;
        StickerMenuHeader.Header = strings.MenuSticker;
        StickerNoneMenuItem.Header = strings.MenuOff;
        StickerEmojiMenuItem.Header = strings.MenuMoodEmoji;
        StickerFlameMenuItem.Header = strings.MenuDynamicFlame;
        StickerMilkFrogMenuItem.Header = strings.MenuMilkFrog;
        ApmMeterMenuHeader.Header = strings.MenuApmMeter;
        NumberModeNoneMenuItem.Header = strings.MenuOff;
        NumberModeDigitsMenuItem.Header = strings.MenuNumberOnly;
        NumberModeBarMenuItem.Header = strings.MenuProgressBar;
        NumberModeBothMenuItem.Header = strings.MenuNumberAndBar;
        ChartSparklineMenuItem.Header = strings.MenuChartSparkline;
        LockMenuItem.Header = strings.MenuLockClickThrough;
        AutoHideAtEdgeMenuItem.Header = strings.MenuAutoHideAtEdge;
        FollowTypingCaretMenuItem.Header = strings.MenuFollowTypingCaret;
        ResetPositionMenuItem.Header = strings.MenuResetPosition;
        AutoStartMenuItem.Header = strings.MenuAutoStart;
        ApplyUpdateMenuHeader(strings);
        ExitMenuItem.Header = strings.MenuExit;
        EdgeExpandHandle.ToolTip = strings.EdgeHandleTooltip;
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
        StopSpringGlide();
        _caretLostSince = null;
        _lastCaretCapsulePixelPosition = null;

        var visual = MeasureVisualCapsule();
        var primaryWorkArea = GetPrimaryWorkArea();
        var defaultCapsulePoint = WindowPositionClamper.GetDefaultPosition(primaryWorkArea, visual.Width, visual.Height);
        var windowPoint = new WindowPoint(
            defaultCapsulePoint.Left - visual.OffsetLeft,
            defaultCapsulePoint.Top - visual.OffsetTop);
        Left = windowPoint.Left;
        Top = windowPoint.Top;
        _savedHomeWindowPoint = windowPoint;
        _springAnimator.SnapTo(GetCurrentWindowPixelPosition());
        PositionCommitted?.Invoke(this, windowPoint);
        if (!_currentSettings.FollowTypingCaret || _isSettingsPreviewActive)
        {
            _caretFollowPhase = CaretFollowPhase.AtHome;
            ApplyWindowClickThroughStyle(ResolveEffectiveClickThrough());
            RefreshDockedEdge();
            _edgeAutoHide.ResetIdleTimer(_monotonicClock.Elapsed);
            UpdateEdgeAutoHideState(animate: true);
        }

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
            _minMaxSubclassProc = MinMaxSubclassProc;
            NativeMethods.SetWindowSubclass(_windowHandle, _minMaxSubclassProc, MinMaxSubclassId, 0);
            _canUseDwmAcrylicBackdrop = FrostedBackdropPolicy.CanUseDwmAcrylic(
                FrostedBackdropPolicy.CaptureCurrentEnvironment());
            ApplyFrostedLayoutMetrics();
            SyncFrostedGlassBackdrop();
            InvalidateMeasure();

            if (HwndSource.FromHwnd(_windowHandle) is HwndSource hwndSource)
            {
                _keyboardListener = new RawKeyboardListener(hwndSource, HandleRawKeyEvent);
                _foregroundMonitor = new ForegroundWindowMonitor(OnForegroundWindowChanged);
            }
        }
    }

    protected override void OnClosed(EventArgs args)
    {
        StopSpringGlide();
        _refreshTimer.Stop();
        _topmostTimer.Stop();
        SystemEvents.DisplaySettingsChanged -= SystemEvents_DisplaySettingsChanged;
        SystemEvents.SessionSwitch -= SystemEvents_SessionSwitch;
        SystemEvents.UserPreferenceChanged -= SystemEvents_UserPreferenceChanged;
        if (_windowHandle != IntPtr.Zero && _minMaxSubclassProc is not null)
        {
            NativeMethods.RemoveWindowSubclass(_windowHandle, _minMaxSubclassProc, MinMaxSubclassId);
            _minMaxSubclassProc = null;
        }

        _keyboardListener?.Dispose();
        _keyboardListener = null;
        _foregroundMonitor?.Dispose();
        _foregroundMonitor = null;
        _caretTracker?.Dispose();
        _caretTracker = null;

        if (_isPeakHistoryDirty)
        {
            _peakHistoryStore.Save(_peakHistory, DateTimeOffset.UtcNow);
            _isPeakHistoryDirty = false;
        }

        base.OnClosed(args);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        _cachedScreenWorkAreas = null;
        InvalidateMeasure();
    }

    private static IntPtr MinMaxSubclassProc(
        IntPtr windowHandle,
        uint message,
        IntPtr wParam,
        IntPtr lParam,
        nuint subclassId,
        nuint referenceData)
    {
        var result = NativeMethods.DefSubclassProc(windowHandle, message, wParam, lParam);
        if (message == NativeMethods.WmGetMinMaxInfo && lParam != IntPtr.Zero)
        {
            var minMaxInfo = Marshal.PtrToStructure<NativeMethods.MinMaxInfo>(lParam);
            minMaxInfo.MinTrackSize = new NativeMethods.NativePoint { X = 1, Y = 1 };
            Marshal.StructureToPtr(minMaxInfo, lParam, fDeleteOld: false);
        }

        return result;
    }

    private void OverlayWindow_Loaded(object sender, RoutedEventArgs args)
    {
        ApplyInitialPosition();
        _savedHomeWindowPoint = new WindowPoint(Left, Top);
        _springAnimator.SnapTo(GetCurrentWindowPixelPosition());
        _isPositionInitialized = true;
        RefreshDockedEdge();
        _edgeAutoHide.ResetIdleTimer(_monotonicClock.Elapsed);
        UpdateFullscreenVisibility();
        SyncCaretFollowModeState();
        UpdateEdgeAutoHideState(animate: false);
        UpdateRefreshTimerSchedule(Math.Max(0, _lastDisplayedApm), _apmCalculator.RawApm);
        _topmostTimer.Start();
        if (!_isHiddenForFullscreen && _caretFollowPhase != CaretFollowPhase.CompanionHidden)
        {
            AssertTopMost();
        }
    }

    private void OverlayWindow_SizeChanged(object sender, SizeChangedEventArgs args)
    {
        if (_isPositionInitialized && !_isDragging)
        {
            if (_currentSettings.FollowTypingCaret && !_isSettingsPreviewActive)
            {
                return;
            }

            AnchorDockedEdgeAndClamp(persistIfMoved: false);
            if (_isEdgeCollapsed && _collapsedVisualEdge != DockedScreenEdge.None)
            {
                ConfigureEdgeHandleForEdge(_collapsedVisualEdge);
                SnapCapsuleToHiddenEdgeOffset(_collapsedVisualEdge);
            }
        }
    }

    private void HandleRawKeyEvent(RawKeyEvent keyEvent)
    {
        var now = _monotonicClock.Elapsed;
        var countedForApm = _repeatFilter.ProcessEvent(keyEvent, now);
        if (countedForApm)
        {
            _apmCalculator.RecordKeyPress(now);
            var expandedByBurst = _edgeAutoHide.RecordInput(now);
            if (_isHiddenForFullscreen)
            {
                var displayedApm = _apmCalculator.Update(now);
                if (_peakHistory.RecordApm(displayedApm, DateTimeOffset.UtcNow))
                {
                    _isPeakHistoryDirty = true;
                }
            }
            else if (_currentSettings.FollowTypingCaret && !_isSettingsPreviewActive)
            {
                if (keyEvent.VirtualKey == 0x1B)
                {
                    if (_caretFollowPhase == CaretFollowPhase.CompanionVisible)
                    {
                        _caretTracker?.RequestProbe();
                    }
                }
                else
                {
                    _lastCaretActivityTime = now;
                    _caretTracker?.NotifyTypingActivityAndRequestProbe();
                }

                if (_caretFollowPhase == CaretFollowPhase.CompanionVisible)
                {
                    EnsureActiveRefreshTimerRunning();
                }
                else
                {
                    var displayedApm = _apmCalculator.Update(now);
                    if (_peakHistory.RecordApm(displayedApm, DateTimeOffset.UtcNow))
                    {
                        _isPeakHistoryDirty = true;
                    }
                }
            }
            else if (_isEdgeCollapsed && !expandedByBurst)
            {
                var displayedApm = _apmCalculator.Update(now);
                if (_peakHistory.RecordApm(displayedApm, DateTimeOffset.UtcNow))
                {
                    _isPeakHistoryDirty = true;
                }
            }
            else
            {
                if (expandedByBurst || _isEdgeCollapsed)
                {
                    TransitionToEdgeExpanded(animate: true);
                }

                EnsureActiveRefreshTimerRunning();
            }

            return;
        }

        if (!_isHiddenForFullscreen
            && _currentSettings.FollowTypingCaret
            && !_isSettingsPreviewActive
            && IsCompanionTypingKeyDown(keyEvent))
        {
            _lastCaretActivityTime = now;
            _caretTracker?.NotifyTypingActivityAndRequestProbe();
            if (_caretFollowPhase == CaretFollowPhase.CompanionVisible)
            {
                EnsureActiveRefreshTimerRunning();
            }
        }
    }

    private static bool IsCompanionTypingKeyDown(RawKeyEvent keyEvent)
    {
        if (keyEvent.IsKeyUp
            || keyEvent.VirtualKey == KeyRepeatFilter.OverrunVirtualKey
            || (keyEvent.MakeCode == 0 && keyEvent.VirtualKey == 0))
        {
            return false;
        }

        return keyEvent.VirtualKey is not (0x10 or 0x11 or 0x12 or 0x1B or 0x5B or 0x5C or 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5);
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
        else if (_currentSettings.StickerMode == OverlayStickerMode.MilkFrog)
        {
            AdvanceStickerFrame(deltaSeconds, playbackSpeed: _currentMilkFrogState.PlaybackSpeed);
            UpdateMilkFrogShake(elapsed.TotalSeconds);
        }

        if (_currentSettings.NumberMode is OverlayNumberMode.ProgressBar or OverlayNumberMode.NumberAndBar)
        {
            ApmProgressBar.UpdateState(Math.Max(displayedApm, smoothApm), deltaSeconds);
        }

        if (_currentSettings.ShowApmNumber)
        {
            UpdateApmNumberOverdriveShake(Math.Max(displayedApm, smoothApm), elapsed.TotalSeconds);
        }
        else if (ApmNumberShakeTransform.X != 0.0 || ApmNumberShakeTransform.Y != 0.0)
        {
            ApmNumberShakeTransform.X = 0.0;
            ApmNumberShakeTransform.Y = 0.0;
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

        if (_caretFollowPhase == CaretFollowPhase.CompanionVisible)
        {
            UpdateCaretFollowLifecycle();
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
        if (!_isPositionInitialized
            || _isHiddenForFullscreen
            || _caretFollowPhase == CaretFollowPhase.CompanionHidden
            || (_isEdgeCollapsed && CapsuleBorder.Visibility == Visibility.Hidden))
        {
            if (_refreshTimer.IsEnabled)
            {
                _refreshTimer.Stop();
            }

            return;
        }

        var isTypingOrDecaying = displayedApm > 0 || rawApm > 0.0 || _apmCalculator.DisplayedApm > 0.01;
        if (isTypingOrDecaying || _caretFollowPhase == CaretFollowPhase.CompanionVisible)
        {
            EnsureActiveRefreshTimerRunning();
            return;
        }

        if (_currentSettings.StickerMode == OverlayStickerMode.None
            || (_currentSettings.StickerMode == OverlayStickerMode.MilkFrog && (_currentStickerStrip?.Frames.Count ?? 0) <= 1))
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
            return;
        }

        if (_currentSettings.StickerMode == OverlayStickerMode.MilkFrog)
        {
            var nextFrog = MilkFrogResolver.Resolve(displayedApm);
            var stageChanged = !_hasInitializedStickerState || nextFrog.Stage != _currentMilkFrogState.Stage;
            _currentMilkFrogState = nextFrog;
            _hasInitializedStickerState = true;

            if (!stageChanged)
            {
                return;
            }

            _currentStickerStrip = AnimatedMilkFrogRepository.GetStrip(nextFrog.Stage);
            _stickerPhaseMs = 0.0;
            _lastStickerFrameIndex = -1;
            AdvanceStickerFrame(deltaSeconds: 0.0, playbackSpeed: nextFrog.PlaybackSpeed);

            if (nextFrog.ShakeAmplitude <= 0.0)
            {
                StickerShakeTransform.X = 0.0;
                StickerShakeTransform.Y = 0.0;
            }

            if (animateTransition)
            {
                TriggerEmojiPopAnimation();
            }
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

    private void UpdateMilkFrogShake(double elapsedSeconds)
    {
        var amplitude = _currentMilkFrogState.ShakeAmplitude;
        if (amplitude <= 0.0)
        {
            if (StickerShakeTransform.X != 0.0 || StickerShakeTransform.Y != 0.0)
            {
                StickerShakeTransform.X = 0.0;
                StickerShakeTransform.Y = 0.0;
            }

            return;
        }

        var angle = elapsedSeconds * _currentMilkFrogState.ShakeFrequencyHz * Math.PI * 2.0;
        StickerShakeTransform.X = Math.Sin(angle) * amplitude;
        StickerShakeTransform.Y = Math.Cos(angle * 1.31) * (amplitude * 0.60);
    }

    private void UpdateApmNumberOverdriveShake(double effectiveApm, double elapsedSeconds)
    {
        var shake = ApmProgressBarResolver.ComputeOverdriveShake(effectiveApm, elapsedSeconds, intensityScale: 1.0);
        if (!shake.IsActive)
        {
            if (ApmNumberShakeTransform.X != 0.0 || ApmNumberShakeTransform.Y != 0.0)
            {
                ApmNumberShakeTransform.X = 0.0;
                ApmNumberShakeTransform.Y = 0.0;
            }

            return;
        }

        ApmNumberShakeTransform.X = shake.OffsetX;
        ApmNumberShakeTransform.Y = shake.OffsetY;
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
        SparklineOutline.Points = linePoints;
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
        UpdateCaretFollowLifecycle();
        UpdateEdgeAutoHideState(animate: true);

        if (!_refreshTimer.IsEnabled)
        {
            var nowUtc = DateTimeOffset.UtcNow;
            if (!_isHiddenForFullscreen
                && _caretFollowPhase != CaretFollowPhase.CompanionHidden
                && !_isEdgeCollapsed
                && _currentSettings.ChartMode != OverlayChartMode.None)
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
        if (_isHiddenForFullscreen
            || _caretFollowPhase == CaretFollowPhase.CompanionHidden
            || _isDragging
            || _isContextMenuOpen)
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

        if (_currentSettings.FollowTypingCaret && !_isSettingsPreviewActive && !_isHiddenForFullscreen)
        {
            _lastCaretCapsulePixelPosition = null;
            if (_caretFollowPhase == CaretFollowPhase.CompanionVisible)
            {
                _caretTracker?.RequestProbe();
            }
        }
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
            _companionFadeGeneration++;
            _isCompanionFading = false;
            StopSpringGlide();
            SyncFrostedGlassBackdrop();
            _caretTracker?.SetTrackingActive(false);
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

        if (_caretFollowPhase != CaretFollowPhase.CompanionHidden)
        {
            Visibility = Visibility.Visible;
            SyncFrostedGlassBackdrop();
            AssertTopMost();
        }

        if (_currentSettings.FollowTypingCaret
            && !_isSettingsPreviewActive
            && _caretFollowPhase == CaretFollowPhase.CompanionVisible)
        {
            _caretTracker?.RequestProbe();
        }

        UpdateEdgeAutoHideState(animate: false);
        UpdateRefreshTimerSchedule(displayedApm, _apmCalculator.RawApm);
    }

    private bool ResolveEffectiveClickThrough()
    {
        return _currentSettings.IsClickThroughLocked
            || (_currentSettings.FollowTypingCaret && !_isSettingsPreviewActive);
    }

    private void SyncCaretFollowModeState()
    {
        ApplyWindowClickThroughStyle(ResolveEffectiveClickThrough());

        if (_currentSettings.FollowTypingCaret)
        {
            _caretTracker?.SetPreferInputBoxBounds(_currentSettings.CompanionAnchor == CompanionAnchorMode.InputBoxEnd);
            if (_caretTracker is null)
            {
                _savedHomeWindowPoint = new WindowPoint(Left, Top);
                _caretLostSince = null;
                _lastCaretCapsulePixelPosition = null;
                if (_isEdgeCollapsed)
                {
                    TransitionToEdgeExpanded(animate: false);
                }

                _caretTracker = new CaretPositionTracker(OnCaretMeasuredFromBackground);
                _caretTracker.SetPreferInputBoxBounds(_currentSettings.CompanionAnchor == CompanionAnchorMode.InputBoxEnd);

                if (_isSettingsPreviewActive)
                {
                    ShowHomeForPreviewOrClassicMode();
                }
                else
                {
                    HideCompanionOverlay(animate: false);
                }
            }
        }
        else if (_caretTracker is not null || _caretFollowPhase != CaretFollowPhase.AtHome)
        {
            _caretTracker?.Dispose();
            _caretTracker = null;
            _caretLostSince = null;
            _lastCaretCapsulePixelPosition = null;
            ShowHomeForPreviewOrClassicMode();
            RefreshDockedEdge();
            _edgeAutoHide.ResetIdleTimer(_monotonicClock.Elapsed);
            UpdateEdgeAutoHideState(animate: false);
        }
    }

    private void ShowHomeForPreviewOrClassicMode()
    {
        _companionFadeGeneration++;
        _isCompanionFading = false;
        StopSpringGlide();
        _caretFollowPhase = CaretFollowPhase.AtHome;

        var homePoint = GetClampedHomeWindowPoint();
        Left = homePoint.Left;
        Top = homePoint.Top;
        _springAnimator.SnapTo(GetCurrentWindowPixelPosition());

        ClearEdgeAnimations();
        EdgeExpandHandle.Visibility = Visibility.Collapsed;
        EdgeExpandHandle.Opacity = 0.0;
        _isEdgeCollapsed = false;
        _collapsedVisualEdge = DockedScreenEdge.None;
        CapsuleSlideTransform.X = 0.0;
        CapsuleSlideTransform.Y = 0.0;
        CapsuleBorder.Opacity = 1.0;
        CapsuleBorder.Visibility = Visibility.Visible;
        CapsuleBorder.IsHitTestVisible = true;

        ApplyWindowClickThroughStyle(ResolveEffectiveClickThrough());
        if (!_isHiddenForFullscreen)
        {
            Visibility = Visibility.Visible;
            AssertTopMost();
        }

        SyncFrostedGlassBackdrop();
        UpdateRefreshTimerSchedule(Math.Max(0, _lastDisplayedApm), _apmCalculator.RawApm);
    }

    private void OnCaretMeasuredFromBackground(CaretProbeResult? probeResult)
    {
        Dispatcher.BeginInvoke(() => OnCaretMeasuredOnUiThread(probeResult), DispatcherPriority.Render);
    }

    private void OnCaretMeasuredOnUiThread(CaretProbeResult? probeResult)
    {
        if (!_isPositionInitialized
            || !_currentSettings.FollowTypingCaret
            || _isSettingsPreviewActive
            || _isHiddenForFullscreen
            || _isDragging
            || _isContextMenuOpen)
        {
            return;
        }

        var now = _monotonicClock.Elapsed;

        if (probeResult is null)
        {
            if (_caretFollowPhase == CaretFollowPhase.CompanionVisible)
            {
                _caretLostSince ??= now;
                UpdateCaretFollowLifecycle();
            }
            else if (_lastCaretActivityTime == TimeSpan.MinValue
                || (now - _lastCaretActivityTime) >= CompanionTypingTrackingWindow)
            {
                _caretTracker?.SetTrackingActive(false);
            }

            return;
        }

        var caretRect = probeResult.Value.CaretRect;
        var caretPx = new PixelRect(
            caretRect.Left,
            caretRect.Top,
            caretRect.Right,
            caretRect.Bottom);
        var (targetWorkAreaPx, targetScaleX, targetScaleY) = ResolveTargetMonitorMetrics(caretPx);
        var caretDip = new CaretDipRect(
            caretPx.Left / targetScaleX,
            caretPx.Top / targetScaleY,
            caretPx.Width / targetScaleX,
            caretPx.Height / targetScaleY);
        if (!caretDip.IsValid)
        {
            return;
        }

        var visual = MeasureVisualCapsule(forceLayout: false);
        var targetCapsulePx = _currentSettings.CompanionAnchor == CompanionAnchorMode.InputBoxEnd
            ? CaretFollowPositioner.ComputeTargetCapsulePixelPositionForInputBoxEnd(
                caretPx,
                probeResult.Value.FocusedInputBoxPx,
                visual.Width,
                visual.Height,
                targetWorkAreaPx,
                targetScaleX,
                targetScaleY,
                _lastCaretCapsulePixelPosition)
            : CaretFollowPositioner.ComputeTargetCapsulePixelPosition(
                caretPx,
                visual.Width,
                visual.Height,
                targetWorkAreaPx,
                targetScaleX,
                targetScaleY,
                _lastCaretCapsulePixelPosition);

        var imeAvoidRectPx = !probeResult.Value.ImeCandidateRectPx.IsEmpty
            ? probeResult.Value.ImeCandidateRectPx
            : probeResult.Value.IsNativeCjkImeActive
                ? CaretFollowPositioner.BuildUpwardImeClearanceRect(caretPx, targetWorkAreaPx, targetScaleX, targetScaleY)
                : default;
        if (!imeAvoidRectPx.IsEmpty)
        {
            targetCapsulePx = CaretFollowPositioner.AvoidImeCandidateRect(
                targetCapsulePx,
                caretPx,
                visual.Width,
                visual.Height,
                targetWorkAreaPx,
                imeAvoidRectPx,
                targetScaleX,
                targetScaleY,
                _lastCaretCapsulePixelPosition);
        }

        _caretLostSince = null;
        _lastCaretCapsulePixelPosition = targetCapsulePx;
        var targetWindowPx = new WindowPoint(
            Math.Round(targetCapsulePx.Left - visual.OffsetLeft * targetScaleX),
            Math.Round(targetCapsulePx.Top - visual.OffsetTop * targetScaleY));

        if (_caretFollowPhase != CaretFollowPhase.CompanionVisible)
        {
            if (_caretFollowPhase == CaretFollowPhase.AtHome)
            {
                _savedHomeWindowPoint = new WindowPoint(Left, Top);
            }

            _lastCaretActivityTime = now;
            _caretTracker?.SetTrackingActive(true);
            RevealCompanionAtPixelPosition(targetWindowPx, animate: true);
            return;
        }

        StartSpringGlideInPixels(targetWindowPx, WindowSpringAnimator.CaretGlideSmoothTime, targetScaleX);
    }

    private void UpdateCaretFollowLifecycle()
    {
        if (!_isPositionInitialized
            || _isHiddenForFullscreen
            || _caretFollowPhase != CaretFollowPhase.CompanionVisible)
        {
            return;
        }

        if (!_currentSettings.FollowTypingCaret || _isSettingsPreviewActive)
        {
            ShowHomeForPreviewOrClassicMode();
            return;
        }

        var now = _monotonicClock.Elapsed;
        var lostFocusLongEnough = _caretLostSince.HasValue && (now - _caretLostSince.Value) >= CaretFocusLostDebounce;
        var idleLongEnough = _lastCaretActivityTime != TimeSpan.MinValue
            && (now - _lastCaretActivityTime) >= CaretFollowIdleReturnDelay;

        if (lostFocusLongEnough || idleLongEnough)
        {
            HideCompanionOverlay(animate: true);
        }
    }

    private void RevealCompanionAtPixelPosition(WindowPoint targetWindowPx, bool animate)
    {
        var generation = ++_companionFadeGeneration;
        StopSpringGlide();
        _caretFollowPhase = CaretFollowPhase.CompanionVisible;
        ApplyWindowClickThroughStyle(ResolveEffectiveClickThrough());

        var elapsed = _monotonicClock.Elapsed;
        _lastFrameTickTime = elapsed;
        var displayedApm = _apmCalculator.Update(elapsed);
        var smoothApm = _apmCalculator.DisplayedApm;
        _lastDisplayedApm = displayedApm;
        ApmTextBlock.Text = displayedApm.ToString(CultureInfo.InvariantCulture);
        ApplyDynamicForeground(displayedApm);
        UpdateStickerForSettingsOrApm(displayedApm, smoothApm, animateTransition: false);
        if (_currentSettings.NumberMode is OverlayNumberMode.ProgressBar or OverlayNumberMode.NumberAndBar)
        {
            ApmProgressBar.UpdateState(Math.Max(displayedApm, smoothApm), deltaSeconds: 0.0);
        }

        if (_currentSettings.ShowApmNumber)
        {
            UpdateApmNumberOverdriveShake(Math.Max(displayedApm, smoothApm), elapsed.TotalSeconds);
        }
        else
        {
            ApmNumberShakeTransform.X = 0.0;
            ApmNumberShakeTransform.Y = 0.0;
        }

        if (_currentSettings.ChartMode != OverlayChartMode.None)
        {
            RenderPeakSparkline(DateTimeOffset.UtcNow);
        }

        ClearEdgeAnimations();
        EdgeExpandHandle.Visibility = Visibility.Collapsed;
        EdgeExpandHandle.Opacity = 0.0;
        _isEdgeCollapsed = false;
        _collapsedVisualEdge = DockedScreenEdge.None;
        CapsuleBorder.Visibility = Visibility.Visible;
        CapsuleBorder.IsHitTestVisible = true;

        ApplyAtomicWindowPixelPosition(targetWindowPx);
        _springAnimator.SnapTo(targetWindowPx);

        if (!animate)
        {
            _isCompanionFading = false;
            CapsuleSlideTransform.X = 0.0;
            CapsuleSlideTransform.Y = 0.0;
            CapsuleBorder.Opacity = 1.0;
            if (!_isHiddenForFullscreen)
            {
                Visibility = Visibility.Visible;
                ApplyAtomicWindowPixelPosition(targetWindowPx);
                AssertTopMost();
            }

            SyncFrostedGlassBackdrop();
            EnsureActiveRefreshTimerRunning();
            return;
        }

        _isCompanionFading = true;
        SyncFrostedGlassBackdrop();
        CapsuleSlideTransform.X = 0.0;
        CapsuleSlideTransform.Y = 5.0;
        CapsuleBorder.Opacity = 0.0;
        if (!_isHiddenForFullscreen)
        {
            Visibility = Visibility.Visible;
            ApplyAtomicWindowPixelPosition(targetWindowPx);
            AssertTopMost();
        }

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var fadeIn = new DoubleAnimation(1.0, CompanionFadeInDuration) { EasingFunction = ease };
        var liftIn = new DoubleAnimation(0.0, CompanionFadeInDuration) { EasingFunction = ease };
        fadeIn.Completed += (_, _) =>
        {
            if (generation != _companionFadeGeneration)
            {
                return;
            }

            _isCompanionFading = false;
            CapsuleBorder.BeginAnimation(OpacityProperty, null);
            CapsuleSlideTransform.BeginAnimation(TranslateTransform.YProperty, null);
            CapsuleBorder.Opacity = 1.0;
            CapsuleSlideTransform.Y = 0.0;
            SyncFrostedGlassBackdrop();
        };

        CapsuleBorder.BeginAnimation(OpacityProperty, fadeIn);
        CapsuleSlideTransform.BeginAnimation(TranslateTransform.YProperty, liftIn);
        EnsureActiveRefreshTimerRunning();
    }

    private void HideCompanionOverlay(bool animate)
    {
        var generation = ++_companionFadeGeneration;
        StopSpringGlide();
        _caretFollowPhase = CaretFollowPhase.CompanionHidden;
        _caretLostSince = null;
        _lastCaretCapsulePixelPosition = null;
        _caretTracker?.SetTrackingActive(false);
        ApplyWindowClickThroughStyle(ResolveEffectiveClickThrough());

        if (!animate || _isHiddenForFullscreen || Visibility != Visibility.Visible)
        {
            _isCompanionFading = false;
            ClearEdgeAnimations();
            CapsuleSlideTransform.X = 0.0;
            CapsuleSlideTransform.Y = 0.0;
            CapsuleBorder.Opacity = 0.0;
            SyncFrostedGlassBackdrop();
            Visibility = Visibility.Hidden;
            UpdateRefreshTimerSchedule(Math.Max(0, _lastDisplayedApm), _apmCalculator.RawApm);
            return;
        }

        _isCompanionFading = true;
        SyncFrostedGlassBackdrop();

        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fadeOut = new DoubleAnimation(0.0, CompanionFadeOutDuration) { EasingFunction = ease };
        var dropOut = new DoubleAnimation(4.0, CompanionFadeOutDuration) { EasingFunction = ease };
        fadeOut.Completed += (_, _) =>
        {
            if (generation != _companionFadeGeneration)
            {
                return;
            }

            _isCompanionFading = false;
            CapsuleBorder.BeginAnimation(OpacityProperty, null);
            CapsuleSlideTransform.BeginAnimation(TranslateTransform.YProperty, null);
            CapsuleBorder.Opacity = 0.0;
            CapsuleSlideTransform.Y = 0.0;
            Visibility = Visibility.Hidden;
            UpdateRefreshTimerSchedule(Math.Max(0, _lastDisplayedApm), _apmCalculator.RawApm);
        };

        CapsuleBorder.BeginAnimation(OpacityProperty, fadeOut);
        CapsuleSlideTransform.BeginAnimation(TranslateTransform.YProperty, dropOut);
    }

    private WindowPoint GetClampedHomeWindowPoint()
    {
        var visual = MeasureVisualCapsule();
        var primaryWorkArea = GetPrimaryWorkArea();
        var allWorkAreas = GetAllScreenWorkAreas(primaryWorkArea);
        var basePoint = _savedHomeWindowPoint ?? new WindowPoint(Left, Top);
        var desiredCapsule = new WindowPoint(basePoint.Left + visual.OffsetLeft, basePoint.Top + visual.OffsetTop);
        var clampedCapsule = WindowPositionClamper.Clamp(
            desiredCapsule,
            visual.Width,
            visual.Height,
            allWorkAreas,
            primaryWorkArea);
        return new WindowPoint(clampedCapsule.Left - visual.OffsetLeft, clampedCapsule.Top - visual.OffsetTop);
    }

    private void StartSpringGlideInPixels(
        WindowPoint targetWindowPixelPoint,
        double smoothTimeSeconds,
        double targetDpiScale,
        bool skipPortalDepart = false)
    {
        var currentPosition = GetCurrentWindowPixelPosition();
        if (_isPortalTransitionActive)
        {
            _portalFinalTarget = targetWindowPixelPoint;
            if (_portalPhase == 1)
            {
                _portalSegmentEnd = targetWindowPixelPoint;
            }
            else
            {
                var updatedPlan = WindowSpringAnimator.PlanTransition(currentPosition, targetWindowPixelPoint, targetDpiScale);
                _portalArriveStart = updatedPlan.UsePortal ? updatedPlan.ArriveStart : currentPosition;
            }

            return;
        }

        var portalPlan = WindowSpringAnimator.PlanTransition(currentPosition, targetWindowPixelPoint, targetDpiScale);
        if (portalPlan.UsePortal)
        {
            BeginPortalTransition(
                currentPosition,
                portalPlan.DepartTarget,
                portalPlan.ArriveStart,
                targetWindowPixelPoint,
                skipDepart: skipPortalDepart);
            return;
        }

        _springAnimator.AnimateTo(currentPosition, targetWindowPixelPoint, smoothTimeSeconds);
        if (!_springAnimator.IsRunning)
        {
            ApplyAtomicWindowPixelPosition(targetWindowPixelPoint);
            return;
        }

        EnsureSpringRenderingSubscribed();
    }

    private void BeginPortalTransition(
        WindowPoint startPosition,
        WindowPoint departTarget,
        WindowPoint arriveStart,
        WindowPoint finalTarget,
        bool skipDepart)
    {
        _springAnimator.SnapTo(startPosition);
        _isPortalTransitionActive = true;
        _portalPhaseStartTime = _monotonicClock.Elapsed;
        _portalArriveStart = arriveStart;
        _portalFinalTarget = finalTarget;

        CapsuleBorder.BeginAnimation(OpacityProperty, null);
        SyncFrostedGlassBackdrop();

        if (skipDepart)
        {
            _portalPhase = 1;
            _portalSegmentStart = arriveStart;
            _portalSegmentEnd = finalTarget;
            CapsuleBorder.Opacity = 0.0;
            ApplyAtomicWindowPixelPosition(arriveStart);
        }
        else
        {
            _portalPhase = 0;
            _portalSegmentStart = startPosition;
            _portalSegmentEnd = departTarget;
        }

        EnsureSpringRenderingSubscribed();
    }

    private void EnsureSpringRenderingSubscribed()
    {
        if (!_isSpringSubscribed)
        {
            _lastSpringRenderTime = _monotonicClock.Elapsed;
            CompositionTarget.Rendering += OnSpringCompositionRendering;
            _isSpringSubscribed = true;
        }
    }

    private void StopSpringGlide()
    {
        if (_isSpringSubscribed)
        {
            CompositionTarget.Rendering -= OnSpringCompositionRendering;
            _isSpringSubscribed = false;
        }

        if (_isPortalTransitionActive)
        {
            _isPortalTransitionActive = false;
            CapsuleBorder.Opacity = _isEdgeCollapsed ? 0.0 : 1.0;
            SyncFrostedGlassBackdrop();
        }

        _springAnimator.SnapTo(GetCurrentWindowPixelPosition());
    }

    private void OnSpringCompositionRendering(object? sender, EventArgs args)
    {
        if (_isHiddenForFullscreen || _isDragging)
        {
            StopSpringGlide();
            return;
        }

        if (_isPortalTransitionActive)
        {
            StepPortalTransition(_monotonicClock.Elapsed);
            return;
        }

        if (!_springAnimator.IsRunning)
        {
            StopSpringGlide();
            return;
        }

        var now = _monotonicClock.Elapsed;
        var deltaSeconds = (now - _lastSpringRenderTime).TotalSeconds;
        if (deltaSeconds < 0.001)
        {
            return;
        }

        _lastSpringRenderTime = now;
        var nextPosition = _springAnimator.Step(deltaSeconds);
        var settled = !_springAnimator.IsRunning;
        ApplyAtomicWindowPixelPosition(nextPosition);

        if (settled)
        {
            if (_isSpringSubscribed)
            {
                CompositionTarget.Rendering -= OnSpringCompositionRendering;
                _isSpringSubscribed = false;
            }
        }
    }

    private void StepPortalTransition(TimeSpan now)
    {
        if (_portalPhase == 0)
        {
            var rawT = Math.Clamp((now - _portalPhaseStartTime).TotalMilliseconds / PortalDepartDuration.TotalMilliseconds, 0.0, 1.0);
            var easedT = rawT * rawT * rawT;
            var pos = new WindowPoint(
                _portalSegmentStart.Left + (_portalSegmentEnd.Left - _portalSegmentStart.Left) * easedT,
                _portalSegmentStart.Top + (_portalSegmentEnd.Top - _portalSegmentStart.Top) * easedT);
            ApplyAtomicWindowPixelPosition(pos);
            CapsuleBorder.Opacity = Math.Clamp(1.0 - rawT, 0.0, 1.0);

            if (rawT >= 1.0)
            {
                _portalPhase = 1;
                _portalPhaseStartTime = now;
                _portalSegmentStart = _portalArriveStart;
                _portalSegmentEnd = _portalFinalTarget;
                ApplyAtomicWindowPixelPosition(_portalSegmentStart);
            }

            return;
        }

        var arriveRawT = Math.Clamp((now - _portalPhaseStartTime).TotalMilliseconds / PortalArriveDuration.TotalMilliseconds, 0.0, 1.0);
        var inv = 1.0 - arriveRawT;
        var arriveEasedT = 1.0 - inv * inv * inv;
        var arrivePos = new WindowPoint(
            _portalSegmentStart.Left + (_portalSegmentEnd.Left - _portalSegmentStart.Left) * arriveEasedT,
            _portalSegmentStart.Top + (_portalSegmentEnd.Top - _portalSegmentStart.Top) * arriveEasedT);
        var completed = arriveRawT >= 1.0;
        ApplyAtomicWindowPixelPosition(completed ? _portalFinalTarget : arrivePos);
        CapsuleBorder.Opacity = Math.Clamp(arriveEasedT, 0.0, 1.0);

        if (completed)
        {
            _isPortalTransitionActive = false;
            CapsuleBorder.Opacity = 1.0;
            _springAnimator.SnapTo(_portalFinalTarget);
            if (_isSpringSubscribed)
            {
                CompositionTarget.Rendering -= OnSpringCompositionRendering;
                _isSpringSubscribed = false;
            }

            SyncFrostedGlassBackdrop();
        }
    }

    private WindowPoint GetCurrentWindowPixelPosition()
    {
        if (_windowHandle != IntPtr.Zero && NativeMethods.GetWindowRect(_windowHandle, out var nativeRect))
        {
            return new WindowPoint(nativeRect.Left, nativeRect.Top);
        }

        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget is not null)
        {
            var devicePoint = source.CompositionTarget.TransformToDevice.Transform(new System.Windows.Point(Left, Top));
            return new WindowPoint(devicePoint.X, devicePoint.Y);
        }

        return new WindowPoint(Left, Top);
    }

    private void ApplyAtomicWindowPixelPosition(WindowPoint pixelPoint)
    {
        if (_windowHandle != IntPtr.Zero)
        {
            NativeMethods.SetWindowPos(
                _windowHandle,
                IntPtr.Zero,
                (int)Math.Round(pixelPoint.Left),
                (int)Math.Round(pixelPoint.Top),
                0,
                0,
                NativeMethods.SwpNoSize | NativeMethods.SwpNoZOrder | NativeMethods.SwpNoActivate);
            return;
        }

        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget is not null)
        {
            var dipPoint = source.CompositionTarget.TransformFromDevice.Transform(
                new System.Windows.Point(pixelPoint.Left, pixelPoint.Top));
            Left = dipPoint.X;
            Top = dipPoint.Y;
        }
    }

    private (PixelRect WorkAreaPx, double ScaleX, double ScaleY) ResolveTargetMonitorMetrics(PixelRect caretPx)
    {
        var anchor = new NativeMethods.NativePoint
        {
            X = caretPx.Left + caretPx.Width / 2,
            Y = caretPx.Top + caretPx.Height / 2
        };
        var monitorHandle = NativeMethods.MonitorFromPoint(anchor, NativeMethods.MonitorDefaultToNearest);

        var workAreaPx = default(PixelRect);
        if (monitorHandle != IntPtr.Zero)
        {
            var monitorInfo = new NativeMethods.MonitorInfo
            {
                Size = Marshal.SizeOf<NativeMethods.MonitorInfo>()
            };
            if (NativeMethods.GetMonitorInfo(monitorHandle, ref monitorInfo))
            {
                workAreaPx = new PixelRect(
                    monitorInfo.WorkArea.Left,
                    monitorInfo.WorkArea.Top,
                    monitorInfo.WorkArea.Right,
                    monitorInfo.WorkArea.Bottom);
            }
        }

        var dpi = VisualTreeHelper.GetDpi(this);
        var scaleX = dpi.DpiScaleX > 0.0 ? dpi.DpiScaleX : 1.0;
        var scaleY = dpi.DpiScaleY > 0.0 ? dpi.DpiScaleY : 1.0;

        if (monitorHandle != IntPtr.Zero
            && NativeMethods.GetDpiForMonitor(monitorHandle, NativeMethods.MdtEffectiveDpi, out var dpiX, out var dpiY) == 0
            && dpiX >= 48
            && dpiY >= 48)
        {
            scaleX = dpiX / 96.0;
            scaleY = dpiY / 96.0;
        }

        if (workAreaPx.IsEmpty)
        {
            var primaryArea = SystemParameters.WorkArea;
            workAreaPx = new PixelRect(
                (int)Math.Round(primaryArea.Left * scaleX),
                (int)Math.Round(primaryArea.Top * scaleY),
                (int)Math.Round(primaryArea.Right * scaleX),
                (int)Math.Round(primaryArea.Bottom * scaleY));
        }

        return (workAreaPx, scaleX, scaleY);
    }

    public void PreviewEdgeCollapsedState(DockedScreenEdge edge)
    {
        if (edge == DockedScreenEdge.None)
        {
            TransitionToEdgeExpanded(animate: false);
            return;
        }

        _currentDockedEdge = edge;
        TransitionToEdgeCollapsed(edge, animate: false);
    }

    private static Geometry CreateFrozenGeometry(string pathData)
    {
        var geometry = Geometry.Parse(pathData);
        if (geometry.CanFreeze)
        {
            geometry.Freeze();
        }

        return geometry;
    }

    private void ApplyEdgeHandleThemeStyling(
        (byte Red, byte Green, byte Blue) backgroundRgb,
        byte backgroundAlpha,
        (byte Red, byte Green, byte Blue) borderRgb,
        byte borderAlpha)
    {
        var isTransparentSurface = _currentSettings.BackgroundOpacity < 0.25;
        var handleBgRgb = isTransparentSurface ? ((byte)20, (byte)22, (byte)27) : backgroundRgb;
        var handleBgAlpha = isTransparentSurface
            ? (byte)168
            : (byte)Math.Max((int)backgroundAlpha, 165);
        var handleBgBrush = new SolidColorBrush(
            System.Windows.Media.Color.FromArgb(handleBgAlpha, handleBgRgb.Item1, handleBgRgb.Item2, handleBgRgb.Item3));
        handleBgBrush.Freeze();
        EdgeExpandHandle.Background = handleBgBrush;

        var handleBorderAlpha = isTransparentSurface
            ? (byte)86
            : (byte)Math.Max((int)borderAlpha, 76);
        var normalBorder = new SolidColorBrush(
            System.Windows.Media.Color.FromArgb(handleBorderAlpha, borderRgb.Red, borderRgb.Green, borderRgb.Blue));
        normalBorder.Freeze();
        _edgeHandleNormalBorderBrush = normalBorder;

        var hoverAccent = string.Equals(_currentTheme.Id, ThemeCatalog.FrostedLightId, StringComparison.OrdinalIgnoreCase)
            ? System.Windows.Media.Color.FromArgb(190, 15, 118, 110)
            : System.Windows.Media.Color.FromArgb(215, 34, 245, 200);
        var hoverBorder = new SolidColorBrush(hoverAccent);
        hoverBorder.Freeze();
        _edgeHandleHoverBorderBrush = hoverBorder;

        EdgeExpandHandle.BorderBrush = _isEdgeHandleHovered ? _edgeHandleHoverBorderBrush : _edgeHandleNormalBorderBrush;

        var chevronRgb = AppSettings.ParseRgbHexOrFallback(_currentTheme.ForegroundHex, (248, 250, 252));
        var chevronBrush = new SolidColorBrush(
            System.Windows.Media.Color.FromRgb(chevronRgb.Red, chevronRgb.Green, chevronRgb.Blue));
        chevronBrush.Freeze();
        EdgeHandleChevronPath.Stroke = chevronBrush;
    }

    private void RefreshDockedEdge()
    {
        var visual = MeasureVisualCapsule();
        var primaryWorkArea = GetPrimaryWorkArea();
        var allWorkAreas = GetAllScreenWorkAreas(primaryWorkArea);
        var capsulePos = new WindowPoint(Left + visual.OffsetLeft, Top + visual.OffsetTop);
        var owningScreen = EdgeAutoHideController.FindOwningWorkArea(
            capsulePos,
            visual.Width,
            visual.Height,
            allWorkAreas,
            primaryWorkArea);
        _currentDockedEdge = EdgeAutoHideController.DetectDockedEdge(
            capsulePos,
            visual.Width,
            visual.Height,
            owningScreen);
    }

    private void AnchorDockedEdgeAndClamp(bool persistIfMoved)
    {
        var visual = MeasureVisualCapsule();
        var primaryWorkArea = GetPrimaryWorkArea();
        var allWorkAreas = GetAllScreenWorkAreas(primaryWorkArea);
        var currentCapsule = new WindowPoint(Left + visual.OffsetLeft, Top + visual.OffsetTop);
        var owningScreen = EdgeAutoHideController.FindOwningWorkArea(
            currentCapsule,
            visual.Width,
            visual.Height,
            allWorkAreas,
            primaryWorkArea);

        var desiredLeft = currentCapsule.Left;
        var desiredTop = currentCapsule.Top;
        switch (_currentDockedEdge)
        {
            case DockedScreenEdge.Left:
                desiredLeft = owningScreen.Left;
                break;
            case DockedScreenEdge.Right:
                desiredLeft = owningScreen.Right - visual.Width;
                break;
            case DockedScreenEdge.Top:
                desiredTop = owningScreen.Top;
                break;
            case DockedScreenEdge.Bottom:
                desiredTop = owningScreen.Bottom - visual.Height;
                break;
        }

        var clampedCapsule = WindowPositionClamper.Clamp(
            new WindowPoint(desiredLeft, desiredTop),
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

        RefreshDockedEdge();
    }

    private void UpdateEdgeAutoHideState(bool animate)
    {
        if (!_isPositionInitialized)
        {
            return;
        }

        var effectiveAnimate = animate && !_isHiddenForFullscreen;
        var shouldCollapse = _edgeAutoHide.Evaluate(new EdgeAutoHideInputs(
            IsFeatureEnabled: _currentSettings.AutoHideAtScreenEdge && !_currentSettings.FollowTypingCaret && !_isSettingsPreviewActive,
            DockedEdge: _currentDockedEdge,
            IsDragging: _isDragging,
            IsContextMenuOpen: _isContextMenuOpen,
            IsFullscreenHidden: _isHiddenForFullscreen,
            Now: _monotonicClock.Elapsed));

        if (shouldCollapse)
        {
            if (!_isEdgeCollapsed || _collapsedVisualEdge != _currentDockedEdge)
            {
                TransitionToEdgeCollapsed(_currentDockedEdge, effectiveAnimate);
            }
        }
        else if (_isEdgeCollapsed)
        {
            TransitionToEdgeExpanded(effectiveAnimate);
        }
    }

    private void ConfigureEdgeHandleForEdge(DockedScreenEdge edge)
    {
        var visual = MeasureVisualCapsule();
        var capsuleWidth = Math.Max(40.0, visual.Width);
        var capsuleHeight = Math.Max(26.0, visual.Height);
        var sideWidth = _currentSizeMetrics.Preset switch
        {
            OverlaySizePreset.Small => 17.0,
            OverlaySizePreset.Large => 21.0,
            _ => 19.0
        };

        switch (edge)
        {
            case DockedScreenEdge.Left:
                EdgeExpandHandle.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
                EdgeExpandHandle.VerticalAlignment = VerticalAlignment.Center;
                EdgeExpandHandle.RenderTransformOrigin = new System.Windows.Point(0.0, 0.5);
                EdgeExpandHandle.Width = sideWidth;
                EdgeExpandHandle.Height = Math.Clamp(Math.Floor(capsuleHeight - 2.0), 24.0, 42.0);
                EdgeExpandHandle.CornerRadius = new CornerRadius(0, 8, 8, 0);
                EdgeExpandHandle.BorderThickness = new Thickness(0, 1, 1, 1);
                EdgeHandleChevronPath.Data = ChevronRightGeometry;
                EdgeHandleChevronPath.Width = 7.0;
                EdgeHandleChevronPath.Height = 11.0;
                break;

            case DockedScreenEdge.Top:
                EdgeExpandHandle.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
                EdgeExpandHandle.VerticalAlignment = VerticalAlignment.Top;
                EdgeExpandHandle.RenderTransformOrigin = new System.Windows.Point(0.5, 0.0);
                EdgeExpandHandle.Width = Math.Clamp(Math.Floor(capsuleWidth * 0.44), 38.0, 56.0);
                EdgeExpandHandle.Height = Math.Min(18.0, Math.Max(14.0, Math.Floor(capsuleHeight - 4.0)));
                EdgeExpandHandle.CornerRadius = new CornerRadius(0, 0, 8, 8);
                EdgeExpandHandle.BorderThickness = new Thickness(1, 0, 1, 1);
                EdgeHandleChevronPath.Data = ChevronDownGeometry;
                EdgeHandleChevronPath.Width = 11.0;
                EdgeHandleChevronPath.Height = 7.0;
                break;

            case DockedScreenEdge.Bottom:
                EdgeExpandHandle.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
                EdgeExpandHandle.VerticalAlignment = VerticalAlignment.Bottom;
                EdgeExpandHandle.RenderTransformOrigin = new System.Windows.Point(0.5, 1.0);
                EdgeExpandHandle.Width = Math.Clamp(Math.Floor(capsuleWidth * 0.44), 38.0, 56.0);
                EdgeExpandHandle.Height = Math.Min(18.0, Math.Max(14.0, Math.Floor(capsuleHeight - 4.0)));
                EdgeExpandHandle.CornerRadius = new CornerRadius(8, 8, 0, 0);
                EdgeExpandHandle.BorderThickness = new Thickness(1, 1, 1, 0);
                EdgeHandleChevronPath.Data = ChevronUpGeometry;
                EdgeHandleChevronPath.Width = 11.0;
                EdgeHandleChevronPath.Height = 7.0;
                break;

            default:
                EdgeExpandHandle.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
                EdgeExpandHandle.VerticalAlignment = VerticalAlignment.Center;
                EdgeExpandHandle.RenderTransformOrigin = new System.Windows.Point(1.0, 0.5);
                EdgeExpandHandle.Width = sideWidth;
                EdgeExpandHandle.Height = Math.Clamp(Math.Floor(capsuleHeight - 2.0), 24.0, 42.0);
                EdgeExpandHandle.CornerRadius = new CornerRadius(8, 0, 0, 8);
                EdgeExpandHandle.BorderThickness = new Thickness(1, 1, 0, 1);
                EdgeHandleChevronPath.Data = ChevronLeftGeometry;
                EdgeHandleChevronPath.Width = 7.0;
                EdgeHandleChevronPath.Height = 11.0;
                break;
        }
    }

    private (double CapsuleX, double CapsuleY, double HandleX, double HandleY) GetOffEdgeOffsets(DockedScreenEdge edge)
    {
        var visual = MeasureVisualCapsule();
        var capsuleX = Math.Max(visual.Width, 64.0) + 6.0;
        var capsuleY = Math.Max(visual.Height, 30.0) + 6.0;
        var handleX = Math.Max(EdgeExpandHandle.Width, 18.0) + 4.0;
        var handleY = Math.Max(EdgeExpandHandle.Height, 16.0) + 4.0;

        return edge switch
        {
            DockedScreenEdge.Left => (-capsuleX, 0.0, -handleX, 0.0),
            DockedScreenEdge.Right => (capsuleX, 0.0, handleX, 0.0),
            DockedScreenEdge.Top => (0.0, -capsuleY, 0.0, -handleY),
            DockedScreenEdge.Bottom => (0.0, capsuleY, 0.0, handleY),
            _ => (0.0, 0.0, 0.0, 0.0)
        };
    }

    private void SnapCapsuleToHiddenEdgeOffset(DockedScreenEdge edge)
    {
        var offsets = GetOffEdgeOffsets(edge);
        CapsuleSlideTransform.BeginAnimation(TranslateTransform.XProperty, null);
        CapsuleSlideTransform.BeginAnimation(TranslateTransform.YProperty, null);
        CapsuleSlideTransform.X = offsets.CapsuleX;
        CapsuleSlideTransform.Y = offsets.CapsuleY;
    }

    private void TransitionToEdgeCollapsed(DockedScreenEdge edge, bool animate)
    {
        if (edge == DockedScreenEdge.None)
        {
            return;
        }

        var generation = ++_edgeAnimationGeneration;
        _isEdgeCollapsed = true;
        _collapsedVisualEdge = edge;
        SyncFrostedGlassBackdrop();
        ConfigureEdgeHandleForEdge(edge);
        ResetEdgeHandleHoverVisual(animate: false);

        var offsets = GetOffEdgeOffsets(edge);
        CapsuleBorder.IsHitTestVisible = false;

        if (!animate)
        {
            ClearEdgeAnimations();
            CapsuleSlideTransform.X = offsets.CapsuleX;
            CapsuleSlideTransform.Y = offsets.CapsuleY;
            CapsuleBorder.Opacity = 0.0;
            CapsuleBorder.Visibility = Visibility.Hidden;

            EdgeHandleSlideTransform.X = 0.0;
            EdgeHandleSlideTransform.Y = 0.0;
            EdgeExpandHandle.Opacity = 1.0;
            EdgeExpandHandle.Visibility = Visibility.Visible;
            EdgeExpandHandle.IsHitTestVisible = true;
            UpdateRefreshTimerSchedule(Math.Max(0, _lastDisplayedApm), _apmCalculator.RawApm);
            return;
        }

        if (EdgeExpandHandle.Visibility != Visibility.Visible)
        {
            EdgeHandleSlideTransform.BeginAnimation(TranslateTransform.XProperty, null);
            EdgeHandleSlideTransform.BeginAnimation(TranslateTransform.YProperty, null);
            EdgeExpandHandle.BeginAnimation(OpacityProperty, null);
            EdgeHandleSlideTransform.X = offsets.HandleX;
            EdgeHandleSlideTransform.Y = offsets.HandleY;
            EdgeExpandHandle.Opacity = 0.0;
            EdgeExpandHandle.Visibility = Visibility.Visible;
        }

        EdgeExpandHandle.IsHitTestVisible = true;

        var slideEase = new CubicEase { EasingMode = EasingMode.EaseInOut };
        var fadeEase = new CubicEase { EasingMode = EasingMode.EaseIn };

        var capsuleSlideX = new DoubleAnimation(offsets.CapsuleX, CollapseSlideDuration) { EasingFunction = slideEase };
        var capsuleSlideY = new DoubleAnimation(offsets.CapsuleY, CollapseSlideDuration) { EasingFunction = slideEase };
        var capsuleFade = new DoubleAnimation(0.0, CollapseFadeDuration) { EasingFunction = fadeEase };

        capsuleSlideX.Completed += (_, _) =>
        {
            if (generation != _edgeAnimationGeneration)
            {
                return;
            }

            CapsuleSlideTransform.BeginAnimation(TranslateTransform.XProperty, null);
            CapsuleSlideTransform.BeginAnimation(TranslateTransform.YProperty, null);
            CapsuleBorder.BeginAnimation(OpacityProperty, null);
            CapsuleSlideTransform.X = offsets.CapsuleX;
            CapsuleSlideTransform.Y = offsets.CapsuleY;
            CapsuleBorder.Opacity = 0.0;
            CapsuleBorder.Visibility = Visibility.Hidden;
            UpdateRefreshTimerSchedule(Math.Max(0, _lastDisplayedApm), _apmCalculator.RawApm);
        };

        CapsuleSlideTransform.BeginAnimation(TranslateTransform.XProperty, capsuleSlideX);
        CapsuleSlideTransform.BeginAnimation(TranslateTransform.YProperty, capsuleSlideY);
        CapsuleBorder.BeginAnimation(OpacityProperty, capsuleFade);

        var handleEase = new CubicEase { EasingMode = EasingMode.EaseOut };
        var handleSlideX = new DoubleAnimation(0.0, HandleRevealDuration)
        {
            BeginTime = HandleRevealDelay,
            EasingFunction = handleEase
        };
        var handleSlideY = new DoubleAnimation(0.0, HandleRevealDuration)
        {
            BeginTime = HandleRevealDelay,
            EasingFunction = handleEase
        };
        var handleFade = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(180))
        {
            BeginTime = HandleRevealDelay,
            EasingFunction = handleEase
        };

        handleSlideX.Completed += (_, _) =>
        {
            if (generation != _edgeAnimationGeneration)
            {
                return;
            }

            EdgeHandleSlideTransform.BeginAnimation(TranslateTransform.XProperty, null);
            EdgeHandleSlideTransform.BeginAnimation(TranslateTransform.YProperty, null);
            EdgeExpandHandle.BeginAnimation(OpacityProperty, null);
            EdgeHandleSlideTransform.X = 0.0;
            EdgeHandleSlideTransform.Y = 0.0;
            EdgeExpandHandle.Opacity = 1.0;
        };

        EdgeHandleSlideTransform.BeginAnimation(TranslateTransform.XProperty, handleSlideX);
        EdgeHandleSlideTransform.BeginAnimation(TranslateTransform.YProperty, handleSlideY);
        EdgeExpandHandle.BeginAnimation(OpacityProperty, handleFade);
    }

    private void TransitionToEdgeExpanded(bool animate)
    {
        var generation = ++_edgeAnimationGeneration;
        var previousEdge = _collapsedVisualEdge != DockedScreenEdge.None
            ? _collapsedVisualEdge
            : _currentDockedEdge;
        var wasHidden = CapsuleBorder.Visibility != Visibility.Visible;

        _isEdgeCollapsed = false;
        _collapsedVisualEdge = DockedScreenEdge.None;
        EdgeExpandHandle.IsHitTestVisible = false;
        ResetEdgeHandleHoverVisual(animate: false);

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

        CapsuleBorder.Visibility = Visibility.Visible;
        CapsuleBorder.IsHitTestVisible = true;
        UpdateRefreshTimerSchedule(displayedApm, _apmCalculator.RawApm);

        if (!animate || previousEdge == DockedScreenEdge.None)
        {
            ClearEdgeAnimations();
            CapsuleSlideTransform.X = 0.0;
            CapsuleSlideTransform.Y = 0.0;
            CapsuleBorder.Opacity = 1.0;

            EdgeHandleSlideTransform.X = 0.0;
            EdgeHandleSlideTransform.Y = 0.0;
            EdgeExpandHandle.Opacity = 0.0;
            EdgeExpandHandle.Visibility = Visibility.Collapsed;
            SyncFrostedGlassBackdrop();
            return;
        }

        var offsets = GetOffEdgeOffsets(previousEdge);
        if (wasHidden)
        {
            CapsuleSlideTransform.BeginAnimation(TranslateTransform.XProperty, null);
            CapsuleSlideTransform.BeginAnimation(TranslateTransform.YProperty, null);
            CapsuleBorder.BeginAnimation(OpacityProperty, null);
            CapsuleSlideTransform.X = offsets.CapsuleX;
            CapsuleSlideTransform.Y = offsets.CapsuleY;
            CapsuleBorder.Opacity = 0.0;
        }

        var expandEase = new CubicEase { EasingMode = EasingMode.EaseOut };
        var capsuleSlideX = new DoubleAnimation(0.0, ExpandSlideDuration) { EasingFunction = expandEase };
        var capsuleSlideY = new DoubleAnimation(0.0, ExpandSlideDuration) { EasingFunction = expandEase };
        var capsuleFade = new DoubleAnimation(1.0, ExpandFadeDuration) { EasingFunction = expandEase };

        capsuleSlideX.Completed += (_, _) =>
        {
            if (generation != _edgeAnimationGeneration)
            {
                return;
            }

            CapsuleSlideTransform.BeginAnimation(TranslateTransform.XProperty, null);
            CapsuleSlideTransform.BeginAnimation(TranslateTransform.YProperty, null);
            CapsuleBorder.BeginAnimation(OpacityProperty, null);
            CapsuleSlideTransform.X = 0.0;
            CapsuleSlideTransform.Y = 0.0;
            CapsuleBorder.Opacity = 1.0;
            SyncFrostedGlassBackdrop();
        };

        CapsuleSlideTransform.BeginAnimation(TranslateTransform.XProperty, capsuleSlideX);
        CapsuleSlideTransform.BeginAnimation(TranslateTransform.YProperty, capsuleSlideY);
        CapsuleBorder.BeginAnimation(OpacityProperty, capsuleFade);

        if (EdgeExpandHandle.Visibility == Visibility.Visible)
        {
            var hideEase = new CubicEase { EasingMode = EasingMode.EaseIn };
            var handleSlideX = new DoubleAnimation(offsets.HandleX, HandleHideDuration) { EasingFunction = hideEase };
            var handleSlideY = new DoubleAnimation(offsets.HandleY, HandleHideDuration) { EasingFunction = hideEase };
            var handleFade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(120)) { EasingFunction = hideEase };

            handleSlideX.Completed += (_, _) =>
            {
                if (generation != _edgeAnimationGeneration)
                {
                    return;
                }

                EdgeHandleSlideTransform.BeginAnimation(TranslateTransform.XProperty, null);
                EdgeHandleSlideTransform.BeginAnimation(TranslateTransform.YProperty, null);
                EdgeExpandHandle.BeginAnimation(OpacityProperty, null);
                EdgeHandleSlideTransform.X = 0.0;
                EdgeHandleSlideTransform.Y = 0.0;
                EdgeExpandHandle.Opacity = 0.0;
                EdgeExpandHandle.Visibility = Visibility.Collapsed;
            };

            EdgeHandleSlideTransform.BeginAnimation(TranslateTransform.XProperty, handleSlideX);
            EdgeHandleSlideTransform.BeginAnimation(TranslateTransform.YProperty, handleSlideY);
            EdgeExpandHandle.BeginAnimation(OpacityProperty, handleFade);
        }
    }

    private void ClearEdgeAnimations()
    {
        CapsuleSlideTransform.BeginAnimation(TranslateTransform.XProperty, null);
        CapsuleSlideTransform.BeginAnimation(TranslateTransform.YProperty, null);
        CapsuleBorder.BeginAnimation(OpacityProperty, null);
        EdgeHandleSlideTransform.BeginAnimation(TranslateTransform.XProperty, null);
        EdgeHandleSlideTransform.BeginAnimation(TranslateTransform.YProperty, null);
        EdgeExpandHandle.BeginAnimation(OpacityProperty, null);
    }

    private void ResetEdgeHandleHoverVisual(bool animate)
    {
        _isEdgeHandleHovered = false;
        EdgeExpandHandle.BorderBrush = _edgeHandleNormalBorderBrush;
        EdgeHandleChevronPath.Opacity = 0.88;

        if (!animate)
        {
            EdgeHandleHoverScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            EdgeHandleHoverScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            EdgeHandleHoverScaleTransform.ScaleX = 1.0;
            EdgeHandleHoverScaleTransform.ScaleY = 1.0;
            return;
        }

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        EdgeHandleHoverScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, HoverNudgeDuration) { EasingFunction = ease });
        EdgeHandleHoverScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, HoverNudgeDuration) { EasingFunction = ease });
    }

    private void EdgeExpandHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs args)
    {
        args.Handled = true;
    }

    private void EdgeExpandHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs args)
    {
        if (_currentSettings.IsClickThroughLocked || args.ChangedButton != MouseButton.Left)
        {
            return;
        }

        _edgeAutoHide.TriggerManualPeek(_monotonicClock.Elapsed);
        TransitionToEdgeExpanded(animate: true);
        args.Handled = true;
    }

    private void EdgeExpandHandle_MouseRightButtonUp(object sender, MouseButtonEventArgs args)
    {
        if (_currentSettings.IsClickThroughLocked)
        {
            return;
        }

        OverlayContextMenu.PlacementTarget = EdgeExpandHandle;
        OverlayContextMenu.IsOpen = true;
        args.Handled = true;
    }

    private void EdgeExpandHandle_MouseEnter(object sender, System.Windows.Input.MouseEventArgs args)
    {
        if (!_isEdgeCollapsed)
        {
            return;
        }

        _isEdgeHandleHovered = true;
        EdgeExpandHandle.BorderBrush = _edgeHandleHoverBorderBrush;
        EdgeHandleChevronPath.Opacity = 1.0;

        var (targetScaleX, targetScaleY) = _collapsedVisualEdge switch
        {
            DockedScreenEdge.Right or DockedScreenEdge.Left => (1.16, 1.0),
            DockedScreenEdge.Top or DockedScreenEdge.Bottom => (1.0, 1.18),
            _ => (1.0, 1.0)
        };

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        EdgeHandleHoverScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(targetScaleX, HoverNudgeDuration) { EasingFunction = ease });
        EdgeHandleHoverScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(targetScaleY, HoverNudgeDuration) { EasingFunction = ease });
    }

    private void EdgeExpandHandle_MouseLeave(object sender, System.Windows.Input.MouseEventArgs args)
    {
        ResetEdgeHandleHoverVisual(animate: true);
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
            var defaultCapsule = _currentSettings.FollowTypingCaret && _currentSettings.AutoHideAtScreenEdge
                ? WindowPositionClamper.GetDefaultDockedHomePosition(primaryWorkArea, visual.Width, visual.Height)
                : WindowPositionClamper.GetDefaultPosition(primaryWorkArea, visual.Width, visual.Height);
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

    private (double OffsetLeft, double OffsetTop, double Width, double Height) MeasureVisualCapsule(bool forceLayout = true)
    {
        if (forceLayout || CapsuleBorder.ActualWidth <= 1.0 || CapsuleBorder.ActualHeight <= 1.0)
        {
            UpdateLayout();
        }

        var capsuleWidth = CapsuleBorder.ActualWidth > 1.0 ? CapsuleBorder.ActualWidth : _currentSizeMetrics.MinWidth;
        var capsuleHeight = CapsuleBorder.ActualHeight > 1.0 ? CapsuleBorder.ActualHeight : 34.0;

        double offsetLeft = 4.0;
        double offsetTop = 4.0;
        if (OverlayClipHost.IsLoaded && ActualWidth > 1.0 && ActualHeight > 1.0)
        {
            var origin = OverlayClipHost.TranslatePoint(new System.Windows.Point(0, 0), this);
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
        if (_cachedScreenWorkAreas is not null)
        {
            return _cachedScreenWorkAreas;
        }

        var screens = System.Windows.Forms.Screen.AllScreens;
        if (screens.Length <= 1)
        {
            _cachedScreenWorkAreas = [primaryWorkArea];
            return _cachedScreenWorkAreas;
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

        _cachedScreenWorkAreas = result;
        return result;
    }

    private void CapsuleBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs args)
    {
        if (_currentSettings.IsClickThroughLocked || args.ChangedButton != MouseButton.Left)
        {
            return;
        }

        _isDragging = true;
        _edgeAutoHide.ResetIdleTimer(_monotonicClock.Elapsed);
        if (_isEdgeCollapsed)
        {
            TransitionToEdgeExpanded(animate: true);
        }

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
        RefreshDockedEdge();
        _edgeAutoHide.ResetIdleTimer(_monotonicClock.Elapsed);
        UpdateEdgeAutoHideState(animate: true);
        _savedHomeWindowPoint = new WindowPoint(Left, Top);
        PositionCommitted?.Invoke(this, new WindowPoint(Left, Top));
    }

    private void OverlayContextMenu_Opened(object sender, RoutedEventArgs args)
    {
        _isContextMenuOpen = true;
        _edgeAutoHide.ResetIdleTimer(_monotonicClock.Elapsed);
    }

    private void OverlayContextMenu_Closed(object sender, RoutedEventArgs args)
    {
        _isContextMenuOpen = false;
        _edgeAutoHide.ResetIdleTimer(_monotonicClock.Elapsed);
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

    private void StickerMilkFrogMenuItem_Click(object sender, RoutedEventArgs args)
    {
        SelectStickerModeRequested?.Invoke(this, OverlayStickerMode.MilkFrog);
    }

    private bool UsesDwmFrostedLayout()
    {
        return _canUseDwmAcrylicBackdrop
            && _currentSettings.EnableFrostedGlass
            && _currentSettings.BackgroundOpacity > 0.02;
    }

    private void ApplyFrostedLayoutMetrics()
    {
        var usesDwmLayout = UsesDwmFrostedLayout();
        OverlayClipHost.Margin = usesDwmLayout ? new Thickness(0) : new Thickness(4);
        CapsuleBorder.HorizontalAlignment = usesDwmLayout
            ? System.Windows.HorizontalAlignment.Stretch
            : System.Windows.HorizontalAlignment.Center;
        CapsuleBorder.VerticalAlignment = usesDwmLayout
            ? System.Windows.VerticalAlignment.Stretch
            : System.Windows.VerticalAlignment.Center;
    }

    private bool ShouldUseDwmFrostedGlassNow()
    {
        return _windowHandle != IntPtr.Zero
            && _canUseDwmAcrylicBackdrop
            && _currentSettings.EnableFrostedGlass
            && _currentSettings.BackgroundOpacity > 0.02
            && !_isEdgeCollapsed
            && !_isPortalTransitionActive
            && !_isCompanionFading
            && _caretFollowPhase != CaretFollowPhase.CompanionHidden
            && !_isHiddenForFullscreen;
    }

    private void ApplyCapsuleSurfaceStyling(
        (byte Red, byte Green, byte Blue) backgroundRgb,
        byte backgroundAlpha,
        (byte Red, byte Green, byte Blue) borderRgb,
        byte borderAlpha,
        bool useFrostedSurface)
    {
        var wantsFrostedLook = _currentSettings.EnableFrostedGlass && _currentSettings.BackgroundOpacity > 0.02;
        if (useFrostedSurface || wantsFrostedLook)
        {
            var isLight = ApmColorResolver.IsLightSurface(_currentSettings, _currentTheme);
            if (useFrostedSurface)
            {
                var hitTestBrush = new SolidColorBrush(
                    System.Windows.Media.Color.FromArgb(1, backgroundRgb.Red, backgroundRgb.Green, backgroundRgb.Blue));
                hitTestBrush.Freeze();
                CapsuleBorder.Background = hitTestBrush;
            }
            else
            {
                var topColor = isLight
                    ? System.Windows.Media.Color.FromArgb(
                        (byte)Math.Clamp(backgroundAlpha + 62, 188, 246),
                        255,
                        255,
                        255)
                    : System.Windows.Media.Color.FromArgb(
                        (byte)Math.Clamp(backgroundAlpha + 48, 178, 240),
                        (byte)Math.Min(255, backgroundRgb.Red + 20),
                        (byte)Math.Min(255, backgroundRgb.Green + 22),
                        (byte)Math.Min(255, backgroundRgb.Blue + 28));
                var bottomColor = System.Windows.Media.Color.FromArgb(
                    (byte)Math.Clamp(backgroundAlpha + 44, 172, 238),
                    backgroundRgb.Red,
                    backgroundRgb.Green,
                    backgroundRgb.Blue);
                var frostedFallbackBrush = new System.Windows.Media.LinearGradientBrush(topColor, bottomColor, 90.0);
                frostedFallbackBrush.Freeze();
                CapsuleBorder.Background = frostedFallbackBrush;
            }

            var topRim = isLight
                ? System.Windows.Media.Color.FromArgb(150, 255, 255, 255)
                : System.Windows.Media.Color.FromArgb(88, 255, 255, 255);
            var bottomRim = System.Windows.Media.Color.FromArgb(
                (byte)Math.Max((int)borderAlpha, isLight ? 54 : 38),
                borderRgb.Red,
                borderRgb.Green,
                borderRgb.Blue);
            var glassRimBrush = new System.Windows.Media.LinearGradientBrush(topRim, bottomRim, 90.0);
            glassRimBrush.Freeze();
            CapsuleBorder.BorderBrush = glassRimBrush;
            CapsuleBorder.BorderThickness = new Thickness(Math.Max(1.0, _currentTheme.BorderThickness));
            CapsuleBorder.CornerRadius = new CornerRadius(UsesDwmFrostedLayout() ? 8.0 : _currentSizeMetrics.CornerRadius);
            return;
        }

        var resolvedAlpha = backgroundAlpha;
        if (resolvedAlpha == 0 && !_currentSettings.IsClickThroughLocked)
        {
            resolvedAlpha = 1;
        }

        var backgroundBrush = new SolidColorBrush(
            System.Windows.Media.Color.FromArgb(resolvedAlpha, backgroundRgb.Red, backgroundRgb.Green, backgroundRgb.Blue));
        backgroundBrush.Freeze();
        CapsuleBorder.Background = backgroundBrush;

        var borderBrush = new SolidColorBrush(
            System.Windows.Media.Color.FromArgb(borderAlpha, borderRgb.Red, borderRgb.Green, borderRgb.Blue));
        borderBrush.Freeze();
        CapsuleBorder.BorderBrush = borderBrush;
        CapsuleBorder.BorderThickness = new Thickness(_currentTheme.BorderThickness);
        CapsuleBorder.CornerRadius = new CornerRadius(_currentSizeMetrics.CornerRadius);
    }

    private void SyncFrostedGlassBackdrop()
    {
        if (_windowHandle == IntPtr.Zero)
        {
            return;
        }

        var shouldEnable = ShouldUseDwmFrostedGlassNow();
        var backgroundRgb = AppSettings.ParseRgbHexOrFallback(_currentSettings.BackgroundColorHex, (20, 22, 27));
        var backgroundAlpha = (byte)Math.Round(Math.Clamp(_currentSettings.BackgroundOpacity, 0.0, 1.0) * 255.0);
        var borderRgb = AppSettings.ParseRgbHexOrFallback(_currentTheme.BorderHex, (255, 255, 255));
        var borderAlpha = (byte)Math.Round(Math.Clamp(_currentTheme.BorderOpacity, 0.0, 1.0) * 255.0);

        if (shouldEnable)
        {
            var acrylicAlpha = (byte)Math.Clamp(Math.Round(_currentSettings.BackgroundOpacity * 0.72 * 255.0), 28, 210);
            var abgr = ((uint)acrylicAlpha << 24)
                | ((uint)backgroundRgb.Blue << 16)
                | ((uint)backgroundRgb.Green << 8)
                | backgroundRgb.Red;

            var applied = TrySetDwmAcrylicBackdrop(_windowHandle, enable: true, abgrTint: abgr);
            _isDwmFrostedGlassApplied = applied;
            ApplyCapsuleSurfaceStyling(backgroundRgb, backgroundAlpha, borderRgb, borderAlpha, useFrostedSurface: applied);
        }
        else
        {
            if (_isDwmFrostedGlassApplied)
            {
                TrySetDwmAcrylicBackdrop(_windowHandle, enable: false, abgrTint: 0);
                _isDwmFrostedGlassApplied = false;
            }

            ApplyCapsuleSurfaceStyling(backgroundRgb, backgroundAlpha, borderRgb, borderAlpha, useFrostedSurface: false);
        }
    }

    private static bool TrySetDwmAcrylicBackdrop(IntPtr windowHandle, bool enable, uint abgrTint)
    {
        try
        {
            var cornerPreference = enable ? NativeMethods.DwmwcpRound : NativeMethods.DwmwcpDefault;
            _ = NativeMethods.DwmSetWindowAttribute(
                windowHandle,
                NativeMethods.DwmwaWindowCornerPreference,
                ref cornerPreference,
                sizeof(int));

            var borderColor = enable ? NativeMethods.DwmwaColorNone : NativeMethods.DwmwaColorDefault;
            _ = NativeMethods.DwmSetWindowAttribute(
                windowHandle,
                NativeMethods.DwmwaBorderColor,
                ref borderColor,
                sizeof(int));

            var policy = new NativeMethods.AccentPolicy
            {
                AccentState = enable ? NativeMethods.AccentEnableAcrylicBlurBehind : NativeMethods.AccentDisabled,
                AccentFlags = enable ? 2 : 0,
                GradientColor = enable ? unchecked((int)abgrTint) : 0,
                AnimationId = 0
            };

            var policySize = Marshal.SizeOf<NativeMethods.AccentPolicy>();
            var policyPointer = Marshal.AllocHGlobal(policySize);
            try
            {
                Marshal.StructureToPtr(policy, policyPointer, fDeleteOld: false);
                var data = new NativeMethods.WindowCompositionAttributeData
                {
                    Attribute = NativeMethods.WcaAccentPolicy,
                    Data = policyPointer,
                    SizeOfData = policySize
                };

                var result = NativeMethods.SetWindowCompositionAttribute(windowHandle, ref data);
                return result != 0;
            }
            finally
            {
                Marshal.FreeHGlobal(policyPointer);
            }
        }
        catch
        {
            return false;
        }
    }

    private void NumberModeNoneMenuItem_Click(object sender, RoutedEventArgs args)
    {
        SelectNumberModeRequested?.Invoke(this, OverlayNumberMode.None);
    }

    private void NumberModeDigitsMenuItem_Click(object sender, RoutedEventArgs args)
    {
        SelectNumberModeRequested?.Invoke(this, OverlayNumberMode.Number);
    }

    private void NumberModeBarMenuItem_Click(object sender, RoutedEventArgs args)
    {
        SelectNumberModeRequested?.Invoke(this, OverlayNumberMode.ProgressBar);
    }

    private void NumberModeBothMenuItem_Click(object sender, RoutedEventArgs args)
    {
        SelectNumberModeRequested?.Invoke(this, OverlayNumberMode.NumberAndBar);
    }

    private void ToggleChartModeMenuItem_Click(object sender, RoutedEventArgs args)
    {
        ToggleChartModeRequested?.Invoke(this, EventArgs.Empty);
    }

    private void ToggleLockMenuItem_Click(object sender, RoutedEventArgs args)
    {
        ToggleClickThroughRequested?.Invoke(this, EventArgs.Empty);
    }

    private void ToggleAutoHideAtEdgeMenuItem_Click(object sender, RoutedEventArgs args)
    {
        ToggleAutoHideAtEdgeRequested?.Invoke(this, EventArgs.Empty);
    }

    private void ToggleFollowTypingCaretMenuItem_Click(object sender, RoutedEventArgs args)
    {
        ToggleFollowTypingCaretRequested?.Invoke(this, EventArgs.Empty);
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
            _cachedScreenWorkAreas = null;
            AnchorDockedEdgeAndClamp(persistIfMoved: true);
            UpdateFullscreenVisibility();
            UpdateEdgeAutoHideState(animate: false);
        });
    }

    private void SystemEvents_SessionSwitch(object? sender, SessionSwitchEventArgs args)
    {
        Dispatcher.BeginInvoke(() =>
        {
            _repeatFilter.Reset();
            RefreshBackdropEnvironmentAndSync();
        });
    }

    private void SystemEvents_UserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs args)
    {
        if (args.Category is UserPreferenceCategory.General or UserPreferenceCategory.VisualStyle or UserPreferenceCategory.Desktop)
        {
            Dispatcher.BeginInvoke(RefreshBackdropEnvironmentAndSync);
        }
    }

    private void RefreshBackdropEnvironmentAndSync()
    {
        var updatedSupport = FrostedBackdropPolicy.CanUseDwmAcrylic(
            FrostedBackdropPolicy.CaptureCurrentEnvironment());
        if (updatedSupport != _canUseDwmAcrylicBackdrop)
        {
            _canUseDwmAcrylicBackdrop = updatedSupport;
            ApplyFrostedLayoutMetrics();
            InvalidateMeasure();
        }

        SyncFrostedGlassBackdrop();
    }
}

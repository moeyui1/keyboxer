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

    private readonly Stopwatch _monotonicClock = Stopwatch.StartNew();
    private readonly KeyRepeatFilter _repeatFilter = new();
    private readonly ApmCalculator _apmCalculator = new();
    private readonly PeakHistoryStore _peakHistoryStore;
    private readonly HourlyPeakHistory _peakHistory;
    private readonly DispatcherTimer _refreshTimer;
    private readonly DispatcherTimer _topmostTimer;

    private RawKeyboardListener? _keyboardListener;
    private HwndSource? _hwndSource;
    private IntPtr _windowHandle;
    private AppSettings _currentSettings;
    private ThemePreset _currentTheme;
    private OverlaySizeMetrics _currentSizeMetrics;
    private int _lastDisplayedApm = -1;
    private string _lastAppliedForegroundHex = string.Empty;
    private MoodEmojiState _currentMoodState = MoodEmojiResolver.IdleState;
    private AnimatedEmojiStrip? _currentEmojiStrip;
    private TimeSpan _moodStageStartedAt;
    private int _lastEmojiFrameIndex = -1;
    private bool _hasInitializedMoodState;
    private DateTimeOffset _lastChartBucketUtc = DateTimeOffset.MinValue;
    private DateTimeOffset _lastPeakSaveUtc = DateTimeOffset.MinValue;
    private bool _isPeakHistoryDirty;
    private bool _isDragging;
    private bool _isContextMenuOpen;
    private bool _isPositionInitialized;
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
            Interval = TimeSpan.FromMilliseconds(33)
        };
        _refreshTimer.Tick += RefreshTimer_Tick;

        _topmostTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(2)
        };
        _topmostTimer.Tick += TopmostTimer_Tick;

        ApplySettings(_currentSettings);

        Loaded += OverlayWindow_Loaded;
        SizeChanged += OverlayWindow_SizeChanged;
        SystemEvents.DisplaySettingsChanged += SystemEvents_DisplaySettingsChanged;
        SystemEvents.SessionSwitch += SystemEvents_SessionSwitch;
    }

    public event EventHandler? OpenSettingsRequested;
    public event EventHandler? ToggleDisplayModeRequested;
    public event EventHandler? ToggleMoodEmojiRequested;
    public event EventHandler? ToggleClickThroughRequested;
    public event EventHandler? ResetPositionRequested;
    public event EventHandler? ToggleAutoStartRequested;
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

        CapsuleBorder.Background = new SolidColorBrush(
            System.Windows.Media.Color.FromArgb(backgroundAlpha, backgroundRgb.Red, backgroundRgb.Green, backgroundRgb.Blue));

        var borderRgb = AppSettings.ParseRgbHexOrFallback(_currentTheme.BorderHex, (255, 255, 255));
        var borderAlpha = (byte)Math.Round(Math.Clamp(_currentTheme.BorderOpacity, 0.0, 1.0) * 255.0);
        CapsuleBorder.BorderBrush = new SolidColorBrush(
            System.Windows.Media.Color.FromArgb(borderAlpha, borderRgb.Red, borderRgb.Green, borderRgb.Blue));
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
        ApmUnitTextBlock.Margin = new Thickness(
            _currentSizeMetrics.Preset == OverlaySizePreset.Small ? 3.0 : 4.0,
            0.0,
            0.0,
            _currentSizeMetrics.Preset == OverlaySizePreset.Large ? 3.5 : 2.0);

        MoodEmojiImage.Visibility = _currentSettings.ShowMoodEmoji ? Visibility.Visible : Visibility.Collapsed;
        MoodEmojiImage.Width = _currentSizeMetrics.EmojiFontSize;
        MoodEmojiImage.Height = _currentSizeMetrics.EmojiFontSize;
        MoodEmojiImage.Margin = new Thickness(
            0.0,
            0.0,
            _currentSizeMetrics.Preset == OverlaySizePreset.Small ? 5.5 : 7.0,
            0.0);
        if (!_currentSettings.ShowMoodEmoji)
        {
            EmojiShakeTransform.X = 0.0;
            EmojiShakeTransform.Y = 0.0;
            _currentEmojiStrip = null;
            _lastEmojiFrameIndex = -1;
        }

        var isStandardMode = _currentSettings.DisplayMode == OverlayDisplayMode.Standard;
        StandardChartPanel.Visibility = isStandardMode ? Visibility.Visible : Visibility.Collapsed;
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
            OverlayContentPanel.Effect = shadowEffect;
        }
        else
        {
            OverlayContentPanel.Effect = null;
        }

        StandardModeMenuItem.IsChecked = isStandardMode;
        MoodEmojiMenuItem.IsChecked = _currentSettings.ShowMoodEmoji;
        LockMenuItem.IsChecked = _currentSettings.IsClickThroughLocked;
        AutoStartMenuItem.IsChecked = _currentSettings.AutoStartEnabled;

        _lastAppliedForegroundHex = string.Empty;
        _hasInitializedMoodState = false;
        var displayedApm = Math.Max(0, _lastDisplayedApm);
        ApplyDynamicForeground(displayedApm);
        UpdateMoodEmoji(displayedApm, animateTransition: false);
        RenderPeakSparkline(DateTimeOffset.UtcNow);

        ApplyWindowClickThroughStyle(_currentSettings.IsClickThroughLocked);

        if (_isPositionInitialized)
        {
            Dispatcher.BeginInvoke(() => ClampCurrentPosition(persistIfMoved: false), DispatcherPriority.Loaded);
        }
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
        _refreshTimer.Start();
        _topmostTimer.Start();
        AssertTopMost();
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
        }
    }

    private void RefreshTimer_Tick(object? sender, EventArgs args)
    {
        var displayedApm = _apmCalculator.Update(_monotonicClock.Elapsed);
        var nowUtc = DateTimeOffset.UtcNow;
        var currentBucketUtc = HourlyPeakHistory.TruncateToBucket(nowUtc);

        if (displayedApm != _lastDisplayedApm)
        {
            _lastDisplayedApm = displayedApm;
            ApmTextBlock.Text = displayedApm.ToString(CultureInfo.InvariantCulture);
            ApplyDynamicForeground(displayedApm);
            UpdateMoodEmoji(displayedApm, animateTransition: true);
        }

        if (_currentSettings.ShowMoodEmoji)
        {
            var elapsed = _monotonicClock.Elapsed;
            AdvanceAnimatedEmojiFrame(elapsed);
            UpdateMoodEmojiShake(elapsed.TotalSeconds);
        }

        var peakChanged = _peakHistory.RecordApm(displayedApm, nowUtc);
        if (peakChanged)
        {
            _isPeakHistoryDirty = true;
        }

        if (peakChanged || currentBucketUtc != _lastChartBucketUtc)
        {
            _lastChartBucketUtc = currentBucketUtc;
            if (_currentSettings.DisplayMode == OverlayDisplayMode.Standard)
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

    private void UpdateMoodEmoji(int displayedApm, bool animateTransition)
    {
        if (!_currentSettings.ShowMoodEmoji)
        {
            return;
        }

        var nextMood = MoodEmojiResolver.Resolve(displayedApm);
        var stageChanged = !_hasInitializedMoodState || nextMood.Stage != _currentMoodState.Stage;
        _currentMoodState = nextMood;
        _hasInitializedMoodState = true;

        if (!stageChanged)
        {
            return;
        }

        _currentEmojiStrip = AnimatedEmojiRepository.GetStrip(nextMood.Stage);
        _moodStageStartedAt = _monotonicClock.Elapsed;
        _lastEmojiFrameIndex = -1;
        AdvanceAnimatedEmojiFrame(_moodStageStartedAt);

        if (nextMood.ShakeAmplitude <= 0.0)
        {
            EmojiShakeTransform.X = 0.0;
            EmojiShakeTransform.Y = 0.0;
        }

        if (animateTransition)
        {
            TriggerEmojiPopAnimation();
        }
    }

    private void AdvanceAnimatedEmojiFrame(TimeSpan now)
    {
        if (_currentEmojiStrip is null || _currentEmojiStrip.Frames.Count == 0)
        {
            return;
        }

        var elapsedMs = (now - _moodStageStartedAt).TotalMilliseconds;
        var frameIndex = AnimatedEmojiStrip.ComputeFrameIndex(
            elapsedMs,
            _currentEmojiStrip.Frames.Count,
            _currentEmojiStrip.FrameDurationMs);

        if (frameIndex != _lastEmojiFrameIndex)
        {
            _lastEmojiFrameIndex = frameIndex;
            MoodEmojiImage.Source = _currentEmojiStrip.Frames[frameIndex];
        }
    }

    private void UpdateMoodEmojiShake(double elapsedSeconds)
    {
        var amplitude = _currentMoodState.ShakeAmplitude;
        if (amplitude <= 0.0)
        {
            if (EmojiShakeTransform.X != 0.0 || EmojiShakeTransform.Y != 0.0)
            {
                EmojiShakeTransform.X = 0.0;
                EmojiShakeTransform.Y = 0.0;
            }

            return;
        }

        var angle = elapsedSeconds * _currentMoodState.ShakeFrequencyHz * Math.PI * 2.0;
        EmojiShakeTransform.X = Math.Sin(angle) * amplitude;
        EmojiShakeTransform.Y = Math.Cos(angle * 1.37) * (amplitude * 0.55);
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

        EmojiScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnimation);
        EmojiScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnimation);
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
        if (_isDragging || _isContextMenuOpen)
        {
            return;
        }

        AssertTopMost();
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

    private void ToggleDisplayModeMenuItem_Click(object sender, RoutedEventArgs args)
    {
        ToggleDisplayModeRequested?.Invoke(this, EventArgs.Empty);
    }

    private void ToggleMoodEmojiMenuItem_Click(object sender, RoutedEventArgs args)
    {
        ToggleMoodEmojiRequested?.Invoke(this, EventArgs.Empty);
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

    private void ExitMenuItem_Click(object sender, RoutedEventArgs args)
    {
        ExitRequested?.Invoke(this, EventArgs.Empty);
    }

    private void SystemEvents_DisplaySettingsChanged(object? sender, EventArgs args)
    {
        Dispatcher.BeginInvoke(() => ClampCurrentPosition(persistIfMoved: true));
    }

    private void SystemEvents_SessionSwitch(object? sender, SessionSwitchEventArgs args)
    {
        Dispatcher.BeginInvoke(() => _repeatFilter.Reset());
    }
}

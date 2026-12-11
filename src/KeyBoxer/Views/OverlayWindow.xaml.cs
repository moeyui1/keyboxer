using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using KeyBoxer.Interop;
using KeyBoxer.Models;
using KeyBoxer.Services;
using Microsoft.Win32;

namespace KeyBoxer.Views;

public partial class OverlayWindow : Window
{
    private readonly Stopwatch _monotonicClock = Stopwatch.StartNew();
    private readonly KeyRepeatFilter _repeatFilter = new();
    private readonly ApmCalculator _apmCalculator = new();
    private readonly DispatcherTimer _refreshTimer;
    private readonly DispatcherTimer _topmostTimer;

    private RawKeyboardListener? _keyboardListener;
    private IntPtr _windowHandle;
    private AppSettings _currentSettings;
    private int _lastDisplayedApm = -1;
    private bool _isDragging;
    private bool _isContextMenuOpen;
    private bool _isPositionInitialized;

    public OverlayWindow(AppSettings initialSettings)
    {
        InitializeComponent();

        _currentSettings = initialSettings.Clone();
        _currentSettings.Normalize();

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
        SystemEvents.DisplaySettingsChanged += SystemEvents_DisplaySettingsChanged;
        SystemEvents.SessionSwitch += SystemEvents_SessionSwitch;
    }

    public event EventHandler? OpenSettingsRequested;
    public event EventHandler? ToggleClickThroughRequested;
    public event EventHandler? ResetPositionRequested;
    public event EventHandler? ToggleAutoStartRequested;
    public event EventHandler? ExitRequested;
    public event EventHandler<WindowPoint>? PositionCommitted;

    public void ApplySettings(AppSettings settings)
    {
        _currentSettings = settings.Clone();
        _currentSettings.Normalize();

        var theme = ThemeCatalog.GetByIdOrDefault(_currentSettings.ThemeId);
        var sizeMetrics = ThemeCatalog.GetSizeMetrics(_currentSettings.SizePreset);

        _apmCalculator.WindowSeconds = _currentSettings.WindowSeconds;

        var backgroundRgb = AppSettings.ParseRgbHexOrFallback(_currentSettings.BackgroundColorHex, (20, 22, 27));
        var backgroundAlpha = (byte)Math.Round(Math.Clamp(_currentSettings.BackgroundOpacity, 0.0, 1.0) * 255.0);
        if (backgroundAlpha == 0 && !_currentSettings.IsClickThroughLocked)
        {
            backgroundAlpha = 1;
        }

        CapsuleBorder.Background = new SolidColorBrush(
            System.Windows.Media.Color.FromArgb(backgroundAlpha, backgroundRgb.Red, backgroundRgb.Green, backgroundRgb.Blue));

        var borderRgb = AppSettings.ParseRgbHexOrFallback(theme.BorderHex, (255, 255, 255));
        var borderAlpha = (byte)Math.Round(Math.Clamp(theme.BorderOpacity, 0.0, 1.0) * 255.0);
        CapsuleBorder.BorderBrush = new SolidColorBrush(
            System.Windows.Media.Color.FromArgb(borderAlpha, borderRgb.Red, borderRgb.Green, borderRgb.Blue));
        CapsuleBorder.BorderThickness = new Thickness(theme.BorderThickness);

        CapsuleBorder.Padding = new Thickness(
            sizeMetrics.HorizontalPadding,
            sizeMetrics.VerticalPadding,
            sizeMetrics.HorizontalPadding,
            sizeMetrics.VerticalPadding);
        CapsuleBorder.CornerRadius = new CornerRadius(sizeMetrics.CornerRadius);
        CapsuleBorder.MinWidth = sizeMetrics.MinWidth;
        CapsuleBorder.Cursor = _currentSettings.IsClickThroughLocked
            ? System.Windows.Input.Cursors.Arrow
            : System.Windows.Input.Cursors.SizeAll;

        var foregroundRgb = AppSettings.ParseRgbHexOrFallback(theme.ForegroundHex, (248, 250, 252));
        ApmTextBlock.FontSize = sizeMetrics.FontSize;
        ApmTextBlock.Foreground = new SolidColorBrush(
            System.Windows.Media.Color.FromRgb(foregroundRgb.Red, foregroundRgb.Green, foregroundRgb.Blue));

        if (theme.TextShadowOpacity > 0.01 && theme.TextShadowBlurRadius > 0.0)
        {
            var shadowRgb = AppSettings.ParseRgbHexOrFallback(theme.TextShadowHex, (0, 0, 0));
            ApmTextBlock.Effect = new DropShadowEffect
            {
                Color = System.Windows.Media.Color.FromRgb(shadowRgb.Red, shadowRgb.Green, shadowRgb.Blue),
                Opacity = theme.TextShadowOpacity,
                BlurRadius = theme.TextShadowBlurRadius,
                ShadowDepth = 0.0,
                RenderingBias = RenderingBias.Quality
            };
        }
        else
        {
            ApmTextBlock.Effect = null;
        }

        LockMenuItem.IsChecked = _currentSettings.IsClickThroughLocked;
        AutoStartMenuItem.IsChecked = _currentSettings.AutoStartEnabled;

        ApplyWindowClickThroughStyle(_currentSettings.IsClickThroughLocked);

        if (_isPositionInitialized)
        {
            ClampCurrentPosition(persistIfMoved: false);
        }
    }

    public void ResetToDefaultPosition()
    {
        var (width, height) = MeasureCurrentBounds();
        var primaryWorkArea = GetPrimaryWorkArea();
        var defaultPoint = WindowPositionClamper.GetDefaultPosition(primaryWorkArea, width, height);
        Left = defaultPoint.Left;
        Top = defaultPoint.Top;
        PositionCommitted?.Invoke(this, defaultPoint);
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
        _keyboardListener?.Dispose();
        _keyboardListener = null;
        base.OnClosed(args);
    }

    private void OverlayWindow_Loaded(object sender, RoutedEventArgs args)
    {
        ApplyInitialPosition();
        _isPositionInitialized = true;
        _refreshTimer.Start();
        _topmostTimer.Start();
        AssertTopMost();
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
        if (displayedApm != _lastDisplayedApm)
        {
            _lastDisplayedApm = displayedApm;
            ApmTextBlock.Text = displayedApm.ToString(CultureInfo.InvariantCulture);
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
        var (width, height) = MeasureCurrentBounds();
        var primaryWorkArea = GetPrimaryWorkArea();
        var allWorkAreas = GetAllScreenWorkAreas(primaryWorkArea);

        WindowPoint targetPoint;
        if (_currentSettings.WindowLeft.HasValue && _currentSettings.WindowTop.HasValue)
        {
            targetPoint = WindowPositionClamper.Clamp(
                new WindowPoint(_currentSettings.WindowLeft.Value, _currentSettings.WindowTop.Value),
                width,
                height,
                allWorkAreas,
                primaryWorkArea);
        }
        else
        {
            targetPoint = WindowPositionClamper.GetDefaultPosition(primaryWorkArea, width, height);
        }

        Left = targetPoint.Left;
        Top = targetPoint.Top;
    }

    private void ClampCurrentPosition(bool persistIfMoved)
    {
        var (width, height) = MeasureCurrentBounds();
        var primaryWorkArea = GetPrimaryWorkArea();
        var allWorkAreas = GetAllScreenWorkAreas(primaryWorkArea);

        var clamped = WindowPositionClamper.Clamp(
            new WindowPoint(Left, Top),
            width,
            height,
            allWorkAreas,
            primaryWorkArea);

        var moved = Math.Abs(clamped.Left - Left) > 0.5 || Math.Abs(clamped.Top - Top) > 0.5;
        if (moved)
        {
            Left = clamped.Left;
            Top = clamped.Top;
            if (persistIfMoved)
            {
                PositionCommitted?.Invoke(this, clamped);
            }
        }
    }

    private (double Width, double Height) MeasureCurrentBounds()
    {
        UpdateLayout();
        var width = ActualWidth > 1.0 ? ActualWidth : 94.0;
        var height = ActualHeight > 1.0 ? ActualHeight : 56.0;
        return (width, height);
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
        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
        }
        finally
        {
            _isDragging = false;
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

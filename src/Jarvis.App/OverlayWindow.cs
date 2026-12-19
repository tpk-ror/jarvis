using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using SkiaSharp.Views.Desktop;
using SkiaSharp.Views.WPF;
using Jarvis.Core;

namespace Jarvis.App;

/// <summary>
/// The floating window. It never takes the keyboard, and clicks pass through all of it but
/// the button in the middle.
/// </summary>
public sealed class OverlayWindow : Window
{
    private const double FrameSeconds = 1 / 60.0;

    /// <summary>With nothing going on, the rings turn slowly enough for fewer frames, which saves most of the work.</summary>
    private const double RestingFrameSeconds = 1 / 15.0, RestsAfter = 3;
    private const double EdgeGap = 24;

    /// <summary>How long to hold the button to move the rings, and how long a press may be before that shows.</summary>
    private const double HoldSeconds = 0.6, ClickSeconds = 0.15;

    private readonly Settings _settings;
    private readonly Func<Scene> _source;
    private IOverlayRenderer _renderer;
    private VisualStyle _style;
    private readonly OverlayDirector _director = new();
    private readonly SKElement _surface = new();
    private readonly CoreButton _button = new();
    private readonly ResizeBox _box = new() { Visibility = Visibility.Collapsed };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private OverlayFrame _frame;
    private volatile OverlayState _state;
    private double _lastFrame, _interval, _due, _busyAt;
    private TimeSpan _lastRefresh;
    private bool _isRunning, _isMovable;
    private bool? _isClickThrough, _isMuted;
    private bool _isAnswerWanted; // A click goes to the window where Claude waits.
    private double? _pressed; // When the button went down.
    private (BoxEdge Edge, Box Box, Pixel Mouse)? _drag; // What was grabbed, and where everything was then.
    private (BoxEdge Edge, Box Box)? _dragged; // Where the next frame should put the window.

    /// <summary>What the rings show now. Safe to read from any thread.</summary>
    public OverlayState State => _state;

    /// <summary>Called with each frame's interval and drawing time in milliseconds.</summary>
    public Action<double, double>? FrameDrawn { get; set; }

    /// <summary>Raised when you press Done on the box.</summary>
    public event Action? MoveDone;

    /// <summary>Raised when the button has been held down, to start moving and resizing.</summary>
    public event Action? Held;

    /// <summary>Raised when the button is clicked during a call.</summary>
    public event Action? MuteClicked;

    /// <summary>Raised when the button is clicked while Claude waits for your answer.</summary>
    public event Action? AnswerClicked;

    public OverlayWindow(Settings settings, Func<Scene> source)
    {
        (_settings, _source) = (settings, source);
        Title = "Jarvis overlay";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        Content = new Grid { Children = { _surface, _button, _box } };
        _surface.PaintSurface += Paint;
        _box.Done += () => MoveDone?.Invoke();
        _style = settings.Visual.GetStyle();
        _renderer = Visual.CreateRenderer(_style);
        ApplyVisual();
    }

    /// <summary>Takes the look from the settings again, after you changed it.</summary>
    public void ApplyVisual()
    {
        VisualStyle style = _settings.Visual.GetStyle();
        if (style != _style)
        {
            _renderer.Dispose();
            (_style, _renderer) = (style, Visual.CreateRenderer(style));
        }
        Look look = _settings.Visual.ToLook();
        _renderer.Look = look;
        _button.SetColors(look);
        if (_isRunning) _surface.InvalidateVisual();
    }

    /// <summary>Shows the overlay and keeps drawing until the source needs it no more and the rings fade.</summary>
    public void Run()
    {
        if (_isRunning) return;
        _isRunning = true;
        _lastFrame = _clock.Elapsed.TotalSeconds;
        Place();
        Show();
        CompositionTarget.Rendering += Tick;
    }

    private void Tick(object? sender, EventArgs e)
    {
        // WPF can raise this more than once for one screen refresh.
        TimeSpan refresh = ((RenderingEventArgs)e).RenderingTime;
        if (refresh == _lastRefresh) return;
        _lastRefresh = refresh;

        // Hold 60 a second on faster screens. Following a schedule, not the last frame,
        // keeps one early refresh from costing a whole frame.
        double now = _clock.Elapsed.TotalSeconds;
        if (now < _due - 0.004) return;
        _due = Math.Max(_due + (now - _busyAt > RestsAfter ? RestingFrameSeconds : FrameSeconds), now);
        _interval = now - _lastFrame;
        _lastFrame = now;

        FollowDrag();
        Scene scene = _source();
        if (_isMovable) scene = scene with { IsShown = true };
        _frame = _director.Update(scene, AnimationStep);
        _state = _frame.State;
        UpdateButton(scene);
        if (_frame.State == OverlayState.Hidden && !scene.IsShown)
        {
            CompositionTarget.Rendering -= Tick;
            _isRunning = false;
            Hide();
            return;
        }
        _surface.InvalidateVisual();
    }

    /// <summary>
    /// Follows the mouse by asking where it is, because a window that clicks pass through is
    /// not told. Only while the mouse is on the button does the window take clicks.
    /// </summary>
    private void UpdateButton(in Scene scene)
    {
        _isMuted = scene.IsMuted;
        // While muted the button stays the way back to being heard.
        _isAnswerWanted = _frame.State == OverlayState.Waiting && _isMuted != true;
        bool isUp = scene.IsShown && !_isMovable && _frame.State is not (OverlayState.Hidden or OverlayState.Ending);
        double away = double.MaxValue; // From the middle, where 1 is the rim.
        if (isUp && GetCursorPos(out Pixel mouse) && GetWindowRect(Handle, out Box box))
            away = double.Hypot(mouse.X - (box.Left + box.Right) / 2.0, mouse.Y - (box.Top + box.Bottom) / 2.0) / ((box.Right - box.Left) / 2.0);
        if (!_isMovable && _pressed is null) SetClickThrough(away > CoreButton.Reach);

        double held = _pressed is { } since ? _clock.Elapsed.TotalSeconds - since : 0;
        if (held >= HoldSeconds)
        {
            (_pressed, held) = (null, 0);
            Held?.Invoke();
            // The mouse button is still down, so moving can begin without letting go.
            if (_isMovable && GetWindowRect(Handle, out Box place) && GetCursorPos(out Pixel grabbed)) _drag = (BoxEdge.None, place, grabbed);
        }
        if (_frame.State != OverlayState.Quiet || _frame.Jobs > 0 || _isMovable || away < 1 || _pressed is not null)
            _busyAt = _clock.Elapsed.TotalSeconds;
        _button.Update(isUp && away < 1, isUp && !_isMovable ? _isMuted : null, isUp && _isAnswerWanted, OverlayWords.For(_frame, scene),
            Math.Max(0, (held - ClickSeconds) / (HoldSeconds - ClickSeconds)), AnimationStep);
    }

    /// <summary>A stall (sleep, a busy PC) should pause the animation, not jump it.</summary>
    private double AnimationStep => Math.Min(_interval, 0.1);

    private void Paint(object? sender, SKPaintSurfaceEventArgs e)
    {
        long start = Stopwatch.GetTimestamp();
        _renderer.Draw(e.Surface.Canvas, Math.Min(e.Info.Width, e.Info.Height), _frame, AnimationStep,
            isStill: !SystemParameters.ClientAreaAnimation);
        if (_isRunning) FrameDrawn?.Invoke(_interval * 1000, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    }

    /// <summary>
    /// While on, the overlay stays visible in a box. Dragging the box moves it; dragging a
    /// side or corner, or turning the wheel, resizes it.
    /// </summary>
    public bool IsMovable
    {
        get => _isMovable;
        set
        {
            _isMovable = value;
            _box.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            if (!value) FollowDrag();
            SetClickThrough(!value);
            if (value) Run();
            else SavePlace();
        }
    }

    // Windows will not resize a window without a frame, so the dragging is done here.
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (!_isMovable)
        {
            _pressed = _clock.Elapsed.TotalSeconds;
            CaptureMouse();
            return;
        }
        if (!GetWindowRect(Handle, out Box box) || !GetCursorPos(out Pixel mouse)) return;
        _drag = (EdgeAt(e), box, mouse);
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_isMovable) return;
        if (_drag is not var (edge, box, from))
        {
            _box.ShowGrip(EdgeAt(e));
            return;
        }
        // Where the mouse is on the screen, because the window moves under it.
        if (!GetCursorPos(out Pixel mouse)) return;
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        _dragged = (edge, SquareBox.Drag(box, edge, mouse.X - from.X, mouse.Y - from.Y,
            (int)Math.Ceiling(Settings.MinSize * scale), (int)(Settings.MaxSize * scale)));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        bool isClick = _pressed is not null;
        ReleaseMouseCapture();
        if (!isClick) return;
        if (_isAnswerWanted) AnswerClicked?.Invoke();
        else if (_isMuted is not null) MuteClicked?.Invoke();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        (_drag, _pressed) = (null, null);
    }

    private BoxEdge EdgeAt(MouseEventArgs e)
    {
        System.Windows.Point at = e.GetPosition(this);
        return SquareBox.EdgeAt(at.X, at.Y, ActualWidth, ResizeBox.SideGrip, ResizeBox.CornerGrip);
    }

    /// <summary>Follows the mouse, once a frame however often it moves.</summary>
    private void FollowDrag()
    {
        if (_dragged is not var (edge, box)) return;
        _dragged = null;
        SetWindowPos(Handle, 0, box.Left, box.Top, box.Right - box.Left, box.Bottom - box.Top,
            KeepOrder | KeepInactive | (edge == BoxEdge.None ? KeepSize : 0));
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!_isMovable) return;
        double size = Math.Clamp(Width * (e.Delta > 0 ? 1.08 : 1 / 1.08), Settings.MinSize, Settings.MaxSize);
        (Left, Top) = (Left + (Width - size) / 2, Top + (Height - size) / 2);
        Width = Height = size;
    }

    /// <summary>Puts the window where it was left, or bottom right; never off every screen.</summary>
    private void Place()
    {
        Width = Height = _settings.Size;
        Rect work = SystemParameters.WorkArea;
        var corner = new System.Windows.Point(work.Right - Width - EdgeGap, work.Bottom - Height - EdgeGap);
        var saved = new System.Windows.Point(_settings.Left ?? corner.X, _settings.Top ?? corner.Y);

        var desktop = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        bool isVisible = desktop.Contains(new System.Windows.Point(saved.X + Width / 2, saved.Y + Height / 2));
        (Left, Top) = isVisible ? (saved.X, saved.Y) : (corner.X, corner.Y);
    }

    private void SavePlace()
    {
        (_settings.Left, _settings.Top, _settings.Size) = (Left, Top, Width);
        _settings.Save();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        SetClickThrough(!_isMovable);
    }

    protected override void OnClosed(EventArgs e)
    {
        CompositionTarget.Rendering -= Tick;
        _renderer.Dispose();
        base.OnClosed(e);
    }

    private nint Handle => new WindowInteropHelper(this).Handle;

    private readonly record struct Pixel(int X, int Y);

    private const uint KeepSize = 0x1, KeepOrder = 0x4, KeepInactive = 0x10;
    private const int ExtendedStyle = -20;
    private const int PassClicks = 0x20, ToolWindow = 0x80, NoActivate = 0x08000000;

    private void SetClickThrough(bool isOn)
    {
        nint window = Handle;
        if (window == 0 || isOn == _isClickThrough) return;
        _isClickThrough = isOn;
        int style = GetWindowLongW(window, ExtendedStyle) | ToolWindow | NoActivate;
        SetWindowLongW(window, ExtendedStyle, isOn ? style | PassClicks : style & ~PassClicks);
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Pixel at);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint window, out Box box);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint options);

    [DllImport("user32.dll")]
    private static extern int GetWindowLongW(nint window, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLongW(nint window, int index, int value);
}

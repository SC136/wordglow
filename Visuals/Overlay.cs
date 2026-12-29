using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using FormsScreen = System.Windows.Forms.Screen;

namespace WordGlow;

/// <summary>A see-through window over the desktop that shows lyrics in the chosen style. Clicks pass through it.</summary>
public sealed class Overlay : Window
{
    const double FadeSeconds = 0.3;
    IReadOnlyList<Line>? _lines;
    double _alpha;
    TimeSpan _lastFrame;
    bool _ticking;

    /// <summary>Song time in seconds, or NaN when nothing should show.</summary>
    public Func<double> Clock { get; set; } = () => double.NaN;
    public LyricStyle Look { get; private set; }
    /// <summary>Text size: 1 is normal.</summary>
    public double Scale { get; set; } = 1;
    /// <summary>Device name of the target display (empty means primary monitor).</summary>
    public string ScreenName { get; set; } = "";

    public Overlay(LyricStyle look, double scale)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        Title = "WordGlow lyrics";
        Scale = scale;
        Look = look;
        Use(look);
        SourceInitialized += (_, _) =>
        {
            ClickThrough(new WindowInteropHelper(this).Handle);
            Fit();
        };
        // The taskbar moved or the screen changed.
        SystemParameters.StaticPropertyChanged += (_, e) => { if (e.PropertyName == nameof(SystemParameters.WorkArea)) Fit(); };
    }

    // Not the DpiChanged event: every new Image in a style raises that too, on its way through layout, and a refit there would crash.
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Fit();
    }

    /// <summary>Switches style. The caller copies colours and settings onto it first.</summary>
    public void Use(LyricStyle look)
    {
        Look = look;
        look.Root.Opacity = _alpha;
        Fit();
        Content = look.Root;
    }

    /// <summary>Sizes and places the window for the style and its settings, and redraws from scratch.</summary>
    public void Fit()
    {
        var (areaPx, dpi) = TargetArea(ScreenName, VisualTreeHelper.GetDpi(this).DpiScaleX);
        var area = new Rect(areaPx.Left / dpi, areaPx.Top / dpi, areaPx.Width / dpi, areaPx.Height / dpi);
        var spot = Spot(Look, Scale, area);
        spot.X += Program.Aside;
        Look.RenderScale = dpi;
        Look.Fit(spot.Size);   // before the window: resizing that draws a frame at once
        nint window = new WindowInteropHelper(this).Handle;
        if (window == 0) (Left, Top, Width, Height) = (spot.Left, spot.Top, spot.Width, spot.Height);
        else SetWindowPos(window, 0, (int)Math.Round(spot.Left * dpi), (int)Math.Round(spot.Top * dpi), (int)Math.Round(spot.Width * dpi), (int)Math.Round(spot.Height * dpi), 0x14);   // in one go, for one redraw; SWP_NOZORDER | SWP_NOACTIVATE
        Wake();
    }

    internal static (System.Drawing.Rectangle AreaPx, double Dpi) TargetArea(string deviceName, double fallbackDpi)
    {
        var screens = FormsScreen.AllScreens;
        var chosen = deviceName.Length == 0
            ? FormsScreen.PrimaryScreen ?? screens[0]
            : screens.FirstOrDefault(s => string.Equals(s.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase)) ?? FormsScreen.PrimaryScreen ?? screens[0];
        double dpi = fallbackDpi;
        try
        {
            var pt = new WinPoint { X = chosen.WorkingArea.Left + 10, Y = chosen.WorkingArea.Top + 10 };
            nint mon = MonitorFromPoint(pt, 2);   // MONITOR_DEFAULTTONEAREST
            if (mon != 0 && GetDpiForMonitor(mon, 0, out uint dx, out _) == 0 && dx > 0) dpi = dx / 96.0;
        }
        catch (Exception)
        {
        }
        return (chosen.WorkingArea, dpi);
    }

    internal static Rect Spot(LyricStyle look, double scale, Rect area)
    {
        scale = Math.Min(scale, Math.Min(area.Width / look.Design.Width, area.Height * 0.6 / look.Design.Height));   // big text on a small screen still fits
        var size = new Size(look.Design.Width * scale, look.Design.Height * scale);
        return new Rect(new Point(area.Left + (area.Width - size.Width) / 2, look.Place == Place.Top ? area.Top : look.Place == Place.Middle ? area.Top + (area.Height - size.Height) / 2 : area.Bottom - size.Height), size);
    }

    public void SetLines(IReadOnlyList<Line>? lines)
    {
        _lines = lines;
        Look.Reset();
        Wake();
    }

    /// <summary>Animate every frame while there is something to show; the loop stops once faded out.</summary>
    public void Wake()
    {
        if (_ticking) return;
        _ticking = true;
        _lastFrame = default;
        CompositionTarget.Rendering += OnFrame;
    }

    void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (_lastFrame == default) { _lastFrame = now; return; }
        double dt = (now - _lastFrame).TotalSeconds;
        if (dt < 0.012) return;   // at most about 60 frames a second, also on 120 and 144 Hz screens
        _lastFrame = now;
        double t = Clock();
        _alpha = Step(Look, double.IsNaN(t) ? null : _lines, t, Math.Min(dt, 0.1), _alpha);
        if (_alpha == 0)
        {
            _ticking = false;
            CompositionTarget.Rendering -= OnFrame;
        }
    }

    /// <summary>One frame: picks the line for song time t, fades the style in or out, and lets it draw. Returns the new opacity.</summary>
    internal static double Step(LyricStyle look, IReadOnlyList<Line>? lines, double t, double dt, double alpha)
    {
        int index = lines is null ? -1 : Lrc.PickIndex(lines, t);
        alpha = Math.Clamp(alpha + (index < 0 ? -dt : dt) / FadeSeconds, 0, 1);
        look.Root.Opacity = alpha;
        if (index >= 0) look.Render(lines!, index, t, dt);
        return alpha;
    }

    internal static bool IsFullscreenOn(string deviceName)
    {
        nint fg = GetForegroundWindow();
        if (fg == 0) return false;
        var screens = FormsScreen.AllScreens;
        var chosen = deviceName.Length == 0
            ? FormsScreen.PrimaryScreen ?? screens[0]
            : screens.FirstOrDefault(s => string.Equals(s.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase)) ?? FormsScreen.PrimaryScreen ?? screens[0];
        if (!GetWindowRect(fg, out var r)) return false;
        var cls = new System.Text.StringBuilder(32);
        if (GetClassName(fg, cls, cls.Capacity) > 0 && cls.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return false;
        var b = chosen.Bounds;
        return r.Left <= b.Left && r.Top <= b.Top && r.Right >= b.Right && r.Bottom >= b.Bottom;
    }

    [StructLayout(LayoutKind.Sequential)] struct WinPoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct WinRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint window, out WinRect rect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(nint window, System.Text.StringBuilder name, int size);
    [DllImport("user32.dll")] static extern nint MonitorFromPoint(WinPoint pt, uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(nint monitor, int type, out uint dpiX, out uint dpiY);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd, int index, int value);

    // AllowsTransparency already makes the window layered; layered + WS_EX_TRANSPARENT lets clicks fall through.
    static void ClickThrough(IntPtr hwnd)
    {
        const int GWL_EXSTYLE = -20, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        SetWindowLong(hwnd, GWL_EXSTYLE, GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
    }
}

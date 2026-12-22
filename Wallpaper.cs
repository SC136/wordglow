using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WordGlow;

/// <summary>An album cover seen through ribbed glass, filling a screen. Each rib shows its own slice of the cover, squeezed, and the slices sway slowly.</summary>
sealed class Pane : FrameworkElement
{
    const int Side = 320;       // pixels of a softened cover
    const double Past = 0.2;    // how far that goes on, mirrored, past the cover's edges, in covers
    const double Squeeze = 3;   // how many ribs' width of the cover each rib shows

    readonly ImageBrush[] _ribs;
    readonly double _rib, _cover;   // how wide a rib and the whole cover are on the screen
    readonly DrawingVisual _glass;  // the light on the ribs. It never changes, so it is kept as a picture, which spares most of the work

    /// <summary>Of a cover that Soften made ready. Scale: how large a unit of that size ends up, in WPF's units.</summary>
    public Pane(BitmapSource soft, double width, double height, double scale)
    {
        (Width, Height) = (width, height);
        _rib = Math.Round(height / 21.5);
        _cover = Math.Max(width / 1.19, height * 1.06);
        _ribs = [.. Enumerable.Range(0, (int)Math.Ceiling(width / _rib)).Select(_ => new ImageBrush(soft) { Stretch = Stretch.Fill })];
        Sway(0);
        AddVisualChild(_glass = new() { CacheMode = new BitmapCache(scale) });
        using var dc = _glass.RenderOpen();
        Light(dc);
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _glass;

    /// <summary>Moves the slices to where they are at time t, in seconds.</summary>
    public void Sway(double t)
    {
        for (int i = 0; i < _ribs.Length; i++) _ribs[i].Viewbox = Slice(i, t);
    }

    internal int Ribs => _ribs.Length;

    /// <summary>The part of the softened cover that a rib shows, in fractions of it.</summary>
    internal Rect Slice(int rib, double t)
    {
        double x = ((rib + 0.5) * _rib - Width / 2) / _cover + 0.012 * Math.Sin(rib * 0.42 + t * 0.35) + 0.006 * Math.Sin(rib * 0.9 - t * 0.22);
        double y = 0.02 * Math.Sin(rib * 0.33 + t * 0.4) + 0.01 * Math.Sin(rib * 0.71 - t * 0.27) - 0.02;   // a little high: faces and titles sit above the middle
        double wide = Squeeze * _rib / _cover, high = Height / _cover;
        const double Whole = 1 + 2 * Past;
        return new Rect(0.5 + (x - wide / 2) / Whole, 0.5 + (y - high / 2) / Whole, wide / Whole, high / Whole);
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, Width, Height)));
        for (int i = 0; i < _ribs.Length; i++) dc.DrawRectangle(_ribs[i], null, new Rect(i * _rib, 0, _rib, Height));
    }

    /// <summary>Light catches the left edge of every rib, and the right one turns away from it.</summary>
    void Light(DrawingContext dc)
    {
        var all = new Rect(0, 0, Width, Height);
        static GradientStop At(double offset, Color color, double opacity) => new(Palette.Fade(color, opacity), offset);
        dc.DrawRectangle(new LinearGradientBrush(
            [At(0, Colors.White, 0.26), At(0.06, Colors.White, 0.12), At(0.15, Colors.White, 0.035), At(0.3, Colors.White, 0), At(0.55, Colors.Black, 0), At(0.7, Colors.Black, 0.03), At(0.85, Colors.Black, 0.13), At(1, Colors.Black, 0.33)],
            new Point(0, 0), new Point(_rib, 0)) { MappingMode = BrushMappingMode.Absolute, SpreadMethod = GradientSpreadMethod.Repeat }, null, all);
        dc.DrawRectangle(new RadialGradientBrush([At(0.15, Colors.Black, 0), At(0.5, Colors.Black, 0.17), At(0.75, Colors.Black, 0.34), At(1, Colors.Black, 0.52)]) { Center = new Point(0.36, 0.22), GradientOrigin = new Point(0.36, 0.22), RadiusX = 1.12, RadiusY = 1.24 }, null, all);
        dc.DrawRectangle(new ImageBrush(Backdrop.Noise) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 320, 320), Opacity = 0.2 }, null, all);
    }

    /// <summary>
    /// Makes a cover ready for the glass: softened, so that a small picture can fill a screen; going on past its edges; and if it
    /// is pale, brought down to where lyrics read on it, in light but not in colour.
    /// </summary>
    internal static BitmapSource Soften(BitmapSource cover)
    {
        const double Unit = Side / (1 + 2 * Past);
        var brush = new ImageBrush(cover) { TileMode = TileMode.FlipXY, Stretch = Stretch.UniformToFill, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(Past * Unit, Past * Unit, Unit, Unit) };
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
        var drawing = new DrawingVisual { Effect = new BlurEffect { Radius = 14 } };
        using (var dc = drawing.RenderOpen()) dc.DrawRectangle(brush, null, new Rect(-40, -40, Side + 80, Side + 80));   // past the edges, or the blur would darken them
        var picture = new RenderTargetBitmap(Side, Side, 96, 96, PixelFormats.Pbgra32);
        picture.Render(drawing);
        var pixels = new int[Side * Side];
        picture.CopyPixels(pixels, Side * 4, 0);

        var lab = Array.ConvertAll(pixels, p => Backdrop.ToLab(Color.FromRgb((byte)(p >> 16), (byte)(p >> 8), (byte)p)));
        double brightest = lab.Select(c => c.L).Order().ElementAt(pixels.Length * 92 / 100);
        double down = 1 - Math.Min(1, 0.8 / brightest);
        pixels = Array.ConvertAll(lab, c =>
        {
            double light = 1 - down * Math.Clamp((c.L - 0.35) / 0.55, 0, 1), colour = Math.Sqrt(1 / light);   // the darker parts can stay as they are
            return Backdrop.FromLab(c.L * light, c.A * colour, c.B * colour);
        });
        var soft = BitmapSource.Create(Side, Side, 96, 96, PixelFormats.Bgr32, null, pixels, Side * 4);
        soft.Freeze();
        return soft;
    }
}

/// <summary>
/// Shows a cover behind the desktop icons, in windows of its own over the user's wallpaper. That setting is never touched, so
/// however the app ends, there is nothing to put back.
/// </summary>
sealed class Wallpaper
{
    const double Seconds = 1.2;   // to fade in or out, and from one song's cover to the next

    sealed record Hung(nint Host, Grid Panes, System.Drawing.Rectangle Place);

    readonly DispatcherTimer _timer = new(DispatcherPriority.Render);   // any lower, and it waits while the app window is busy drawing
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly List<Hung> _screens = [];
    BitmapSource? _picture;
    bool _on, _seen;
    double _shown, _last, _age;

    public Wallpaper() => _timer.Tick += (_, _) => Step();

    /// <summary>Puts a softened cover up, or takes the wallpaper down. No picture means none is known yet: what is up stays. To be called now and then, because Explorer can restart and screens can change.</summary>
    public void Show(BitmapSource? picture, bool on)
    {
        _on = on && (picture is not null || _on);
        if (!_on && _screens.Count == 0) return;
        if (_on && picture is not null && !ReferenceEquals(picture, _picture))
        {
            _picture = picture;
            foreach (var screen in _screens) Hang(screen);
        }
        var (layer, icons) = Layer();
        if (_on && !_screens.Select(screen => (screen.Place, IsWindow(screen.Host))).SequenceEqual(Places(layer).Select(place => (place, true)))) Open(layer);
        foreach (var screen in _screens) SetWindowPos(screen.Host, icons, 0, 0, 0, 0, 0x53);   // SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_SHOWWINDOW
        _seen = Seen();
        if (!_timer.IsEnabled) _last = _clock.Elapsed.TotalSeconds;
        _timer.Start();
    }

    void Step()
    {
        double now = _clock.Elapsed.TotalSeconds, dt = Math.Min(0.1, now - _last);
        double shown = Math.Clamp(_shown + (_on ? 1 : -1) * dt / Seconds, 0, 1);
        (_last, _age) = (now, _age + dt);
        if (shown != _shown) foreach (var screen in _screens) SetLayeredWindowAttributes(screen.Host, 0, Alpha(shown), 2);
        _shown = shown;
        if (shown == 0) Close();
        if (shown == 0 || (shown == 1 && !_seen)) { _timer.Stop(); return; }
        _timer.Interval = TimeSpan.FromMilliseconds(shown < 1 ? 15 : 65);   // fifteen a second is plenty for a sway this slow
        foreach (var screen in _screens)
            foreach (Pane pane in screen.Panes.Children) pane.Sway(_age);
    }

    static byte Alpha(double shown) => (byte)Math.Round(255 * shown * shown * (3 - 2 * shown));

    void Open(nint layer)
    {
        Close();
        foreach (var place in Places(layer))
        {
            // Windows only shows a layered window here, and WPF won't have its own made layered. So WPF draws inside a plain one.
            nint host = CreateWindowEx(0x08080024, "STATIC", "", 0x42000000, place.X, place.Y, place.Width, place.Height, layer, 0, 0, 0);   // WS_EX_LAYERED | NOACTIVATE | TRANSPARENT | NOPARENTNOTIFY, WS_CHILD | CLIPCHILDREN
            if (host == 0) continue;
            SetLayeredWindowAttributes(host, 0, Alpha(_shown), 2);
            var inside = new HwndSource(new HwndSourceParameters("WordGlow wallpaper", place.Width, place.Height) { ParentWindow = host, WindowStyle = 0x50000000, PositionX = 0, PositionY = 0 });   // WS_CHILD | WS_VISIBLE
            var screen = new Hung(host, new Grid { LayoutTransform = new MatrixTransform(inside.CompositionTarget.TransformFromDevice) }, place);   // sizes in it are in screen pixels
            inside.RootVisual = screen.Panes;
            _screens.Add(screen);
            Hang(screen);
        }
    }

    void Close()
    {
        foreach (var screen in _screens) DestroyWindow(screen.Host);   // and the one inside it
        _screens.Clear();
    }

    /// <summary>Puts the current cover up on a screen. It melts in over the one before.</summary>
    void Hang(Hung screen)
    {
        var pane = new Pane(_picture!, screen.Place.Width, screen.Place.Height, screen.Panes.LayoutTransform.Value.M11);
        screen.Panes.Children.Add(pane);
        if (screen.Panes.Children.Count == 1) return;
        var melt = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(Seconds));
        melt.Completed += (_, _) => { if (screen.Panes.Children.IndexOf(pane) is int below and > 0) screen.Panes.Children.RemoveRange(0, below); };
        pane.BeginAnimation(UIElement.OpacityProperty, melt);
    }

    /// <summary>Where the screens are on Explorer's layer.</summary>
    static IEnumerable<System.Drawing.Rectangle> Places(nint layer)
    {
        if (layer == 0 || !GetWindowRect(layer, out var box)) yield break;
        foreach (var screen in System.Windows.Forms.Screen.AllScreens)
        {
            var place = screen.Bounds;
            place.Offset((int)Program.Aside - box.Left, -box.Top);
            yield return place;
        }
    }

    /// <summary>Whether any of the desktop is in sight, going by a few points on every screen. When windows hide it all, nothing has to move.</summary>
    static bool Seen()
    {
        const int Across = 12, Down = 8;
        var kind = new StringBuilder(16);
        foreach (var screen in System.Windows.Forms.Screen.AllScreens)
            for (int i = 0; i < Across * Down; i++)
            {
                GetClassName(At(new Point(screen.Bounds.X + screen.Bounds.Width * (i % Across + 0.5) / Across, screen.Bounds.Y + screen.Bounds.Height * (i / Across + 0.5) / Down)), kind, kind.Capacity);
                if (kind.ToString() is "Progman" or "WorkerW") return true;
            }
        return false;
    }

    /// <summary>The window in sight at a point of the screen, in pixels. Those that let clicks through, like our own lyrics and glow, don't count.</summary>
    internal static nint At(Point point) => GetAncestor(WindowFromPoint(new Spot { X = (int)point.X, Y = (int)point.Y }), 2);   // GA_ROOT

    /// <summary>Explorer's window behind the desktop icons, and the one with the icons if that is in there too.</summary>
    static (nint Layer, nint Icons) Layer()
    {
        nint desktop = FindWindow("Progman", null), icons = FindWindowEx(desktop, 0, "SHELLDLL_DefView", null);
        if (desktop == 0) return default;
        if ((GetWindowLong(desktop, -20) & 0x200000) != 0) return (desktop, icons);   // WS_EX_NOREDIRECTIONBITMAP: since Windows 11 24H2, icons and wallpaper are layers of one window
        for (int tries = 0; tries < 2; tries++)
        {
            for (nint window = 0; (window = FindWindowEx(0, window, "WorkerW", null)) != 0;)
                if (FindWindowEx(window, 0, "SHELLDLL_DefView", null) != 0) return (FindWindowEx(0, window, "WorkerW", null), 0);
            SendMessageTimeout(desktop, 0x52C, 0xD, 1, 0, 1000, out _);   // before that, this has Explorer give the icons a window of their own, with one for the wallpaper behind it
        }
        return default;
    }

    [StructLayout(LayoutKind.Sequential)] struct Box { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct Spot { public int X, Y; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindow(string kind, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowEx(nint parent, nint after, string kind, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint CreateWindowEx(uint extended, string kind, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint module, nint data);
    [DllImport("user32.dll")] static extern nint SendMessageTimeout(nint window, uint message, nint w, nint l, uint flags, uint wait, out nint result);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint window, out Box box);
    [DllImport("user32.dll")] static extern nint WindowFromPoint(Spot spot);
    [DllImport("user32.dll")] static extern nint GetAncestor(nint window, uint which);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(nint window, StringBuilder name, int size);
    [DllImport("user32.dll")] static extern int GetWindowLong(nint window, int index);
    [DllImport("user32.dll")] static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll")] static extern bool IsWindow(nint window);
}

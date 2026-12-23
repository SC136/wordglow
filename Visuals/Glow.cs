using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WordGlow;

/// <summary>
/// The light along the edges of a screen. It is painted as one small picture and then stretched: a strip for each edge, clockwise
/// from the top left corner, with the picture's columns running along the edge and its rows inwards.
/// </summary>
sealed class Rim
{
    const int Across = 96, Down = 60;   // columns for a long edge and a short one
    public const int Columns = 2 * (Across + Down), Rows = 64;
    const double Reach = 170;           // how far in the light goes, in WPF's units
    const double Deep = Reach / Rows;
    const double Start = (Across + Down + Across / 2.0) / Columns;   // where beats start: in the middle of the bottom edge

    readonly (double L, double A, double B)[] _colours = new (double, double, double)[Columns];
    (double X, double Y, double L, double A, double B, double Weight)[] _lights = [];
    IReadOnlyList<Blob>? _field;
    double _age;

    /// <summary>The picture, as premultiplied BGRA.</summary>
    public int[] Pixels { get; } = new int[Columns * Rows];

    /// <summary>A beat for when there is no music, that many seconds ago.</summary>
    public static double Tap(double ago)
    {
        double raw = (Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency - ago) % 0.6;
        double since = raw < 0 ? raw + 0.6 : raw;
        return Math.Min(since / 0.05, Math.Exp(-(since - 0.05) / 0.17));
    }

    /// <summary>Draws one frame. Beat: how hard the music hit so many seconds ago, 0 to 1. A new palette melts in.</summary>
    public void Paint(Palette palette, double dt, Func<double, double> beat, double strength)
    {
        _age += dt;
        double melt = _field is null ? 1 : 1 - Math.Exp(-dt * 3);
        if (!ReferenceEquals(palette.Field, _field))
        {
            _field = palette.Field;
            _lights = [.. palette.Field.Append(new(palette.Accent, 0.2, 0)).Append(new(palette.Second, 0.8, 1)).Select(blob =>
            {
                var (light, vivid) = Palette.Shine(blob.Color);
                var (l, a, b) = Backdrop.ToLab(light);
                return (blob.X, blob.Y, l, a, b, 0.04 + vivid * vivid);
            })];
        }
        for (int i = 0; i < Columns; i++)
        {
            double along = (i + 0.5) / Columns, turn = 2 * Math.PI * along;
            ref var c = ref _colours[i];
            var to = ColourAt(along + _age / 70);
            c = (c.L + (to.L - c.L) * melt, c.A + (to.A - c.A) * melt, c.B + (to.B - c.B) * melt);

            // Slow swells drift along the edge, from nearly dark to bright.
            double swell = Smooth(0.5 + 0.28 * Math.Sin(3 * turn - 0.55 * _age) + 0.2 * Math.Sin(5 * turn + 0.4 * _age + 1) + 0.12 * Math.Sin(9 * turn - 0.9 * _age + 2));
            double away = Math.Abs(along - Start);
            double hit = beat(0.6 * Math.Min(away, 1 - away));   // it runs up both sides and meets at the top
            double thick = 1 + 7 * swell + hit * (3 + 15 * swell), spill = 14 + 38 * swell + hit * (18 + 46 * swell);
            double solid = 0.92 * Math.Min(1, 0.3 + 0.7 * swell + 0.5 * hit), soft = 0.12 + 0.46 * swell + hit * (0.18 + 0.2 * swell), white = 0.3 + 0.55 * hit;
            double fall = Math.Exp(-Deep / spill), cool = Math.Exp(-Deep / (2.5 + 0.25 * thick));
            int body = Backdrop.FromLab(c.L, c.A, c.B), hot = Backdrop.FromLab(c.L + (1 - c.L) * 0.75, c.A * 0.35, c.B * 0.35);
            for (int row = 0; row < Rows; row++)
            {
                double y = Math.Max(0, row - 0.5) * Deep;   // the first row lies just off the screen, or the edge itself would be half dark
                double alpha = strength * (1 - (1 - solid * (1 - Smooth((y - thick * 0.5) / (5 + thick)))) * (1 - soft * (1 - Smooth(y / Reach))));
                int Part(int shift) => (int)(alpha * ((body >> shift & 255) * (1 - white) + (hot >> shift & 255) * white) + 0.5) << shift;
                Pixels[row * Columns + i] = (int)(alpha * 255 + 0.5) << 24 | Part(16) | Part(8) | Part(0);
                if (alpha < 0.002)   // and from here on inwards it is dark
                {
                    while (++row < Rows) Pixels[row * Columns + i] = 0;
                    break;
                }
                soft *= row == 0 ? Math.Sqrt(fall) : fall;
                white *= row == 0 ? Math.Sqrt(cool) : cool;
            }
        }
    }

    static double Smooth(double x) { x = Math.Clamp(x, 0, 1); return x * x * (3 - 2 * x); }

    /// <summary>The palette's colour at a point of the edge, 0 to 1 all the way round. Like the cover's own colours there, but as light.</summary>
    (double L, double A, double B) ColourAt(double along)
    {
        double p = along % 1 * Columns;
        var (x, y) = p < Across ? (p / Across, 0) : (p -= Across) < Down ? (1, p / Down) : (p -= Down) < Across ? (1 - p / Across, 1) : (0d, 1 - (p - Across) / Down);
        double l = 0, a = 0, b = 0, total = 0;
        foreach (var light in _lights)
        {
            double dx = x - light.X, dy = y - light.Y, d = dx * dx + dy * dy + 0.03, w = light.Weight / (d * d);
            l += light.L * w; a += light.A * w; b += light.B * w; total += w;
        }
        return (l / total, a / total, b / total);
    }

    /// <summary>Which part of the picture belongs to an edge (0 to 3), and how that goes onto a screen of a size, at a scale.</summary>
    public static (Rect Part, Matrix Place) Edge(int edge, double width, double height, double scale)
    {
        int first = edge / 2 * (Across + Down) + edge % 2 * Across, count = edge % 2 == 0 ? Across : Down;
        double along = (edge % 2 == 0 ? width : height) / count, deep = Reach * scale / Rows;
        var place = new Matrix(along, 0, 0, deep, -first * along, -deep);
        place.Rotate(90 * edge);
        place.Translate(edge is 1 or 2 ? width : 0, edge is 2 or 3 ? height : 0);
        return (new Rect(first, 0, count, Rows), place);
    }
}

/// <summary>The light round a drawing of a screen, for the small desktop and the app window border.</summary>
sealed class RimView : FrameworkElement
{
    readonly WriteableBitmap _bitmap = new(Rim.Columns, Rim.Rows, 96, 96, PixelFormats.Pbgra32, null);
    readonly Rim _rim = new();

    public double Scale { get; set; } = 1;
    public double Strength { get; set; } = 1;

    public void Paint(Palette palette, double dt, Func<double, double> beat)
    {
        _rim.Paint(palette, dt, beat, Math.Clamp(Strength, 0, 1));
        _bitmap.WritePixels(new Int32Rect(0, 0, Rim.Columns, Rim.Rows), _rim.Pixels, Rim.Columns * 4, 0);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth > 0 ? ActualWidth : Width, h = ActualHeight > 0 ? ActualHeight : Height;
        if (double.IsNaN(w) || double.IsNaN(h) || w <= 0 || h <= 0) return;
        for (int edge = 0; edge < 4; edge++)
        {
            var (part, place) = Rim.Edge(edge, w, h, Scale);
            dc.PushTransform(new MatrixTransform(place));
            dc.PushClip(new RectangleGeometry(part));
            dc.DrawImage(_bitmap, new Rect(0, 0, Rim.Columns, Rim.Rows));
            dc.Pop();
            dc.Pop();
        }
    }
}

/// <summary>
/// Follows the beat in the sound the PC plays. It reads what goes to the speakers, never the microphone, and keeps nothing but how
/// hard the bass hit in the last second.
/// </summary>
sealed class Sound
{
    const double Step = 0.01;   // seconds from one level to the next
    readonly double[] _levels = new double[128];
    float[] _samples = [];
    IAudioClient? _client;
    IAudioCaptureClient? _capture;
    string _device = "";
    int _at, _channels, _rate, _count;
    double _low, _lower, _energy, _loudest, _usual, _peak, _level, _sinceCheck = double.MaxValue, _silent;

    /// <summary>How hard the bass hit so many seconds ago, 0 to 1. It fades from one beat to the next.</summary>
    public double Beat(double ago)
    {
        int at = Volatile.Read(ref _at);
        int steps = (int)(ago / Step);
        double part = ago / Step - steps;
        return _levels[at - steps & 127] * (1 - part) + _levels[at - steps - 1 & 127] * part;
    }

    /// <summary>Takes in what has played since the last call, dt seconds ago.</summary>
    public void Listen(double dt)
    {
        _silent += dt;
        try
        {
            if ((_sinceCheck += dt) > 2)
            {
                _sinceCheck = 0;
                Open();
            }
            while (_capture is not null)
            {
                _capture.GetNextPacketSize(out int frames);
                if (frames == 0) break;
                _capture.GetBuffer(out nint data, out frames, out int flags, 0, 0);
                int count = frames * _channels;
                if (_samples.Length < count) _samples = new float[count];
                if ((flags & 2) != 0) Array.Clear(_samples);   // AUDCLNT_BUFFERFLAGS_SILENT: the data means nothing
                else Marshal.Copy(data, _samples, 0, count);
                _capture.ReleaseBuffer(frames);
                Hear(_samples.AsSpan(0, count), _channels, _rate);
                _silent = 0;
            }
        }
        catch (Exception)   // the headphones were unplugged, or there is no sound device: look again in a moment
        {
            Close();
        }
        // Windows hands over nothing at all while nothing plays.
        if (_silent > 0.06) for (; _silent > 0.06; _silent -= Step) Push(0);
    }

    internal void Hear(ReadOnlySpan<float> samples, int channels, int rate)
    {
        double pass = 1 - Math.Exp(-2 * Math.PI * 130 / rate);   // keeps what is below about 130 Hz: kick drum and bass
        for (int i = 0; i + channels <= samples.Length; i += channels)
        {
            _low += (samples[i] + samples[i + channels - 1] - _low) * pass;
            _lower += (_low - _lower) * pass;
            _energy += _lower * _lower;
            if (++_count < rate * Step) continue;
            Push(Math.Sqrt(_energy / _count));
            (_energy, _count) = (0, 0);
        }
    }

    /// <summary>Adds a level. Loud or quiet, a song's own loudest bass of the last few seconds counts as full; and only what stands out from the usual is a beat.</summary>
    void Push(double bass)
    {
        _loudest = Math.Max(Math.Max(bass, 0.002), _loudest * 0.9985);
        double part = bass / _loudest;
        _usual += (part - _usual) * 0.02;
        _peak = Math.Max(Math.Clamp((part - 0.95 * _usual - 0.1) / 0.4, 0, 1), _peak * 0.945);
        _level += Math.Min(_peak - _level, 0.22);   // a beat takes a few steps to rise, so its front is soft
        int next = (_at + 1) & 127;
        _levels[next] = _level;
        Volatile.Write(ref _at, next);
    }

    /// <summary>Opens whatever plays the sound now, unless that is open already.</summary>
    void Open()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        IMMDevice? device = null;
        nint format = 0;
        try
        {
            enumerator.GetDefaultAudioEndpoint(0, 1, out device);   // eRender, eMultimedia
            device.GetId(out string id);
            if (_capture is not null && id == _device) return;
            Close();
            device.Activate(typeof(IAudioClient).GUID, 23, 0, out object client);   // CLSCTX_ALL
            _client = (IAudioClient)client;
            _client.GetMixFormat(out format);
            (_channels, _rate) = (Marshal.ReadInt16(format, 2), Marshal.ReadInt32(format, 4));
            bool floats = Marshal.ReadInt16(format, 14) == 32;
            _client.Initialize(0, 0x20000, 2_000_000, 0, format, 0);   // shared, AUDCLNT_STREAMFLAGS_LOOPBACK, 0.2 seconds
            if (!floats) { Close(); return; }   // never seen: Windows mixes in floats
            _client.GetService(typeof(IAudioCaptureClient).GUID, out object capture);
            _client.Start();
            (_capture, _device) = ((IAudioCaptureClient)capture, id);
        }
        finally
        {
            if (format != 0) Marshal.FreeCoTaskMem(format);
            if (device is not null) Marshal.FinalReleaseComObject(device);
            Marshal.FinalReleaseComObject(enumerator);
        }
    }

    public void Close()
    {
        if (_capture is not null) Marshal.FinalReleaseComObject(_capture);
        if (_client is not null) Marshal.FinalReleaseComObject(_client);   // ends the stream
        (_capture, _client) = (null, null);
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator;
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator { void _0(); void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice { void Activate(in Guid kind, int context, nint options, [MarshalAs(UnmanagedType.Interface)] out object made); void _1(); void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id); }
    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient { void Initialize(int mode, int flags, long buffer, long period, nint format, nint session); void _1(); void _2(); void _3(); void _4(); void GetMixFormat(out nint format); void _6(); void Start(); void Stop(); void _9(); void _10(); void GetService(in Guid kind, [MarshalAs(UnmanagedType.Interface)] out object service); }
    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient { void GetBuffer(out nint data, out int frames, out int flags, nint position, nint time); void ReleaseBuffer(int frames); void GetNextPacketSize(out int frames); }
}

/// <summary>
/// Light round every screen that moves with the music, over everything else and out of the way of the mouse. It has a thread to
/// itself, so nothing the app does makes it stutter, and the graphics card does the stretching.
/// </summary>
sealed class Glow(bool demo)
{
    const double Seconds = 0.8;   // to fade in or out

    readonly Sound _sound = new();
    volatile Palette? _palette;
    volatile bool _on;
    volatile nint[] _windows = [];
    volatile nint _lyrics;
    float _brightness = 0.9f;
    float _reach = 1.0f;
    Thread? _thread;
    DateTime _started;

    /// <summary>How hard the music hit so many seconds ago, 0 to 1. Without music, a made-up beat.</summary>
    public double Beat(double ago) => demo || _windows.Length == 0 ? Rim.Tap(ago) : _sound.Beat(ago);

    /// <summary>Lights up in a palette, or goes out. Keeps running on its own thread even while the app window is minimised or in the tray.</summary>
    public void Show(Palette? palette, bool on, nint lyrics, double brightness = 0.9, double reach = 1.0)
    {
        _lyrics = lyrics;
        _palette = palette ?? _palette;
        Volatile.Write(ref _brightness, (float)Math.Clamp(brightness, 0.05, 1.0));
        Volatile.Write(ref _reach, (float)Math.Clamp(reach, 0.3, 1.8));
        _on = on && !FullScreen() && (palette is not null || _on);
        if (_on && _thread is not { IsAlive: true } && DateTime.Now - _started > TimeSpan.FromSeconds(3))
        {
            _started = DateTime.Now;
            _thread = new Thread(Run) { IsBackground = true, Name = "Edge glow" };
            _thread.Start();
        }
        var windows = _windows;
        if (lyrics == 0 || !windows.Any(BehindTaskbar)) return;
        SetWindowPos(lyrics, -1, 0, 0, 0, 0, 0x13);   // HWND_TOPMOST; SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE
        foreach (nint window in windows) SetWindowPos(window, lyrics, 0, 0, 0, 0, 0x4013);   // under the words; and SWP_ASYNCWINDOWPOS
    }

    /// <summary>Whether a game, film or slide show has the whole screen, or the PC is locked.</summary>
    internal static bool FullScreen() => SHQueryUserNotificationState(out int state) == 0 && state is > 0 and < 5;   // QUNS_NOT_PRESENT, BUSY, RUNNING_D3D_FULL_SCREEN, PRESENTATION_MODE

    static bool BehindTaskbar(nint window)
    {
        var kind = new StringBuilder(32);
        while ((window = GetWindow(window, 3)) != 0)   // GW_HWNDPREV: the next one in front
            if (GetClassName(window, kind, kind.Capacity) > 0 && kind.ToString() is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return true;
        return false;
    }

    static System.Drawing.Rectangle[] Screens() => [.. System.Windows.Forms.Screen.AllScreens.Select(screen => screen.Bounds)];

    /// <summary>From fading in to having faded out. When a screen comes or goes, or the graphics driver restarts, this ends early and Show starts it afresh.</summary>
    void Run()
    {
        var windows = new List<nint>();
        var made = new List<object>();
        nint d3d = 0, dxgi = 0, context = 0;
        IDevice? device = null;
        try
        {
            Marshal.ThrowExceptionForHR(D3D11CreateDevice(0, 1, 0, 0x28, 0, 0, 7, out d3d, out _, out context));   // D3D_DRIVER_TYPE_HARDWARE; BGRA_SUPPORT, and PREVENT_INTERNAL_THREADING_OPTIMIZATIONS, or the driver starts 16 threads; D3D11_SDK_VERSION
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(d3d, new Guid("54EC77FA-1377-44E6-8C32-88FD5F44C84C"), out dxgi));   // IDXGIDevice
            Marshal.ThrowExceptionForHR(DCompositionCreateDevice(dxgi, typeof(IDevice).GUID, out device));
            device.CreateSurface(Rim.Columns, Rim.Rows, 87, 1, out var surface);   // DXGI_FORMAT_B8G8R8A8_UNORM, DXGI_ALPHA_MODE_PREMULTIPLIED
            made.Add(surface);
            var screens = Screens();
            var edgeVisuals = new List<(IVisual Visual, int Edge, int Width, int Height, double Dpi)>();
            double activeReach = Volatile.Read(ref _reach);
            foreach (var screen in screens)
            {
                nint window = CreateWindowEx(0x082800A8, "STATIC", "WordGlow edge glow", 0x80000000, screen.X + (int)Program.Aside, screen.Y, screen.Width, screen.Height, 0, 0, 0, 0);   // WS_EX_NOACTIVATE | NOREDIRECTIONBITMAP | LAYERED | TOOLWINDOW | TRANSPARENT | TOPMOST, WS_POPUP
                windows.Add(window);
                SetProp(window, "NonRudeHWND", 1);   // or Windows takes it for a full-screen app: it would hold back notifications and a taskbar that hides itself
                SetLayeredWindowAttributes(window, 0, 255, 2);
                device.CreateTargetForHwnd(window, true, out var target);
                device.CreateVisual(out var root);
                target.SetRoot(root);
                made.AddRange([target, root]);
                double dpi = GetDpiForWindow(window) / 96.0;
                for (int edge = 0; edge < 4; edge++)
                {
                    var (part, place) = Rim.Edge(edge, screen.Width, screen.Height, dpi * activeReach);
                    device.CreateVisual(out var visual);
                    visual.SetContent(surface);
                    visual.SetBitmapInterpolationMode(1);   // linear
                    visual.SetTransform(new() { M11 = (float)place.M11, M12 = (float)place.M12, M21 = (float)place.M21, M22 = (float)place.M22, M31 = (float)place.OffsetX, M32 = (float)place.OffsetY });
                    visual.SetClip(new() { Left = (float)part.Left, Top = 0, Right = (float)part.Right, Bottom = Rim.Rows });
                    root.AddVisual(visual, false, null);
                    made.Add(visual);
                    edgeVisuals.Add((visual, edge, screen.Width, screen.Height, dpi));
                }
                SetWindowPos(window, _lyrics, 0, 0, 0, 0, 0x53);   // under the words; SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_SHOWWINDOW
            }
            _windows = [.. windows];

            var update = Marshal.GetDelegateForFunctionPointer<UpdateSubresource>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(context), 48 * nint.Size));   // the one method of ID3D11DeviceContext this needs
            var rim = new Rim();
            var clock = Stopwatch.StartNew();
            double last = 0, strength = 0, sinceCheck = 0;
            while (true)
            {
                double before = clock.Elapsed.TotalSeconds;
                DwmFlush();   // until the next time the screen is drawn
                while (PeekMessage(out var message, 0, 0, 0, 1)) DispatchMessage(message);
                double now = clock.Elapsed.TotalSeconds, dt = Math.Min(0.1, now - last);
                if (now - before < 0.0005) Thread.Sleep(2);   // it doesn't wait when nothing is drawn, as when the screen is off
                if (dt < 0.0125) continue;   // at most about 70 times a second, also on fast screens
                last = now;
                strength = Math.Clamp(strength + (_on ? dt : -dt) / Seconds, 0, 1);
                if (strength == 0) return;
                if ((sinceCheck += dt) > 0.5)
                {
                    sinceCheck = 0;
                    if (!Screens().SequenceEqual(screens)) return;
                }
                double wantReach = Volatile.Read(ref _reach);
                if (Math.Abs(wantReach - activeReach) > 0.005)
                {
                    activeReach = wantReach;
                    foreach (var (visual, edge, sw, sh, dpi) in edgeVisuals)
                    {
                        var (_, place) = Rim.Edge(edge, sw, sh, dpi * activeReach);
                        visual.SetTransform(new() { M11 = (float)place.M11, M12 = (float)place.M12, M21 = (float)place.M21, M22 = (float)place.M22, M31 = (float)place.OffsetX, M32 = (float)place.OffsetY });
                    }
                }
                if (!demo) _sound.Listen(dt);
                double effective = strength * strength * (3 - 2 * strength) * Volatile.Read(ref _brightness);
                rim.Paint(_palette!, dt, Beat, effective);
                surface.BeginDraw(0, new Guid("6F15AAF2-D208-4E89-9AB4-489535D34F9C"), out nint texture, out var at);   // ID3D11Texture2D
                update(context, texture, 0, new() { Left = at.X, Top = at.Y, Right = at.X + Rim.Columns, Bottom = at.Y + Rim.Rows, Back = 1 }, rim.Pixels, Rim.Columns * 4, 0);
                Marshal.Release(texture);
                surface.EndDraw();
                device.Commit();
            }
        }
        catch (Exception)   // whatever is wrong with the graphics, it is only decoration
        {
        }
        finally
        {
            _windows = [];
            _sound.Close();
            foreach (nint window in windows) DestroyWindow(window);
            foreach (object thing in made) Marshal.FinalReleaseComObject(thing);
            try { device?.Commit(); } catch (COMException) { }   // only now does Windows let go of them, and of the graphics driver's threads and memory
            if (device is not null) Marshal.FinalReleaseComObject(device);
            foreach (nint thing in new[] { context, dxgi, d3d }) if (thing != 0) Marshal.Release(thing);
        }
    }

    [StructLayout(LayoutKind.Sequential)] struct Spot { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct Area { public float Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct Box { public int Left, Top, Front, Right, Bottom, Back; }
    [StructLayout(LayoutKind.Sequential)] struct Message { public nint Window; public uint Kind; public nint W, L; public uint Time; public Spot At; public uint Private; }
    delegate void UpdateSubresource(nint context, nint texture, uint part, in Box box, int[] pixels, int rowBytes, int depthBytes);

    [ComImport, Guid("C37EA93A-E7AA-450D-B16F-9746CB0407F3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice { void Commit(); void _1(); void _2(); void CreateTargetForHwnd(nint window, bool topmost, out ITarget target); void CreateVisual(out IVisual visual); void CreateSurface(int width, int height, int format, int alpha, out ISurface surface); }
    [ComImport, Guid("EACDD04C-117E-4E17-88F4-D1B12B0E3D89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ITarget { void SetRoot(IVisual visual); }
    [ComImport, Guid("4D93059D-097B-4651-9A60-F0F25116E2F3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVisual { void _0(); void _1(); void _2(); void _3(); void _4(); void SetTransform(in System.Numerics.Matrix3x2 matrix); void _6(); void _7(); void SetBitmapInterpolationMode(int mode); void _9(); void _10(); void SetClip(in Area area); void SetContent(ISurface content); void AddVisual(IVisual visual, bool above, IVisual? other); }
    [ComImport, Guid("BB8A4953-2C99-4F5A-96F5-4819027FA3AC"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISurface { void BeginDraw(nint part, in Guid kind, out nint texture, out Spot at); void EndDraw(); }

    [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(nint adapter, int kind, nint software, uint flags, nint levels, int count, int version, out nint device, out int level, out nint context);
    [DllImport("dcomp.dll")] static extern int DCompositionCreateDevice(nint dxgi, in Guid kind, out IDevice device);
    [DllImport("dwmapi.dll")] static extern int DwmFlush();
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint CreateWindowEx(uint extended, string kind, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint module, nint data);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetProp(nint window, string name, nint value);
    [DllImport("user32.dll")] static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll")] static extern nint GetWindow(nint window, uint which);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(nint window, StringBuilder name, int size);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(nint window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool PeekMessage(out Message message, nint window, uint first, uint last, uint remove);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint DispatchMessage(in Message message);
}

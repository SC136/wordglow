using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace WordGlow;

/// <summary>A style playing over its moving colours: the app window's whole background, and each of its tiles.</summary>
sealed class Stage : Grid
{
    readonly Canvas _looks = new();
    double _alpha, _age;

    public Backdrop Backdrop { get; }
    public LyricStyle? Look { get; private set; }

    public Stage(double pixelsPerDip)
    {
        ClipToBounds = true;
        Children.Add(Backdrop = new Backdrop(pixelsPerDip));
        Children.Add(_looks);
    }

    /// <summary>Puts a style on, ready to draw. The one before it fades out.</summary>
    public void Play(LyricStyle look)
    {
        if (Look is { } old)
        {
            var fade = new DoubleAnimation(0, TimeSpan.FromSeconds(0.25));
            fade.Completed += (_, _) => _looks.Children.Remove(old.Root);
            old.Root.BeginAnimation(OpacityProperty, fade);
        }
        Look = look;
        _alpha = 0;
        look.Root.Opacity = 0;
        _looks.Children.Add(look.Root);
    }

    /// <summary>Draws one frame at song time t. Without lines, the words fade out and only the colours move.</summary>
    public void Step(IReadOnlyList<Line>? lines, double t, double dt)
    {
        if (Look is null) return;
        _age += dt;
        _alpha = Overlay.Step(Look, lines, t, dt, _alpha);
        Backdrop.Paint(Look.Colours, Look.Gloom, _age, dt);
    }
}

/// <summary>A screen in small, wallpaper and all. The lyrics play on the one they are for, where they will be and as big.</summary>
sealed class Miniature : Border
{
    readonly Canvas _screen;
    readonly Rect _work;   // what the taskbar leaves of the screen
    readonly double _scale, _pixelsPerDip;
    LyricStyle? _look;
    Palette _colours = Palette.Neutral;
    Pane? _pane;
    RimView? _rim;
    Func<double, double>? _beat;
    double _alpha, _age;

    public Miniature(Display display, Size size, double pixelsPerDip, Brush wallpaper)
    {
        double units = 1 / display.Scale;   // everything on it is laid out in WPF's units, as on the screen itself
        _work = new Rect((display.Work.X - display.Bounds.X) * units, (display.Work.Y - display.Bounds.Y) * units, display.Work.Width * units, display.Work.Height * units);
        _screen = new Canvas { Width = display.Bounds.Width * units, Height = display.Bounds.Height * units };
        _scale = size.Width / _screen.Width;
        _pixelsPerDip = pixelsPerDip;
        (Width, Height) = (size.Width, size.Height);
        Background = wallpaper;
        Clip = new RectangleGeometry(new Rect(0, 0, Width, Height), 9, 9);
        _screen.LayoutTransform = new ScaleTransform(_scale, Height / _screen.Height);
        Child = _screen;
    }

    /// <summary>
    /// Dresses the screen up: with the song's cover if there is one for the wallpaper, light in a style's colours round the edges if
    /// there is a beat for it, and the style itself if the lyrics are for this screen.
    /// </summary>
    public void Play(LyricStyle look, double scale, bool here, BitmapSource? glazed, Func<double, double>? beat)
    {
        _screen.Children.Clear();
        _pane = glazed is null ? null : new Pane(glazed, _screen.Width, _screen.Height, _scale);
        if (_pane is not null) _screen.Children.Add(_pane);
        if (_work.Bottom < _screen.Height)
        {
            var taskbar = new System.Windows.Shapes.Rectangle { Width = _screen.Width, Height = _screen.Height - _work.Bottom, Fill = new SolidColorBrush(Color.FromArgb(0xC8, 0x14, 0x14, 0x18)) };
            Canvas.SetTop(taskbar, _work.Bottom);
            _screen.Children.Add(taskbar);
        }
        _rim = (_beat = beat) is null ? null : new RimView { Width = _screen.Width, Height = _screen.Height };
        if (_rim is not null) _screen.Children.Add(_rim);
        _colours = look.Colours;
        _look = here ? look : null;
        if (!here) return;
        var spot = Overlay.Spot(look, scale, _work);
        look.RenderScale = _pixelsPerDip * _scale;
        look.Fit(spot.Size);
        Canvas.SetLeft(look.Root, spot.Left);
        Canvas.SetTop(look.Root, spot.Top);
        _screen.Children.Add(look.Root);
    }

    public void Step(IReadOnlyList<Line> lines, double t, double dt)
    {
        if (_look is not null) _alpha = Overlay.Step(_look, lines, t, dt, _alpha);
        _pane?.Sway(_age += dt);
        _rim?.Paint(_colours, dt, _beat!);
    }

    /// <summary>The desktop picture, or a plain dark one when there is none or it can't be read.</summary>
    internal static Brush Wallpaper()
    {
        try
        {
            var path = new StringBuilder(260);
            if (SystemParametersInfo(0x73, path.Capacity, path, 0) && path.Length > 0)   // SPI_GETDESKWALLPAPER
            {
                var picture = new BitmapImage();
                picture.BeginInit();
                picture.UriSource = new Uri(path.ToString());
                picture.DecodePixelWidth = 640;
                picture.CacheOption = BitmapCacheOption.OnLoad;   // or the file stays locked
                picture.EndInit();
                return new ImageBrush(picture) { Stretch = Stretch.UniformToFill };
            }
        }
        catch (Exception)   // whatever is wrong with the picture, it is only decoration here
        {
        }
        return new LinearGradientBrush(Color.FromRgb(0x1C, 0x22, 0x3C), Color.FromRgb(0x3A, 0x26, 0x48), 60);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(int action, int size, StringBuilder value, int flags);
}

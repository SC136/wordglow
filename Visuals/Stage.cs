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
    public void Step(IReadOnlyList<Line>? lines, double t, double dt, double pulse = 0)
    {
        if (Look is null) return;
        _age += dt;
        Look.Pulse = pulse;
        _alpha = Overlay.Step(Look, lines, t, dt, _alpha);
        Backdrop.Paint(Look.Colours, Look.Gloom, _age, dt, pulse);
    }
}

/// <summary>The main screen in small, wallpaper and all, with the lyrics playing on it where they will be and as big.</summary>
sealed class Miniature : Border
{
    static readonly Size Screen = new(SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
    readonly Canvas _screen = new() { Width = Screen.Width, Height = Screen.Height };
    readonly double _scale, _pixelsPerDip;
    LyricStyle? _look;
    Pane? _pane;
    RimView? _rim;
    Func<double, double>? _beat;
    double _alpha, _age;

    public Miniature(double width, double pixelsPerDip)
    {
        _scale = width / Screen.Width;
        _pixelsPerDip = pixelsPerDip;
        Width = width;
        Height = Screen.Height * _scale;
        Background = Wallpaper();
        Clip = new RectangleGeometry(new Rect(0, 0, Width, Height), 10, 10);
        _screen.LayoutTransform = new ScaleTransform(_scale, _scale);
        Child = _screen;
    }

    /// <summary>Puts a style on, over the song's cover if there is one for the wallpaper, and with light round the edges if there is a beat for it.</summary>
    public void Play(LyricStyle look, double scale, BitmapSource? glazed, Func<double, double>? beat)
    {
        var spot = Overlay.Spot(look, scale, SystemParameters.WorkArea);
        look.RenderScale = _pixelsPerDip * _scale;
        look.Fit(spot.Size);
        Canvas.SetLeft(look.Root, spot.Left);
        Canvas.SetTop(look.Root, spot.Top);
        var bar = SystemParameters.WorkArea;
        _screen.Children.Clear();
        _pane = glazed is null ? null : new Pane(glazed, Screen.Width, Screen.Height, _scale);
        if (_pane is not null) _screen.Children.Add(_pane);
        if (bar.Bottom < Screen.Height)
        {
            var taskbar = new System.Windows.Shapes.Rectangle { Width = Screen.Width, Height = Screen.Height - bar.Bottom, Fill = new SolidColorBrush(Color.FromArgb(0xC8, 0x14, 0x14, 0x18)) };
            Canvas.SetTop(taskbar, bar.Bottom);
            _screen.Children.Add(taskbar);
        }
        _rim = (_beat = beat) is null ? null : new RimView { Width = Screen.Width, Height = Screen.Height };
        if (_rim is not null) _screen.Children.Add(_rim);
        _screen.Children.Add(look.Root);
        _look = look;
    }

    public void Step(IReadOnlyList<Line> lines, double t, double dt)
    {
        if (_look is not null) _alpha = Overlay.Step(_look, lines, t, dt, _alpha);
        _pane?.Sway(_age += dt);
        _rim?.Paint(_look!.Colours, dt, _beat!);
    }

    /// <summary>The desktop picture, or a plain dark one when there is none or it can't be read.</summary>
    static Brush Wallpaper()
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

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WordGlow;

/// <summary>Draws styles to image files, to check the look without music or a screen.</summary>
static class Shots
{
    const double Frame = 1 / 30.0;

    /// <summary>One frame at song time t, over a made-up desktop or on the app window's stage.</summary>
    public static void Snapshot(string path, LyricStyle look, IReadOnlyList<Line> lines, double t, double scale, bool stage)
    {
        var scene = Scene(look, scale, stage, out var backdrop);
        double alpha = 0;
        for (double s = Math.Max(0, t - 2.5); s < t + 1e-6; s += Frame) alpha = Overlay.Step(look, lines, s, Frame, alpha);   // so its motion has settled by t
        backdrop?.Paint(look.Colours, look.Gloom, t, Frame);
        Save(Render(scene, stage ? 1.25 : 1), path);
    }

    /// <summary>Frames from one song time to another as f00000.png and on: 30 a second for a preview video, or every so many of those to look over a movement.</summary>
    public static void Record(string folder, LyricStyle look, IReadOnlyList<Line> lines, double from, double to, bool stage, int every)
    {
        Directory.CreateDirectory(folder);
        var scene = Scene(look, 1, stage, out var backdrop);
        double alpha = 0;
        int n = 0;
        for (double s = from; s < to; s += Frame)
        {
            alpha = Overlay.Step(look, lines, s, Frame, alpha);
            backdrop?.Paint(look.Colours, look.Gloom, s, Frame);
            if (n++ % every == 0) Save(Render(scene, stage ? 1 : 2 / 3.0), Path.Combine(folder, $"f{(n - 1) / every:D5}.png"));
        }
    }

    static FrameworkElement Scene(LyricStyle look, double scale, bool stage, out Backdrop? backdrop)
    {
        backdrop = null;
        if (stage)
        {
            look.Place = Place.Middle;
            look.RenderScale = 1.25;
            look.Fit(new Size(1180, 760), new Thickness(30, 60, 30, 210));
            backdrop = new Backdrop(1.25);
            return new Grid { Width = 1180, Height = 760, Children = { backdrop, look.Root } };
        }
        const int Width = 1440, Height = 900, Taskbar = 48;
        var spot = Overlay.Spot(look, scale, new Rect(0, 0, Width, Height - Taskbar));
        look.RenderScale = 1;
        look.Fit(spot.Size);
        Canvas.SetLeft(look.Root, spot.Left);
        Canvas.SetTop(look.Root, spot.Top);
        return new Canvas { Width = Width, Height = Height, Background = Desktop(Width, Height, Taskbar), Children = { look.Root } };
    }

    /// <summary>A dark wallpaper with a bright app window on it, to judge the words against both.</summary>
    static Brush Desktop(int width, int height, int taskbar)
    {
        var drawing = new DrawingGroup { ClipGeometry = new RectangleGeometry(new Rect(0, 0, width, height)) };   // or the brush shrinks to fit the glows
        using (var dc = drawing.Open())
        {
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x10, 0x14, 0x2E), Color.FromRgb(0x2E, 0x1A, 0x40), 90), null, new Rect(0, 0, width, height));
            dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(0xC0, 0x35, 0x5C, 0xE0), Color.FromArgb(0, 0x35, 0x5C, 0xE0)), null, new Point(width * 0.22, height * 0.3), width * 0.5, height * 0.7);
            dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(0xA0, 0xF0, 0x80, 0x50), Color.FromArgb(0, 0xF0, 0x80, 0x50)), null, new Point(width * 0.85, height * 0.85), width * 0.45, height * 0.6);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0xF6, 0xF6, 0xF8)), null, new Rect(width * 0.52, height * 0.12, width * 0.4, height * 0.74), 8, 8);
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xF0, 0x1E, 0x1E, 0x24)), null, new Rect(0, height - taskbar, width, taskbar));
        }
        return new DrawingBrush(drawing);
    }

    /// <summary>Lays an element out and draws it at so many pixels per DIP.</summary>
    internal static BitmapSource Render(FrameworkElement scene, double scale)
    {
        scene.Measure(new Size(scene.Width, scene.Height));
        scene.Arrange(new Rect(0, 0, scene.Width, scene.Height));
        scene.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Round(scene.Width * scale), (int)Math.Round(scene.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(scene);
        bitmap.Freeze();
        return bitmap;
    }

    static void Save(BitmapSource bitmap, string path)
    {
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        png.Save(file);
    }
}

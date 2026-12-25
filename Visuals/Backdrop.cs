using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace WordGlow;

/// <summary>A palette's colours drifting into each other, with film grain on top: what the lyrics play over in the app window.</summary>
public sealed class Backdrop : Grid
{
    // The colours are worked out on a small grid and stretched: they are soft anyway, and it costs next to nothing.
    const int Columns = 96, Rows = 60;
    static readonly byte[] Gamma = [.. Enumerable.Range(0, 4096).Select(i => (byte)Math.Round(255 * (i / 4095.0 <= 0.0031308 ? 12.92 * i / 4095.0 : 1.055 * Math.Pow(i / 4095.0, 1 / 2.4) - 0.055)))];
    internal static readonly BitmapSource Noise = MakeNoise();

    readonly WriteableBitmap _bitmap = new(Columns, Rows, 96, 96, PixelFormats.Bgr32, null);
    readonly int[] _pixels = new int[Columns * Rows], _before = new int[Columns * Rows];
    readonly ImageBrush _grain;
    readonly Random _random = new(5);
    IReadOnlyList<Blob>? _field;
    double _changed = 1, _gloom = double.NaN, _grainAge, _waited = 1;

    public Backdrop(double pixelsPerDip)
    {
        var colours = new Image { Source = _bitmap, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(colours, BitmapScalingMode.HighQuality);
        double side = Noise.PixelWidth / pixelsPerDip * 1.25;   // a grain is just over one screen pixel
        _grain = new ImageBrush(Noise) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, side, side) };
        Children.Add(colours);
        Children.Add(new Rectangle { Fill = _grain, Opacity = Math.Min(1, 0.25 + 0.4 * pixelsPerDip) });   // bigger pixels make coarser grain, so less of it
    }

    /// <summary>What frosted glass would show of the colours behind it; the part is in fractions of the whole. Being a blur already, the small grid does.</summary>
    public Brush Glass(Rect part)
    {
        var glass = new ImageBrush(_bitmap) { Viewbox = part, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(glass, BitmapScalingMode.HighQuality);
        return glass;
    }

    /// <summary>Draws one frame. A new palette melts in; gloom (0–1) darkens the whole field, for styles that make their own light; pulse (0–1) adds a gentle beat swell.</summary>
    public void Paint(Palette palette, double gloom, double t, double dt, double pulse = 0)
    {
        _waited += dt;
        if (_waited < 0.03) return;   // 30 a second is plenty for colours this slow
        (dt, _waited) = (Math.Min(_waited, 0.5), 0);
        if (!ReferenceEquals(palette.Field, _field))
        {
            if (_field is not null) { Array.Copy(_pixels, _before, _pixels.Length); _changed = 0; }
            _field = palette.Field;
        }
        _gloom = double.IsNaN(_gloom) ? gloom : gloom + (_gloom - gloom) * Math.Exp(-dt * 5);
        _changed = Math.Min(1, _changed + dt / 0.7);
        Fill(_pixels, _field!, _gloom, t, Math.Clamp(pulse, 0, 1));
        if (_changed < 1)
        {
            int k = (int)(256 * _changed * _changed * (3 - 2 * _changed));
            for (int i = 0; i < _pixels.Length; i++)
            {
                int a = _before[i], b = _pixels[i];
                int rb = ((a & 0xFF00FF) * (256 - k) + (b & 0xFF00FF) * k) >>> 8 & 0xFF00FF, g = ((a & 0xFF00) * (256 - k) + (b & 0xFF00) * k) >>> 8 & 0xFF00;
                _pixels[i] = rb | g;
            }
        }
        _bitmap.WritePixels(new Int32Rect(0, 0, Columns, Rows), _pixels, Columns * 4, 0);
        _grainAge += dt;
        if (_grainAge < 0.09) return;
        _grainAge = 0;   // film grain jumps about a dozen times a second
        _grain.Viewport = new Rect(-_random.Next(200), -_random.Next(200), _grain.Viewport.Width, _grain.Viewport.Height);
    }

    /// <summary>A palette's colours as a small still picture.</summary>
    internal static BitmapSource Still(Palette palette)
    {
        var pixels = new int[Columns * Rows];
        Fill(pixels, palette.Field, 0, 0, 0);
        return BitmapSource.Create(Columns, Rows, 96, 96, PixelFormats.Bgr32, null, pixels, Columns * 4);
    }

    /// <summary>Colours the grid: each point takes the blobs near it, after the whole field is bent by slow waves so it flows like liquid.</summary>
    static void Fill(int[] pixels, IReadOnlyList<Blob> field, double gloom, double t, double pulse)
    {
        int n = field.Count;
        Span<(double X, double Y, double L, double A, double B, double Size)> blobs = stackalloc (double, double, double, double, double, double)[n];
        double drift = 0.09 + 0.03 * pulse;
        for (int i = 0; i < n; i++)
        {
            var (l, a, b) = ToLab(field[i].Color);
            blobs[i] = (field[i].X + drift * Math.Sin(t * 0.13 + i * 2.4), field[i].Y + drift * Math.Cos(t * 0.11 + i * 1.7), l, a, b, field[i].Size);
        }
        double light = 1 - gloom, lift = 1 + 0.14 * pulse;
        for (int row = 0, at = 0; row < Rows; row++)
        {
            double y = (row + 0.5) / Rows;
            double cy = y - 0.5;
            for (int column = 0; column < Columns; column++, at++)
            {
                double x = (column + 0.5) / Columns;
                double cx = x - 0.5;
                double u = x + 0.13 * Math.Sin(2.6 * y + 0.21 * t) + 0.05 * Math.Sin(5.7 * y - 0.17 * t + 2 * x);
                double v = y + 0.13 * Math.Sin(2.2 * x - 0.18 * t + 1.3) + 0.05 * Math.Sin(6.1 * x + 0.23 * t);
                double l = 0, a = 0, b = 0, total = 0;
                foreach (ref readonly var blob in blobs)
                {
                    double dx = u - blob.X, dy = (v - blob.Y) * 0.8, d = dx * dx + dy * dy + 0.012, w = blob.Size / (d * d);
                    l += blob.L * w; a += blob.A * w; b += blob.B * w; total += w;
                }
                // Soft corner vignette so centre lyrics read with extra depth and contrast.
                double r2 = cx * cx * 2.2 + cy * cy * 2.0;
                double vignette = 1 - Math.Clamp((r2 - 0.22) * 0.42, 0, 0.36);
                double shade = light * lift * vignette;
                pixels[at] = FromLab(l / total * shade, a / total * (light * Math.Sqrt(vignette)), b / total * (light * Math.Sqrt(vignette)));
            }
        }
    }

    // Colours are mixed in OKLab, where blue into orange passes through a clean rose instead of grey.
    internal static (double L, double A, double B) ToLab(Color c)
    {
        static double Linear(byte v) => v / 255.0 <= 0.04045 ? v / 255.0 / 12.92 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4);
        double r = Linear(c.R), g = Linear(c.G), b = Linear(c.B);
        double l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
        double m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
        double s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
        return (0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s, 1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s, 0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s);
    }

    internal static int FromLab(double lightness, double a, double b)
    {
        double l = lightness + 0.3963377774 * a + 0.2158037573 * b, m = lightness - 0.1055613458 * a - 0.0638541728 * b, s = lightness - 0.0894841775 * a - 1.2914855480 * b;
        l *= l * l; m *= m * m; s *= s * s;
        static int Byte(double linear) => Gamma[(int)(Math.Clamp(linear, 0, 1) * 4095)];
        return Byte(4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s) << 16
            | Byte(-1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s) << 8
            | Byte(-0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s);
    }

    /// <summary>A tile of black and white specks. It also hides the banding that smooth dark gradients show on screen.</summary>
    static BitmapSource MakeNoise()
    {
        const int Side = 256;
        var random = new Random(11);
        var pixels = new byte[Side * Side * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            double g = (random.NextDouble() + random.NextDouble() + random.NextDouble()) / 1.5 - 1;   // roughly bell-shaped, −1 to 1
            byte alpha = (byte)(Math.Abs(g) * 62), shade = g > 0 ? alpha : (byte)0;   // premultiplied
            pixels[i] = pixels[i + 1] = pixels[i + 2] = shade;
            pixels[i + 3] = alpha;
        }
        var noise = BitmapSource.Create(Side, Side, 96, 96, PixelFormats.Pbgra32, null, pixels, Side * 4);
        noise.Freeze();
        return noise;
    }
}

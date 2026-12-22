using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WordGlow;

/// <summary>One colour in the moving backdrop, and where it sits (0–1 across and down).</summary>
public readonly record struct Blob(Color Color, double X, double Y, double Size = 1);

/// <summary>The colours of a song or a style.</summary>
/// <param name="Accent">The word being sung, glows and blocks.</param>
/// <param name="Second">A contrasting partner for the accent.</param>
/// <param name="Text">Sung words: a pale tint that reads on the backdrop.</param>
/// <param name="Ink">Dark text that sits on the accent.</param>
/// <param name="Field">What the backdrop is made of.</param>
public sealed record Palette(Color Accent, Color Second, Color Text, Color Ink, IReadOnlyList<Blob> Field)
{
    /// <summary>For black-and-white covers.</summary>
    public static Palette Neutral { get; } = Of("#FFFFFF", "#B9BCC8", "#F4F4F6", "#141418",
        ("#0D0D11", 0.1, 0.1), ("#4A4C58", 0.8, 0.2), ("#1C1D24", 0.5, 0.6), ("#8A8C99", 0.95, 0.95), ("#121217", 0.1, 0.95));

    /// <summary>A palette from hex colours; the field is colours with their places.</summary>
    public static Palette Of(string accent, string second, string text, string ink, params (string Hex, double X, double Y)[] field) =>
        new(Hex(accent), Hex(second), Hex(text), Hex(ink), [.. field.Select(f => new Blob(Hex(f.Hex), f.X, f.Y))]);

    static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static Color Fade(Color c, double opacity) => Color.FromArgb((byte)Math.Round(255 * Math.Clamp(opacity, 0, 1)), c.R, c.G, c.B);

    public static Color Mix(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromRgb((byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));
    }

    /// <summary>A colour as it would be if it gave light, and how vivid it is, 0 to 1. Greys turn silver.</summary>
    public static (Color Light, double Vivid) Shine(Color c)
    {
        var (h, s, _) = ToHsl(c.R, c.G, c.B);
        return (Hsl(h, Math.Min(1, s * 1.3), 0.6 + 0.25 * Math.Max(0, 1 - s / 0.35)), s);
    }

    /// <summary>Colours from an album cover in any image format Windows can read.</summary>
    public static Palette FromArt(byte[] image)
    {
        const int Side = 48;
        var frame = BitmapFrame.Create(new MemoryStream(image), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        var small = new TransformedBitmap(frame, new ScaleTransform((double)Side / frame.PixelWidth, (double)Side / frame.PixelHeight));
        var bgra = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[bgra.PixelWidth * bgra.PixelHeight * 4];
        bgra.CopyPixels(pixels, bgra.PixelWidth * 4, 0);
        return FromPixels(pixels, bgra.PixelWidth);
    }

    /// <summary>
    /// The most vivid hue that covers a fair share of the image becomes the accent, the next one well away from it the second,
    /// and the backdrop keeps the image's own colours in their own places. Grey images get Neutral. Pixels are BGRA bytes.
    /// </summary>
    public static Palette FromPixels(byte[] bgra, int width)
    {
        const int Bins = 36;
        var weight = new double[Bins];
        var cos = new double[Bins];
        var sin = new double[Bins];
        var sat = new double[Bins];
        for (int i = 0; i + 3 < bgra.Length; i += 4)
        {
            if (bgra[i + 3] < 128) continue;
            var (h, s, l) = ToHsl(bgra[i + 2], bgra[i + 1], bgra[i]);
            double w = s * (1 - Math.Abs(l - 0.55) * 1.6);   // vivid mid-tones count most; near-black and near-white barely
            if (s < 0.2 || w <= 0) continue;
            int bin = (int)(h / (360.0 / Bins)) % Bins;
            weight[bin] += w;
            sat[bin] += s * w;
            cos[bin] += Math.Cos(h * Math.PI / 180) * w;
            sin[bin] += Math.Sin(h * Math.PI / 180) * w;
        }

        double Score(int b) => weight[b] + 0.5 * (weight[(b + 1) % Bins] + weight[(b + Bins - 1) % Bins]);
        (double Hue, double Saturation) Around(int best)
        {
            double x = 0, y = 0, total = 1e-9, saturation = 0;
            foreach (int b in new[] { (best + Bins - 1) % Bins, best, (best + 1) % Bins })
            {
                x += cos[b]; y += sin[b]; total += weight[b]; saturation += sat[b];
            }
            return ((Math.Atan2(y, x) * 180 / Math.PI + 360) % 360, saturation / total);
        }

        int first = Enumerable.Range(0, Bins).MaxBy(Score);
        if (Score(first) < bgra.Length / 4 * 0.03) return Neutral;   // barely any colour: a black-and-white cover
        var (hue, vivid) = Around(first);
        // Another colour of the cover, at least 50° round the wheel; a plain neighbour when the cover only has one.
        var others = Enumerable.Range(0, Bins).Where(b => Math.Min((b - first + Bins) % Bins, (first - b + Bins) % Bins) >= 5).ToList();
        int next = others.MaxBy(Score);
        double hue2 = Score(next) > Score(first) * 0.12 ? Around(next).Hue : hue + 42;

        return new Palette(
            Hsl(hue, Math.Clamp(vivid * 1.15, 0.6, 0.95), 0.66),
            Hsl(hue2, Math.Clamp(vivid, 0.55, 0.9), 0.62),
            Hsl(hue, 0.7, 0.94),
            Hsl(hue, 0.55, 0.1),
            Places(bgra, width));
    }

    /// <summary>The image as nine colours in a 3 × 3 grid, made richer and dark enough for pale text to read on.</summary>
    static Blob[] Places(byte[] bgra, int width)
    {
        const int Side = 3;
        var sum = new (double R, double G, double B, double W)[Side * Side];
        int count = bgra.Length / 4, height = Math.Max(1, count / width);
        for (int i = 0; i < count; i++)
        {
            byte b = bgra[4 * i], g = bgra[4 * i + 1], r = bgra[4 * i + 2];
            double w = 0.12 + Math.Pow(ToHsl(r, g, b).S, 2);   // vivid pixels outweigh the grey ones around them, or everything averages to mud
            ref var cell = ref sum[Math.Min(Side - 1, i / width * Side / height) * Side + i % width * Side / width];
            cell = (cell.R + r * w, cell.G + g * w, cell.B + b * w, cell.W + w);
        }
        return [.. sum.Select((c, i) =>
        {
            double w = Math.Max(c.W, 1e-9);
            var (h, s, l) = ToHsl((byte)(c.R / w), (byte)(c.G / w), (byte)(c.B / w));
            return new Blob(Hsl(h, Math.Min(0.9, s * 1.3), Math.Clamp(l * 0.85, 0.07, 0.46)), (i % Side + 0.5) / Side, (i / Side + 0.5) / Side);
        })];
    }

    static (double H, double S, double L) ToHsl(byte red, byte green, byte blue)
    {
        double r = red / 255.0, g = green / 255.0, b = blue / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min, l = (max + min) / 2;
        if (d < 1e-9) return (0, 0, l);
        double s = Math.Min(1, d / (1 - Math.Abs(2 * l - 1)));
        double h = max == r ? (g - b) / d : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return ((h * 60 + 360) % 360, s, l);
    }

    public static Color Hsl(double h, double s, double l)
    {
        double c = (1 - Math.Abs(2 * l - 1)) * s, hp = (h % 360 + 360) % 360 / 60, x = c * (1 - Math.Abs(hp % 2 - 1)), m = l - c / 2;
        var (r, g, b) = hp switch
        {
            < 1 => (c, x, 0d), < 2 => (x, c, 0d), < 3 => (0d, c, x), < 4 => (0d, x, c), < 5 => (x, 0d, c), _ => (c, 0d, x),
        };
        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }
}

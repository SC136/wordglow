using System.Windows;
using System.Windows.Media;

namespace WordGlow;

/// <summary>A horizontal lyric ticker that slides through a central glass magnifying lens, enlarging and illuminating the word being sung.</summary>
public sealed class LensStyle : LyricStyle
{
    readonly Easel _easel;
    IReadOnlyList<Line>? _lines;
    int _index = -1;
    Spring _focus;
    double _t;

    bool Stage => Place == Place.Stage;

    public LensStyle() => _easel = new Easel(Paint);

    public override string Name => "Lens";
    public override Size Design => new(940, 210);
    public override double Gloom => 0.28;
    public override double Cameo => 2.7;
    public override Palette Own { get; } = Palette.Of("#38BDF8", "#FDE047", "#F0F9FF", "#041624",
        ("#041122", 0.05, 0.1), ("#0C4A6E", 0.45, 0.25), ("#075985", 0.85, 0.6), ("#172554", 0.15, 0.9), ("#082F49", 0.88, 0.92));

    public override void Reset()
    {
        Page.Children.Clear();
        _lines = null;
        _index = -1;
        _focus = default;
    }

    public override void Render(IReadOnlyList<Line> lines, int index, double t, double dt)
    {
        if (Page.Children.Count == 0) Page.Children.Add(_easel);
        var line = lines[index];
        bool jump = index != _index;
        _lines = lines;
        _index = index;
        _t = t;

        if (line.Words.Count > 0)
        {
            double target = 0;
            for (int i = 0; i < line.Words.Count; i++)
            {
                var w = line.Words[i];
                if (t >= w.Start && t <= w.End)
                {
                    target = i + Math.Clamp((t - w.Start) / Math.Max(0.08, w.End - w.Start), 0, 1) * 0.18;
                    break;
                }
                if (t > w.End) target = i;
            }
            if (jump) _focus = new() { Value = target };
            _focus.Pull(target, dt, 110, 16);
        }
        _easel.InvalidateVisual();
    }

    void Paint(DrawingContext dc)
    {
        if (_lines is null || _index < 0 || _index >= _lines.Count) return;
        var line = _lines[_index];
        if (line.Words.Count == 0) return;

        double w = Room.Width, h = Room.Height;
        double cx = w / 2;
        double cy = Place switch
        {
            Place.Top => h * 0.48,
            Place.Bottom => h * 0.52,
            _ => h * 0.5,
        };

        var face = Pick("Segoe UI Variable Display, Segoe UI", FontWeights.Bold);
        double baseSize = Stage ? 54 : 38;
        double gap = baseSize * 0.62;
        var set = line.Words.Select(word => Draw(word.Text, face, baseSize)).ToList();
        var widths = set.Select(s => s.Width).ToList();

        // Compute horizontal centers along the ticker strip.
        var centers = new double[line.Words.Count];
        double cursor = 0;
        for (int i = 0; i < line.Words.Count; i++)
        {
            if (i > 0 && !line.Words[i].Glued) cursor += gap;
            centers[i] = cursor + widths[i] / 2;
            cursor += widths[i];
        }

        // Smoothly interpolate focal position between adjacent word centers.
        int lo = Math.Clamp((int)Math.Floor(_focus.Value), 0, centers.Length - 1);
        int hi = Math.Clamp(lo + 1, 0, centers.Length - 1);
        double frac = Math.Clamp(_focus.Value - lo, 0, 1);
        double focusX = centers[lo] + (centers[hi] - centers[lo]) * frac;

        // Draw subtle optical lens circle & specular reflection behind the active word.
        double lensR = Stage ? 132 + 12 * Pulse : 82 + 6 * Pulse;
        dc.DrawEllipse(
            new RadialGradientBrush([new(Palette.Fade(Colours.Accent, 0.24), 0), new(Palette.Fade(Colours.Accent, 0.08), 0.7), new(Palette.Fade(Colours.Accent, 0.22), 0.96), new(Palette.Fade(Colours.Accent, 0), 1)]),
            null, new Point(cx, cy), lensR * 1.45, lensR * 1.02);

        // Horizontal guide hairline across the stage.
        var lineBrush = new LinearGradientBrush([new(Palette.Fade(Colors.White, 0), 0), new(Palette.Fade(Colours.Accent, 0.35), 0.5), new(Palette.Fade(Colors.White, 0), 1)]);
        dc.DrawLine(new Pen(lineBrush, 1), new Point(w * 0.06, cy), new Point(w * 0.94, cy));

        // Lens ring & inner glare.
        dc.DrawEllipse(Solid(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)), new Pen(new LinearGradientBrush(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF), Palette.Fade(Colours.Accent, 0.45), new Point(0, 0), new Point(1, 1)), 1.5), new Point(cx, cy), lensR * 1.25, lensR * 0.88);
        dc.DrawEllipse(new LinearGradientBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF), Color.FromArgb(0, 0xFF, 0xFF, 0xFF), new Point(0.2, 0), new Point(0.8, 0.8)), null, new Point(cx, cy - lensR * 0.12), lensR * 1.08, lensR * 0.62);

        // Render every word warped by Gaussian magnification centered on the lens.
        for (int i = 0; i < line.Words.Count; i++)
        {
            double rawDx = centers[i] - focusX;
            double dist = Math.Abs(rawDx) / (Stage ? 210 : 140);
            double bell = Math.Exp(-dist * dist * 1.35);
            double warpX = rawDx * (1.18 + 0.14 * bell);   // gentle fisheye push outward near focus
            double scale = 0.68 + 0.78 * bell;
            double alpha = Math.Clamp(0.24 + 0.76 * bell, 0, 1);

            double x = cx + warpX;
            if (x < -220 || x > w + 220) continue;

            var (shape, ww) = set[i];
            dc.PushTransform(new TranslateTransform(x, cy));
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.PushTransform(new TranslateTransform(-ww / 2, baseSize * 0.34));

            if (!Stage)
                dc.DrawGeometry(null, new Pen(Solid(Palette.Fade(Colors.Black, 0.6 * alpha)), baseSize * 0.12) { LineJoin = PenLineJoin.Round }, shape);
            if (bell > 0.35)
                dc.DrawEllipse(new RadialGradientBrush(Palette.Fade(Colours.Accent, 0.35 * bell), Palette.Fade(Colours.Accent, 0)), null, new Point(ww / 2, -baseSize * 0.3), Math.Max(baseSize * 0.9, ww * 0.68), baseSize * 0.75);

            Color ink = Palette.Mix(Colours.Text, Palette.Mix(Colours.Second, Colors.White, 0.45), bell * 0.55);
            dc.DrawGeometry(Solid(Palette.Fade(ink, alpha)), null, shape);
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }
    }
}

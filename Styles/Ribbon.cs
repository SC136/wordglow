using System.Windows;
using System.Windows.Media;

namespace WordGlow;

/// <summary>A luminous silk ribbon sweeps across the screen while each word rides and tilts along its flowing curve.</summary>
public sealed class RibbonStyle : LyricStyle
{
    readonly Easel _easel;
    IReadOnlyList<Line>? _lines;
    int _index = -1;
    double _t;

    bool Stage => Place == Place.Stage;

    public RibbonStyle() => _easel = new Easel(Paint);

    public override string Name => "Ribbon";
    public override Size Design => new(940, 220);
    public override double Gloom => 0.24;
    public override double Cameo => 2.8;
    public override Palette Own { get; } = Palette.Of("#C084FC", "#F472B6", "#FAF5FF", "#1E0933",
        ("#120726", 0.05, 0.1), ("#4C1D95", 0.4, 0.25), ("#9D174D", 0.85, 0.3), ("#2E1065", 0.2, 0.92), ("#701A75", 0.9, 0.9));

    public override void Reset()
    {
        Page.Children.Clear();
        _lines = null;
        _index = -1;
    }

    public override void Render(IReadOnlyList<Line> lines, int index, double t, double dt)
    {
        if (Page.Children.Count == 0) Page.Children.Add(_easel);
        _lines = lines;
        _index = index;
        _t = t;
        _easel.InvalidateVisual();
    }

    double WaveY(double x, double centerY, double amp, double phase)
    {
        double nx = x / Math.Max(1, Room.Width);
        return centerY + amp * Math.Sin(nx * Math.Tau * 0.9 + phase) + amp * 0.28 * Math.Sin(nx * Math.Tau * 1.9 - phase * 0.65);
    }

    void Paint(DrawingContext dc)
    {
        if (_lines is null || _index < 0 || _index >= _lines.Count) return;
        var line = _lines[_index];
        if (line.Words.Count == 0) return;

        double w = Room.Width, h = Room.Height;
        double centerY = Place switch
        {
            Place.Top => h * 0.46,
            Place.Bottom => h * 0.56,
            _ => h * 0.5,
        };
        double amp = (Stage ? 44 : 20) * (1 + 0.18 * Pulse);
        double phase = _t * 0.9;
        double bandH = Stage ? 68 : 42;

        // Draw layered translucent silk ribbons drifting across the full width.
        for (int layer = 0; layer < 3; layer++)
        {
            double lPhase = phase + layer * 0.42;
            double lAmp = amp * (1.0 - layer * 0.18);
            double lThick = bandH * (1.15 - layer * 0.28);
            var geom = new StreamGeometry();
            const int Steps = 64;
            using (var ctx = geom.Open())
            {
                for (int s = 0; s <= Steps; s++)
                {
                    double x = -30 + (w + 60) * s / Steps;
                    double y = WaveY(x, centerY, lAmp, lPhase) - lThick / 2;
                    if (s == 0) ctx.BeginFigure(new Point(x, y), true, true);
                    else ctx.LineTo(new Point(x, y), true, false);
                }
                for (int s = Steps; s >= 0; s--)
                {
                    double x = -30 + (w + 60) * s / Steps;
                    double y = WaveY(x, centerY, lAmp, lPhase) + lThick / 2;
                    ctx.LineTo(new Point(x, y), true, false);
                }
            }
            geom.Freeze();
            double alpha = layer switch { 0 => 0.22, 1 => 0.34, _ => 0.24 };
            var brush = new LinearGradientBrush(
                Palette.Fade(Colours.Accent, alpha),
                Palette.Fade(Colours.Second, alpha),
                new Point(0, 0.5), new Point(1, 0.5));
            dc.DrawGeometry(brush, null, geom);
        }

        // Draw the crest slightly below baseline so letters float cleanly above the silk thread.
        var crest = new StreamGeometry();
        using (var ctx = crest.Open())
        {
            const int Steps = 64;
            for (int s = 0; s <= Steps; s++)
            {
                double x = -20 + (w + 40) * s / Steps;
                double y = WaveY(x, centerY, amp, phase) + bandH * 0.45;
                if (s == 0) ctx.BeginFigure(new Point(x, y), false, false);
                else ctx.LineTo(new Point(x, y), true, false);
            }
        }
        crest.Freeze();
        dc.DrawGeometry(null, new Pen(new LinearGradientBrush(Palette.Fade(Colours.Accent, 0.1), Palette.Fade(Colors.White, 0.55), new Point(0, 0), new Point(1, 0)), 1.6), crest);

        // Place each word riding along the silk wave, gently tilted to the tangent.
        var face = Pick("Georgia, Segoe UI Variable Display", FontWeights.SemiBold, FontStyles.Italic);
        double size = Stage ? 66 : 46;
        double gap = size * (Stage ? 0.38 : 0.5);
        var widths = line.Words.Select(word => Draw(word.Text, face, size).Width).ToList();
        double total = widths.Sum() + line.Words.Skip(1).Count(word => !word.Glued) * gap;
        double maxSpan = w - (Stage ? 110 : 60);
        if (total > maxSpan && total > 0)
        {
            double fit = Math.Max(0.45, maxSpan / total);
            size *= fit;
            gap *= fit;
            widths = [.. line.Words.Select(word => Draw(word.Text, face, size).Width)];
            total = widths.Sum() + line.Words.Skip(1).Count(word => !word.Glued) * gap;
        }

        double xAt = (w - total) / 2;
        for (int i = 0; i < line.Words.Count; i++)
        {
            var word = line.Words[i];
            if (i > 0 && !word.Glued) xAt += gap;
            double ww = widths[i];
            double midX = xAt + ww / 2;
            double y = WaveY(midX, centerY, amp, phase);
            double dy = WaveY(midX + 6, centerY, amp, phase) - WaveY(midX - 6, centerY, amp, phase);
            double tilt = Math.Atan2(dy, 12) * 180 / Math.PI * 0.85;

            double since = _t - word.Start + 0.05;
            double on = Smooth(since / 0.14);
            double active = on * (1 - Smooth((_t - word.End) / 0.3));
            double lift = -size * 0.22 * active - size * 0.06 * on;
            double scale = 1 + 0.12 * active;

            var (shape, _) = Draw(word.Text, face, size);
            dc.PushTransform(new TranslateTransform(midX, y + lift));
            dc.PushTransform(new RotateTransform(tilt));
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.PushTransform(new TranslateTransform(-ww / 2, size * 0.24));

            if (!Stage)
                dc.DrawGeometry(null, new Pen(Solid(Palette.Fade(Colors.Black, 0.55)), size * 0.14) { LineJoin = PenLineJoin.Round }, shape);
            if (active > 0.02)
                dc.DrawEllipse(new RadialGradientBrush(Palette.Fade(Colours.Accent, 0.38 * active), Palette.Fade(Colours.Accent, 0)), null, new Point(ww / 2, -size * 0.26), Math.Max(size * 0.9, ww * 0.72), size * 0.8);

            Color color = on > 0 ? Palette.Mix(Colours.Text, Palette.Mix(Colours.Accent, Colors.White, 0.55), active * 0.65) : Palette.Fade(Colours.Text, 0.42);
            dc.DrawGeometry(Solid(on > 0 ? Palette.Fade(color, 0.5 + 0.5 * on) : color), null, shape);
            dc.Pop();
            dc.Pop();
            dc.Pop();
            dc.Pop();

            xAt += ww;
        }
    }
}

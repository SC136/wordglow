using System.Windows;
using System.Windows.Media;

namespace WordGlow;

/// <summary>A synthwave horizon: scrolling perspective neon grid receding into a striped glowing sunset disk behind chrome-lit lyrics.</summary>
public sealed class HorizonStyle : LyricStyle
{
    readonly Easel _easel;
    IReadOnlyList<Line>? _lines;
    int _index = -1;
    double _t;

    bool Stage => Place == Place.Stage;

    public HorizonStyle() => _easel = new Easel(Paint);

    public override string Name => "Horizon";
    public override Size Design => new(940, 230);
    public override double Gloom => 0.48;
    public override double Cameo => 2.7;
    public override Palette Own { get; } = Palette.Of("#FF3CAC", "#00F5FF", "#FFF5FC", "#180424",
        ("#09021C", 0.08, 0.12), ("#2D0A4E", 0.5, 0.3), ("#78125A", 0.85, 0.45), ("#0C1B3B", 0.2, 0.92), ("#240B36", 0.85, 0.92));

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

    void Paint(DrawingContext dc)
    {
        if (_lines is null || _index < 0 || _index >= _lines.Count) return;
        double w = Room.Width, h = Room.Height;
        double horizonY = Stage ? h * 0.58 : h * 0.52;
        double cx = w / 2;

        // Glowing striped synthwave sunset disk resting on the horizon line.
        double sunR = Stage ? Math.Min(w, h) * 0.34 : h * 0.42;
        double sunY = horizonY - sunR * 0.18;
        dc.DrawEllipse(new RadialGradientBrush(Palette.Fade(Colours.Accent, 0.42 + 0.12 * Pulse), Palette.Fade(Colours.Accent, 0)), null, new Point(cx, sunY), sunR * 1.9, sunR * 1.9);

        dc.PushClip(new RectangleGeometry(new Rect(-60, -200, w + 120, horizonY + 200)));
        var sunBrush = new LinearGradientBrush(
            Palette.Mix(Colours.Second, Colors.White, 0.35),
            Colours.Accent,
            new Point(0.5, 0), new Point(0.5, 1));
        var sunMask = new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(new Point(cx, sunY), sunR, sunR), Stripes(cx, sunY, sunR));
        sunMask.Freeze();
        dc.DrawGeometry(sunBrush, null, sunMask);
        dc.Pop();

        // Crisp glowing horizon line.
        dc.DrawLine(new Pen(Solid(Palette.Fade(Colours.Accent, 0.45)), 8), new Point(-200, horizonY), new Point(w + 200, horizonY));
        dc.DrawLine(new Pen(Solid(Palette.Fade(Colors.White, 0.85)), 1.6), new Point(-200, horizonY), new Point(w + 200, horizonY));

        // 3D perspective scrolling neon floor grid.
        if (Stage)
        {
            double floorBottom = h + 220;
            double floorH = floorBottom - horizonY;
            var gridPen = new Pen(Solid(Palette.Fade(Colours.Second, 0.42 + 0.15 * Pulse)), 1.2);
            for (int i = -10; i <= 10; i++)
            {
                double topX = cx + i * 28;
                double botX = cx + i * 190;
                dc.DrawLine(gridPen, new Point(topX, horizonY), new Point(botX, floorBottom));
            }
            double speed = (_t * 0.65) % 1;
            for (int r = 0; r < 11; r++)
            {
                double d = (r + speed) / 11.0;
                double gy = horizonY + d * d * floorH;
                dc.DrawLine(new Pen(Solid(Palette.Fade(Colours.Second, 0.16 + 0.48 * d)), 1 + 0.8 * d), new Point(-200, gy), new Point(w + 200, gy));
            }
        }

        // Bold chrome-styled lyrics floating cleanly above the horizon.
        var line = _lines[_index];
        if (line.Words.Count == 0) return;
        var face = Pick("Segoe UI Variable Display, Impact, Segoe UI", FontWeights.Black, FontStyles.Italic);
        double size = Stage ? 62 : 44;
        var set = line.Words.Select(word => Draw(word.Text, face, size)).ToList();
        var widths = set.Select(s => s.Width).ToList();
        double gap = size * 0.28;
        var rows = Wrap(line.Words, widths, gap, w - (Stage ? 100 : 50));
        if (rows.Count > 2 && size > 26)
        {
            size *= 0.78;
            set = [.. line.Words.Select(word => Draw(word.Text, face, size))];
            widths = [.. set.Select(s => s.Width)];
            gap = size * 0.28;
            rows = Wrap(line.Words, widths, gap, w - (Stage ? 100 : 50));
        }

        double rowH = size * 1.15;
        double startY = (Stage ? horizonY - rows.Count * rowH * 0.56 : (h - rows.Count * rowH) / 2);
        for (int r = 0; r < rows.Count; r++)
        {
            var across = Across(line.Words, widths, rows[r], gap);
            double by = startY + r * rowH + size * 0.88;
            for (int i = 0; i < rows[r].Count; i++)
            {
                int idx = rows[r].From + i;
                var word = line.Words[idx];
                double on = Smooth((_t - word.Start + 0.04) / 0.12);
                double active = on * (1 - Smooth((_t - word.End) / 0.3));
                double scale = 1 + 0.09 * active;
                double ww = widths[idx];

                dc.PushTransform(new TranslateTransform(cx + across[i] + ww / 2, by));
                dc.PushTransform(new ScaleTransform(scale, scale));
                dc.PushTransform(new TranslateTransform(-ww / 2, 0));

                dc.DrawGeometry(null, new Pen(Solid(Palette.Fade(Colors.Black, Stage ? 0.55 : 0.85)), size * 0.14) { LineJoin = PenLineJoin.Round }, set[idx].Shape);
                if (active > 0.05)
                    dc.DrawGeometry(null, new Pen(Solid(Palette.Fade(Colours.Accent, 0.45 * active)), size * 0.12) { LineJoin = PenLineJoin.Round }, set[idx].Shape);

                Brush fill = active > 0.1
                    ? new LinearGradientBrush(Colors.White, Colours.Second, new Point(0, 0), new Point(0, 1))
                    : on > 0
                        ? new LinearGradientBrush(Colors.White, Palette.Mix(Colours.Text, Colours.Accent, 0.25), new Point(0, 0), new Point(0, 1))
                        : Solid(Palette.Fade(Colours.Text, 0.36));
                dc.DrawGeometry(fill, null, set[idx].Shape);
                dc.Pop();
                dc.Pop();
                dc.Pop();
            }
        }
    }

    static GeometryGroup Stripes(double cx, double cy, double r)
    {
        var g = new GeometryGroup();
        for (int i = 0; i < 6; i++)
        {
            double frac = 0.05 + i * 0.13;
            double y = cy + r * frac;
            double h = r * (0.018 + i * 0.012);
            g.Children.Add(new RectangleGeometry(new Rect(cx - r - 10, y, r * 2 + 20, h)));
        }
        return g;
    }
}

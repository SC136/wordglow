using System.Windows;
using System.Windows.Media;

namespace WordGlow;

/// <summary>A luminous silk ribbon sweeps across the screen while each word rides and tilts along its flowing curve.</summary>
public sealed class RibbonStyle : LyricStyle
{
    sealed record ShapedWord(Word Word, Geometry Shape, double Width, double MidX, int Row);
    sealed record CachedLine(int Index, double RoomW, double RoomH, double Size, int RowCount, List<ShapedWord> Words);

    readonly Easel _easel;
    IReadOnlyList<Line>? _lines;
    CachedLine? _cache;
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
        _cache = null;
        _index = -1;
    }

    public override void Render(IReadOnlyList<Line> lines, int index, double t, double dt)
    {
        if (Page.Children.Count == 0) Page.Children.Add(_easel);
        if (!ReferenceEquals(lines, _lines) || index != _index) _cache = null;
        _lines = lines;
        _index = index;
        _t = t;
        _easel.InvalidateVisual();
    }

    CachedLine EnsureCache(Line line)
    {
        if (_cache is { } c && c.Index == _index && Math.Abs(c.RoomW - Room.Width) < 0.5 && Math.Abs(c.RoomH - Room.Height) < 0.5)
            return c;

        var face = Pick("Georgia, Segoe UI Variable Display", FontWeights.SemiBold, FontStyles.Italic);
        double maxSpan = Math.Max(140, Room.Width - (Stage ? 110 : 60));
        double size = Stage ? 64 : 44;
        double gap;
        List<(Geometry Shape, double Width)> shapes;
        List<double> widths;
        List<(int From, int Count)> rows;

        // First try a single curved row down to a comfortable scale; wrap onto multiple curved rows for long lines.
        while (true)
        {
            gap = size * (Stage ? 0.38 : 0.48);
            shapes = [.. line.Words.Select(word => Draw(word.Text, face, size))];
            widths = [.. shapes.Select(s => s.Width)];
            rows = Wrap(line.Words, widths, gap, maxSpan);
            double maxRows = Stage ? 3 : 2;
            if ((rows.Count <= maxRows && widths.Max() <= maxSpan) || size <= 16) break;
            size *= 0.88;
        }

        var placed = new List<ShapedWord>(line.Words.Count);
        for (int r = 0; r < rows.Count; r++)
        {
            var across = Across(line.Words, widths, rows[r], gap);
            for (int i = 0; i < rows[r].Count; i++)
            {
                int idx = rows[r].From + i;
                placed.Add(new ShapedWord(line.Words[idx], shapes[idx].Shape, widths[idx], Room.Width / 2 + across[i] + widths[idx] / 2, r));
            }
        }
        _cache = new CachedLine(_index, Room.Width, Room.Height, size, rows.Count, placed);
        return _cache;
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

        var lay = EnsureCache(line);
        double w = Room.Width, h = Room.Height;
        double centerY = Place switch
        {
            Place.Top => h * 0.46,
            Place.Bottom => h * 0.56,
            _ => h * 0.5,
        };
        double amp = (Stage ? (lay.RowCount > 1 ? 26 : 44) : (lay.RowCount > 1 ? 12 : 20)) * (1 + 0.16 * Pulse);
        double phase = _t * 0.9;
        double bandH = (Stage ? 68 : 42) + (lay.RowCount - 1) * lay.Size * 1.15;

        for (int layer = 0; layer < 3; layer++)
        {
            double lPhase = phase + layer * 0.42;
            double lAmp = amp * (1.0 - layer * 0.18);
            double lThick = bandH * (1.15 - layer * 0.28);
            var geom = new StreamGeometry();
            const int Steps = 48;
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
            dc.DrawGeometry(new LinearGradientBrush(Palette.Fade(Colours.Accent, alpha), Palette.Fade(Colours.Second, alpha), new Point(0, 0.5), new Point(1, 0.5)), null, geom);
        }

        var crest = new StreamGeometry();
        using (var ctx = crest.Open())
        {
            const int Steps = 48;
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

        double rowSpacing = lay.Size * 1.24;
        double topOffset = -(lay.RowCount - 1) * rowSpacing / 2;
        foreach (var sw in lay.Words)
        {
            double baseY = WaveY(sw.MidX, centerY + topOffset + sw.Row * rowSpacing, amp, phase);
            double dy = WaveY(sw.MidX + 6, centerY, amp, phase) - WaveY(sw.MidX - 6, centerY, amp, phase);
            double tilt = Math.Atan2(dy, 12) * 180 / Math.PI * 0.78;

            double since = _t - sw.Word.Start + 0.05;
            double on = Smooth(since / 0.14);
            double active = on * (1 - Smooth((_t - sw.Word.End) / 0.3));
            double lift = -lay.Size * 0.18 * active - lay.Size * 0.05 * on;
            double scale = 1 + 0.1 * active;

            dc.PushTransform(new TranslateTransform(sw.MidX, baseY + lift));
            dc.PushTransform(new RotateTransform(tilt));
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.PushTransform(new TranslateTransform(-sw.Width / 2, lay.Size * 0.24));

            if (!Stage)
                dc.DrawGeometry(null, new Pen(Solid(Palette.Fade(Colors.Black, 0.55)), lay.Size * 0.14) { LineJoin = PenLineJoin.Round }, sw.Shape);
            if (active > 0.02)
                dc.DrawEllipse(new RadialGradientBrush(Palette.Fade(Colours.Accent, 0.38 * active), Palette.Fade(Colours.Accent, 0)), null, new Point(sw.Width / 2, -lay.Size * 0.26), Math.Max(lay.Size * 0.9, sw.Width * 0.72), lay.Size * 0.8);

            Color color = on > 0 ? Palette.Mix(Colours.Text, Palette.Mix(Colours.Accent, Colors.White, 0.55), active * 0.65) : Palette.Fade(Colours.Text, 0.42);
            dc.DrawGeometry(Solid(on > 0 ? Palette.Fade(color, 0.5 + 0.5 * on) : color), null, sw.Shape);
            dc.Pop();
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }
    }
}

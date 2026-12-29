using System.Windows;
using System.Windows.Media;

namespace WordGlow;

/// <summary>Classic dual-line karaoke stage with warm spotlight beams, soft bokeh dust, count-in dots, and a razor-smooth colour sweep.</summary>
public sealed class KaraokeStyle : LyricStyle
{
    sealed record CachedLine(int Index, double RoomW, double Size, Geometry Shape, double Width, (Word Word, double StartX, double Width)[] Spans);

    readonly Easel _easel;
    IReadOnlyList<Line>? _lines;
    CachedLine? _curCache, _nextCache;
    int _index = -1;
    double _t;

    bool Stage => Place == Place.Stage;

    public KaraokeStyle() => _easel = new Easel(Paint);

    public override string Name => "Karaoke";
    public override Size Design => new(940, 220);
    public override double Gloom => 0.34;
    public override double Cameo => 2.7;
    public override Palette Own { get; } = Palette.Of("#FFD166", "#EF476F", "#FFF8EB", "#1F0D06",
        ("#120820", 0.05, 0.1), ("#3D1548", 0.45, 0.25), ("#6B1B3E", 0.9, 0.3), ("#0C0A18", 0.25, 0.95), ("#2D1030", 0.85, 0.92));

    public override void Reset()
    {
        Page.Children.Clear();
        _lines = null;
        _curCache = null;
        _nextCache = null;
        _index = -1;
    }

    public override void Render(IReadOnlyList<Line> lines, int index, double t, double dt)
    {
        if (Page.Children.Count == 0) Page.Children.Add(_easel);
        if (!ReferenceEquals(lines, _lines) || index != _index)
        {
            _curCache = null;
            _nextCache = null;
        }
        _lines = lines;
        _index = index;
        _t = t;
        _easel.InvalidateVisual();
    }

    CachedLine BuildLine(Line line, int lineIndex, double baseSize, bool active)
    {
        var face = Pick("Segoe UI Variable Display, Segoe UI", active ? FontWeights.Black : FontWeights.SemiBold);
        double maxW = Room.Width - (Stage ? 100 : 56);
        double size = baseSize;
        var (fullShape, fullW) = Draw(line.Text, face, size);
        if (fullW > maxW && fullW > 0)
        {
            size *= Math.Max(0.32, maxW / fullW);
            (fullShape, fullW) = Draw(line.Text, face, size);
        }

        var spans = new (Word, double, double)[line.Words.Count];
        if (active)
        {
            double gapW = Draw(" ", face, size).Width;
            double cursor = 0;
            for (int i = 0; i < line.Words.Count; i++)
            {
                var word = line.Words[i];
                if (i > 0 && !word.Glued) cursor += gapW;
                double ww = Draw(word.Text, face, size).Width;
                spans[i] = (word, cursor, ww);
                cursor += ww;
            }
        }
        return new CachedLine(lineIndex, Room.Width, size, fullShape, fullW, spans);
    }

    void Paint(DrawingContext dc)
    {
        if (_lines is null || _index < 0 || _index >= _lines.Count) return;
        double w = Room.Width, h = Room.Height;

        if (Stage)
        {
            double sway = Math.Sin(_t * 0.42) * w * 0.08;
            foreach (var (ox, col) in new[] { (w * 0.25, Colours.Accent), (w * 0.75, Colours.Second) })
            {
                var cone = new StreamGeometry();
                using (var ctx = cone.Open())
                {
                    ctx.BeginFigure(new Point(ox, -200), true, true);
                    ctx.LineTo(new Point(ox + sway - w * 0.28, h + 220), true, false);
                    ctx.LineTo(new Point(ox + sway + w * 0.28, h + 220), true, false);
                }
                cone.Freeze();
                dc.DrawGeometry(new LinearGradientBrush(Palette.Fade(col, 0.16 + 0.06 * Pulse), Palette.Fade(col, 0), new Point(0.5, 0), new Point(0.5, 1)), null, cone);
            }

            var rng = new Random(42);
            for (int i = 0; i < 14; i++)
            {
                double bx = ((rng.NextDouble() * w) + _t * (8 + rng.NextDouble() * 10)) % (w + 60) - 30;
                double by = rng.NextDouble() * h + 14 * Math.Sin(_t * 0.5 + i);
                double br = 12 + rng.NextDouble() * 26;
                Color bc = i % 2 == 0 ? Colours.Accent : Colours.Second;
                dc.DrawEllipse(new RadialGradientBrush(Palette.Fade(bc, 0.12), Palette.Fade(bc, 0)), null, new Point(bx, by), br, br);
            }
        }

        var line = _lines[_index];
        int nextIdx = Lrc.NextSungIndex(_lines, _index + 1);
        double curY = Place switch { Place.Top => h * 0.38, Place.Bottom => h * 0.5, Place.Stage => h * 0.44, _ => h * 0.42 };
        double nextY = curY + (Stage ? 92 : 56);

        if (line.Words.Count > 0 && _t < line.Words[0].Start)
        {
            double lead = line.Words[0].Start - _t;
            if (lead is > 0 and < 2.4)
            {
                int litDots = Math.Clamp((int)Math.Ceiling(lead / 0.7), 1, 3);
                for (int d = 0; d < 3; d++)
                {
                    bool on = d < litDots;
                    double dx = w / 2 + (d - 1) * (Stage ? 26 : 18);
                    double dy = curY - (Stage ? 66 : 42);
                    double r = (Stage ? 6.5 : 4.5) * (on ? 1.15 : 0.85);
                    if (on) dc.DrawEllipse(new RadialGradientBrush(Palette.Fade(Colours.Accent, 0.55), Palette.Fade(Colours.Accent, 0)), null, new Point(dx, dy), r * 3, r * 3);
                    dc.DrawEllipse(Solid(Palette.Fade(on ? Colours.Accent : Colors.White, on ? 0.95 : 0.2)), null, new Point(dx, dy), r, r);
                }
            }
        }

        if (line.Words.Count > 0)
        {
            if (_curCache is null || _curCache.Index != _index || Math.Abs(_curCache.RoomW - w) > 0.5)
                _curCache = BuildLine(line, _index, Stage ? 62 : 44, active: true);
            DrawCached(dc, _curCache, curY, active: true);
        }
        if (nextIdx >= 0)
        {
            if (_nextCache is null || _nextCache.Index != nextIdx || Math.Abs(_nextCache.RoomW - w) > 0.5)
                _nextCache = BuildLine(_lines[nextIdx], nextIdx, Stage ? 38 : 27, active: false);
            DrawCached(dc, _nextCache, nextY, active: false);
        }
    }

    void DrawCached(DrawingContext dc, CachedLine lay, double y, bool active)
    {
        double xLeft = (Room.Width - lay.Width) / 2;
        dc.PushTransform(new TranslateTransform(xLeft, y + lay.Size * 0.32));

        dc.DrawGeometry(null, new Pen(Solid(Palette.Fade(Colors.Black, active ? (Stage ? 0.45 : 0.82) : 0.42)), lay.Size * (active ? 0.14 : 0.1)) { LineJoin = PenLineJoin.Round }, lay.Shape);
        dc.DrawGeometry(Solid(Palette.Fade(Colours.Text, active ? 0.42 : 0.32)), null, lay.Shape);

        if (active)
        {
            double sweep = 0;
            foreach (var (word, startX, ww) in lay.Spans)
            {
                if (_t >= word.End) sweep = startX + ww;
                else if (_t > word.Start)
                {
                    double frac = Math.Clamp((_t - word.Start) / Math.Max(0.08, word.End - word.Start), 0, 1);
                    sweep = startX + ww * frac;
                    break;
                }
                else break;
            }
            if (sweep > 0.5)
            {
                dc.PushClip(new RectangleGeometry(new Rect(-20, -lay.Size * 1.4, sweep + 20, lay.Size * 2.2)));
                var lit = new LinearGradientBrush(Colours.Accent, Palette.Mix(Colours.Second, Colors.White, 0.35), new Point(0, 0), new Point(1, 0));
                dc.DrawGeometry(lit, null, lay.Shape);
                dc.Pop();
            }
        }
        dc.Pop();
    }
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WordGlow;

/// <summary>
/// Lines as constellations. A spark runs from star to star, and each word lights one up and stands large beside it until the
/// next. A long line makes several constellations, one after the other.
/// </summary>
public sealed class NightSkyStyle : LyricStyle
{
    const double Lead = 0.07, Away = 0.35;   // seconds: a star lights up this long before its word is sung; a finished constellation takes this long to go
    const double Small = 0.42;               // size of a word once sung, against the one being sung

    sealed class Star
    {
        public required Word Word;
        public required Geometry Shape;   // the word set large, baseline at y = 0, its middle at x = 0
        public required Rect Ink;         // what that covers
        public Point At;
        public int Side = 1;              // 1: the word is below its star, -1: above
        public UIElement? Shade;
    }

    sealed class Chart
    {
        public required int Line;
        public required List<Star> Stars;
        public double Time, Shown;   // Time runs on when the song has moved to another line
    }

    readonly Easel _easel;
    readonly Canvas _shades = new();
    readonly List<Chart> _charts = [];
    readonly List<Geometry> _dust = [];   // far stars in layers, the dimmest first
    Spring _panX, _panY;
    bool _back;   // whether the next constellation runs from right to left: every other one does, to start where the last one ended
    int _line = -1;
    double _t;

    public NightSkyStyle() => _easel = new Easel(Paint);

    public override string Name => "Night Sky";
    public override Size Design => new(900, 340);
    public override double Gloom => 0.42;
    public override double Cameo => 2.8;
    public override Palette Own { get; } = Palette.Of("#C3B2F5", "#F2B3CB", "#F4F0FA", "#0F0C1A",
        ("#142A5C", 0.02, 0.1), ("#3B2A5E", 0.45, 0.3), ("#6E3560", 0.95, 0.35), ("#1B2350", 0.15, 0.95), ("#7A3A5E", 0.95, 0.95), ("#40295A", 0.6, 0.75));

    /// <summary>Size of the word being sung.</summary>
    double Big => Place == Place.Stage ? 64 : 48;

    public override void Reset()
    {
        Page.Children.Clear();
        _shades.Children.Clear();
        _charts.Clear();
        _dust.Clear();
        (_panX, _panY, _back, _line) = (default, default, false, -1);
    }

    public override void Render(IReadOnlyList<Line> lines, int index, double t, double dt)
    {
        if (index != _line && Math.Abs(t - _t) > 0.3) Reset();   // after a break or a jump in the song, the last line doesn't come back
        if (Page.Children.Count == 0)
        {
            Page.Children.Add(_shades);
            Page.Children.Add(_easel);
            Scatter();
        }
        if (index != _line)
        {
            Add(lines[index], index);
            _line = index;
        }
        _t = t;

        // The constellation to show is the last one begun. The one before goes just in time for this one's first word.
        int now = _charts.FindLastIndex(chart => chart.Line != _line || chart.Stars[0].Word.Start - 0.3 <= t);
        for (int i = _charts.Count - 1; i >= 0; i--)
        {
            var chart = _charts[i];
            chart.Time = chart.Line == _line ? t : chart.Time + dt;
            chart.Shown = i == now ? 1 : Math.Max(0, chart.Shown - dt / Away);
            if (i >= now || chart.Line == _line || chart.Shown > 0) continue;
            foreach (var star in chart.Stars) _shades.Children.Remove(star.Shade);
            _charts.RemoveAt(i);
            now--;
        }

        // The sky turns a little toward the word being sung.
        var toward = new Vector();
        if (now >= 0 && _charts[now].Stars.FindLast(star => star.Word.Start - Lead <= _charts[now].Time) is { } newest) toward = (new Point(Room.Width / 2, Room.Height / 2) - newest.At) * 0.1;
        _panX.Pull(toward.X, dt, 14, 7);
        _panY.Pull(toward.Y, dt, 14, 7);

        foreach (var chart in _charts)
            for (int i = 0; i < chart.Stars.Count; i++)
            {
                if (chart.Stars[i] is not { Shade: { } shade } star) continue;
                var (light, past, grown) = Moment(chart, i);
                var (_, scale, down) = Stand(star.Ink, star.Side, Big, past, grown);
                shade.Opacity = light * chart.Shown;
                shade.RenderTransform = new MatrixTransform(scale, 0, 0, scale, star.At.X + _panX.Value, star.At.Y + down + _panY.Value + Rise(chart));
            }
        _easel.InvalidateVisual();
    }

    /// <summary>How far a finished constellation has drifted up as it fades.</summary>
    static double Rise(Chart chart) => -24 * (1 - Smooth(chart.Shown));

    /// <summary>Where a star is in its life: how much it shows, how far it has gone from being sung to sung, and how much it has grown.</summary>
    static (double Light, double Past, double Grown) Moment(Chart chart, int i)
    {
        double since = chart.Time - chart.Stars[i].Word.Start + Lead, after = i + 1 < chart.Stars.Count ? chart.Time - chart.Stars[i + 1].Word.Start + Lead : 0;
        return (Smooth(since / 0.1), Smooth(after / 0.36), since <= 0 ? 0 : Back(since / 0.42));
    }

    /// <summary>A star's radius, its word's scale, and how far below the star the word's baseline is.</summary>
    static (double Radius, double Scale, double Down) Stand(Rect ink, int side, double big, double past, double grown = 1)
    {
        double scale = grown * (1 - (1 - Small) * past), radius = big * 0.4 * grown * (1 - 0.46 * past), gap = big * 0.45 * scale;
        return (radius, scale, side > 0 ? radius + gap - ink.Top * scale : -radius - gap - ink.Bottom * scale);
    }

    /// <summary>What a word covers, being sung (past = 0) or sung (1).</summary>
    internal static Rect Box(Point at, int side, Rect ink, double big, double past)
    {
        var (_, scale, down) = Stand(ink, side, big, past);
        return new Rect(at.X + ink.Left * scale, at.Y + down + ink.Top * scale, ink.Width * scale, ink.Height * scale);
    }

    /// <summary>What a word and its star cover, being sung.</summary>
    static Rect Whole(Point at, int side, Rect ink, double big)
    {
        var box = Box(at, side, ink, big, 0);
        box.Union(at + new Vector(0, -0.4 * big * side));
        return box;
    }

    void Paint(DrawingContext dc)
    {
        var pan = new Vector(_panX.Value, _panY.Value);
        // Faint nebula clouds tinted by the song's palette give the sky real depth behind the constellations.
        if (Place == Place.Stage)
        {
            double w = Room.Width, h = Room.Height;
            dc.PushTransform(new TranslateTransform(pan.X * 0.18, pan.Y * 0.18));
            double drift = 16 * Math.Sin(_t * 0.22);
            dc.DrawEllipse(Glow(Colours.Accent, 0.09 + 0.03 * Pulse), null, new Point(w * 0.24 + drift, h * 0.34), w * 0.42, h * 0.52);
            dc.DrawEllipse(Glow(Colours.Second, 0.08 + 0.025 * Pulse), null, new Point(w * 0.78 - drift, h * 0.66), w * 0.38, h * 0.48);
            dc.Pop();
        }
        for (int i = 0; i < _dust.Count; i++)
        {
            dc.PushTransform(new TranslateTransform(pan.X * 0.14 * (i + 1), pan.Y * 0.14 * (i + 1)));   // the brighter, the nearer
            dc.DrawGeometry(Solid(Palette.Fade(Colours.Text, 0.1 * (i + 1) * (0.7 + 0.3 * Math.Sin(_t * (0.6 + 0.3 * i) + i)))), null, _dust[i]);
            dc.Pop();
        }
        if (Place == Place.Stage) ShootingStar(dc);

        foreach (var chart in _charts)
        {
            if (chart.Shown <= 0) continue;
            dc.PushTransform(new TranslateTransform(pan.X, pan.Y + Rise(chart)));
            for (int i = 1; i < chart.Stars.Count; i++) Join(dc, chart, i);
            for (int i = 0; i < chart.Stars.Count; i++) Shine(dc, chart, i);
            dc.Pop();
        }
    }

    /// <summary>An occasional quiet shooting star streaking across the stage sky.</summary>
    void ShootingStar(DrawingContext dc)
    {
        const double Period = 8.5, Span = 0.85;
        double slot = Math.Floor(_t / Period), phase = _t - slot * Period;
        if (phase > Span) return;
        double p = phase / Span, fade = Math.Sin(Math.PI * p);
        var random = new Random((int)slot * 48611 + 17);
        var start = new Point(Room.Width * (0.15 + 0.55 * random.NextDouble()), Room.Height * (0.08 + 0.32 * random.NextDouble()));
        var dir = new Vector(280 + 160 * random.NextDouble(), 110 + 90 * random.NextDouble());
        var head = start + dir * p;
        var tail = start + dir * Math.Max(0, p - 0.34);
        var brush = new LinearGradientBrush(Palette.Fade(Colours.Text, 0), Palette.Fade(Colours.Text, 0.72 * fade), tail, head) { MappingMode = BrushMappingMode.Absolute };
        dc.DrawLine(new Pen(brush, 1.8) { EndLineCap = PenLineCap.Round }, tail, head);
        dc.DrawEllipse(Glow(Colours.Second, 0.45 * fade), null, head, 14, 14);
        dc.DrawEllipse(Solid(Palette.Fade(Colors.White, 0.85 * fade)), null, head, 1.8, 1.8);
    }

    /// <summary>The line to a star from the one before, drawn by a spark that arrives as the word is sung.</summary>
    void Join(DrawingContext dc, Chart chart, int i)
    {
        Star from = chart.Stars[i - 1], to = chart.Stars[i];
        double travel = Math.Clamp((to.Word.Start - from.Word.Start) * 0.8, 0.05, 0.34), run = Smooth((chart.Time - to.Word.Start + Lead + travel) / travel);
        if (run <= 0) return;
        var way = to.At - from.At;
        var head = from.At + way * run;
        if (Place != Place.Stage) dc.DrawLine(Line(Palette.Fade(Colors.Black, 0.34 * chart.Shown), Big * 0.1), from.At, head);
        dc.DrawLine(Line(Palette.Fade(Colours.Text, 0.42 * chart.Shown), Big * 0.034), from.At, head);
        double lit = chart.Shown * (1 - Smooth((chart.Time - to.Word.Start + Lead) / 0.14));   // it goes out as the star comes on
        if (lit <= 0) return;
        var tail = from.At + way * Math.Max(0, run - 0.5);
        var glow = new LinearGradientBrush(Palette.Fade(Colours.Text, 0), Palette.Fade(Colours.Text, lit), tail, head) { MappingMode = BrushMappingMode.Absolute };
        dc.DrawLine(new Pen(glow, Big * 0.06) { EndLineCap = PenLineCap.Round }, tail, head);
        dc.DrawEllipse(Glow(Colours.Accent, 0.8 * lit), null, head, Big * 0.4, Big * 0.4);
        dc.DrawEllipse(Solid(Palette.Fade(Colours.Text, lit)), null, head, Big * 0.055, Big * 0.055);
    }

    /// <summary>A star and its word.</summary>
    void Shine(DrawingContext dc, Chart chart, int i)
    {
        var star = chart.Stars[i];
        var (light, past, grown) = Moment(chart, i);
        if (light <= 0) return;
        var (radius, scale, down) = Stand(star.Ink, star.Side, Big, past, grown);
        light *= chart.Shown;
        double flash = Math.Exp(-5 * (chart.Time - star.Word.Start + Lead)), glow = radius * (3.2 + 1.8 * flash);
        if (Place != Place.Stage) dc.DrawEllipse(Glow(Colors.Black, 0.5 * light), null, star.At, radius * 1.9, radius * 1.9);
        dc.DrawEllipse(Glow(Colours.Accent, light * (0.6 - 0.3 * past + 0.4 * flash)), null, star.At, glow, glow);
        dc.DrawGeometry(Solid(Palette.Fade(Colours.Text, light * (0.35 * (1 - past) + 0.5 * flash))), null, Spike(star.At, radius * (1.7 + 2.4 * flash), radius * (1.5 + 0.4 * flash), 0.03));   // wide rather than high, to stay off the word
        double twinkle = radius * (1 + 0.07 * past * Math.Sin(_t * 2.1 + i * 2) + 0.1 * Pulse);
        var spike = Spike(star.At, twinkle, twinkle, 0.27);
        if (Place != Place.Stage) dc.DrawGeometry(null, new Pen(Solid(Palette.Fade(Colors.Black, 0.4 * light)), Big * 0.08) { LineJoin = PenLineJoin.Round }, spike);
        dc.DrawGeometry(Solid(Palette.Fade(Colours.Text, light)), null, spike);

        // Soft starlight wash behind the word currently being sung so it feels woven into the sky.
        if (past < 0.95)
        {
            double midY = star.At.Y + down + (star.Ink.Top + star.Ink.Height / 2) * scale;
            dc.DrawEllipse(Glow(Colours.Accent, 0.24 * light * (1 - past)), null, new Point(star.At.X, midY), Math.Max(Big * 1.2, star.Ink.Width * scale * 0.9), Big * 0.85 * scale);
        }

        dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, star.At.X, star.At.Y + down));
        dc.DrawGeometry(Solid(Palette.Fade(Palette.Mix(Colours.Text, Colours.Accent, 0.3 * past), light * (1 - 0.12 * past))), null, star.Shape);
        dc.Pop();
    }

    /// <summary>A four-pointed star; the smaller its waist, the thinner its points.</summary>
    static StreamGeometry Spike(Point at, double wide, double high, double waist)
    {
        double w = high * waist;
        var shape = new StreamGeometry();
        using (var pen = shape.Open())
        {
            pen.BeginFigure(at + new Vector(0, -high), isFilled: true, isClosed: true);
            pen.PolyLineTo([at + new Vector(w, -w), at + new Vector(wide, 0), at + new Vector(w, w), at + new Vector(0, high), at + new Vector(-w, w), at + new Vector(-wide, 0), at + new Vector(-w, -w)], isStroked: true, isSmoothJoin: false);
        }
        shape.Freeze();
        return shape;
    }

    /// <summary>Light around a point. It falls off fast, then slowly, so it shows no edge.</summary>
    static RadialGradientBrush Glow(Color color, double strength) =>
        new([new(Palette.Fade(color, strength), 0), new(Palette.Fade(color, strength * 0.38), 0.3), new(Palette.Fade(color, strength * 0.1), 0.62), new(Palette.Fade(color, 0), 1)]);

    static Pen Line(Color color, double width) => new(Solid(color), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

    /// <summary>Strews faint far stars over everything there is to see: the overlay, thinning out toward its edges, or the app window's whole stage.</summary>
    void Scatter()
    {
        var page = Page.RenderTransform.Value;
        var sky = new Rect(-page.OffsetX / Zoom, -page.OffsetY / Zoom, Root.Width / Zoom, Root.Height / Zoom);
        var random = new Random(11);
        for (int layer = 0; layer < 5; layer++)
        {
            var stars = new GeometryGroup();
            for (int i = (int)(sky.Width * sky.Height / 50000); i > 0; i--)
            {
                var at = new Point(sky.X + sky.Width * random.NextDouble(), sky.Y + sky.Height * random.NextDouble());
                double edge = Math.Min(Math.Min(at.X, sky.Width - at.X), Math.Min(at.Y, sky.Height - at.Y)), size = 0.7 + 1.6 * Math.Pow(random.NextDouble(), 2);
                if (Place == Place.Stage || random.NextDouble() < Smooth(edge / 90)) stars.Children.Add(new EllipseGeometry(at, size, size));
            }
            stars.Freeze();
            _dust.Add(stars);
        }
    }

    void Add(Line line, int index)
    {
        var face = Pick("Segoe UI Variable Display, Segoe UI", FontWeights.SemiBold);
        double tall = Math.Min(Room.Height * 0.89, Room.Width * 0.42);
        var field = new Rect(Room.Width * 0.055, (Room.Height - tall) / 2, Room.Width * 0.89, tall);
        bool rightToLeft = line.Text.Any(c => c is >= '\u0590' and <= '\u08FF');
        foreach (var (from, count) in Split(line.Words))
        {
            var stars = new List<Star>();
            foreach (var word in line.Words.Skip(from).Take(count))
            {
                var (shape, width) = Draw(Plain(word), face, Big);
                double fit = Math.Min(1, field.Width * 0.6 / width);
                var ink = shape.Bounds.IsEmpty ? new Rect(0, -1, 1, 1) : shape.Bounds;
                shape = shape.Clone();
                shape.Transform = new MatrixTransform(fit, 0, 0, fit, -fit * (ink.X + ink.Width / 2), 0);
                shape.Freeze();
                var star = new Star { Word = word, Shape = shape, Ink = new Rect(-ink.Width * fit / 2, ink.Y * fit, ink.Width * fit, ink.Height * fit) };
                if (Place != Place.Stage)
                {
                    var halo = Halo(shape, Big);
                    halo.StrokeThickness *= 1.8;   // or little is left of it once the word is small
                    _shades.Children.Add(star.Shade = Cached(new Canvas { Children = { halo }, Opacity = 0 }, 0.5));
                }
                stars.Add(star);
            }
            var taken = _charts.Count > 0 && _charts[^1].Stars[^1] is var last ? Whole(last.At, last.Side, last.Ink, Big) : Rect.Empty;   // the last word is still fading when the next begins
            var chart = Arrange([.. stars.Select(star => star.Ink)], field, Big, _back != rightToLeft, taken, new Random(index * 7919 + from));
            for (int i = 0; i < count; i++) (stars[i].At, stars[i].Side) = chart[i];
            _charts.Add(new Chart { Line = index, Stars = stars });
            _back = !_back;
        }
    }

    /// <summary>Splits a line into constellations of three to seven words, where it pauses if it can: (first word, how many).</summary>
    internal static List<(int From, int Count)> Split(IReadOnlyList<Word> words)
    {
        var parts = new List<(int, int)>();
        for (int from = 0, count; from < words.Count; from += count)
        {
            int left = count = words.Count - from;
            if (left > 7)
            {
                double even = left / Math.Ceiling(left / 6.0);
                count = Enumerable.Range(3, Math.Min(5, left - 5)).MinBy(n => Math.Abs(n - even) - (Pauses(words[from + n - 1]) ? 2.5 : 0));
            }
            parts.Add((from, count));
        }
        return parts;
    }

    /// <summary>
    /// Finds places for a constellation's stars, given what each word covers when large: the best of many random paths across the field,
    /// from right to left if back. The first word keeps clear of what is taken.
    /// </summary>
    internal static (Point At, int Side)[] Arrange(IReadOnlyList<Rect> inks, Rect field, double big, bool back, Rect taken, Random random)
    {
        int n = inks.Count;
        double step = Math.Min(field.Width / n, big * 3.6), least = double.MaxValue;
        bool hook = n > 3 && random.NextDouble() < 0.6;   // the last star turns back over the others
        (Point At, int Side)[] best = [];
        for (int attempt = 0; attempt < 1000 && least > 1; attempt++)
        {
            int only = attempt < 60 ? -1 : random.Next(n);   // the first tries are all new; the later ones move one star of the best
            (Point At, int Side)[] stars = only < 0 ? new (Point, int)[n] : [.. best];
            for (int i = 0; i < n; i++)
            {
                if (only >= 0 && only != i) continue;
                double along = hook && i == n - 1 ? i - 0.8 * random.NextDouble() - 0.7 : i + 0.7 * (random.NextDouble() - 0.5);   // in steps from the first star
                double x = field.X + field.Width / 2 + (along - (n - 1) / 2.0) * (back ? -step : step), half = inks[i].Width / 2;
                stars[i].At = new Point(Math.Clamp(x, field.Left + half, field.Right - half), field.Top + field.Height * random.NextDouble());
            }
            for (int i = 0; i < n; i++)
            {
                if (only >= 0 && only != i) continue;
                double around = (stars[Math.Max(0, i - 1)].At.Y + stars[Math.Min(n - 1, i + 1)].At.Y) / 2;
                stars[i].Side = (stars[i].At.Y < around) == (random.NextDouble() < 0.85) ? -1 : 1;   // most words stand on the side the lines don't come from
            }
            double faults = Faults(stars, inks, field, big, step) + (taken.IntersectsWith(Whole(stars[0].At, stars[0].Side, inks[0], big)) ? 40 : 0);
            if (faults < least) (least, best) = (faults, stars);
        }
        return best;
    }

    /// <summary>How badly a constellation is laid out: words over words, stars or lines, words above or below the field, sharp turns, uneven steps, a flat path.</summary>
    static double Faults((Point At, int Side)[] stars, IReadOnlyList<Rect> inks, Rect field, double big, double step)
    {
        int n = stars.Length;
        double faults = 0;
        for (int i = 0; i < n; i++)
        {
            Rect large = Box(stars[i].At, stars[i].Side, inks[i], big, 0), small = Box(stars[i].At, stars[i].Side, inks[i], big, 1);
            var whole = Whole(stars[i].At, stars[i].Side, inks[i], big);
            faults += 4 * (Math.Max(0, field.Top - whole.Top) + Math.Max(0, whole.Bottom - field.Bottom));
            large.Inflate(big * 0.2, big * 0.12);
            small.Inflate(big * 0.16, big * 0.1);
            for (int j = 0; j < n; j++)
            {
                // While a word is large, only what has been sung is there, the last word still shrinking, and the line to the next star. Later everything is.
                var other = Box(stars[j].At, stars[j].Side, inks[j], big, 1);
                bool there = j < i && (large.IntersectsWith(j == i - 1 ? Box(stars[j].At, stars[j].Side, inks[j], big, 0.4) : other) || large.Contains(stars[j].At));
                if (there || j != i && (small.IntersectsWith(other) || small.Contains(stars[j].At) || (stars[j].At - stars[i].At).Length < big * 0.9)) faults += 40;
                if (j > 0 && (j <= i + 1 && Crosses(stars[j - 1].At, stars[j].At, large) || Crosses(stars[j - 1].At, stars[j].At, small))) faults += 25;
            }
            if (i > 0) faults += 5 * Math.Abs(Math.Log((stars[i].At - stars[i - 1].At).Length / (step * 1.15)));
            if (i > 0 && i < n - 1) faults += 0.4 * Math.Max(0, 45 - Math.Abs(Vector.AngleBetween(stars[i - 1].At - stars[i].At, stars[i + 1].At - stars[i].At)));
        }
        if (n > 1) faults += 14 * Math.Max(0, 0.6 - (stars.Max(star => star.At.Y) - stars.Min(star => star.At.Y)) / field.Height);
        return faults;
    }

    static bool Crosses(Point a, Point b, Rect box) => Enumerable.Range(0, 25).Any(i => box.Contains(a + (b - a) * i / 24));
}

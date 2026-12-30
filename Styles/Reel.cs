using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace WordGlow;

/// <summary>
/// A strip of film pulled through a lamp, a word to a frame. The words to come wait beside it as a dark negative; each jumps
/// into the light as it is sung and burns in bright, over a picture if it names something.
/// </summary>
public sealed class ReelStyle : LyricStyle
{
    const double Pitch = 256, Wide = 242, High = 162, Band = 32;   // as on 35 mm film: from frame to frame, the picture, and the edge with the holes
    const double Edge = High / 2 + Band;
    const int Holes = 8;   // to a frame
    const double Lead = 0.07;   // seconds a frame starts to move before it is sung

    sealed class Frame
    {
        public required int Line;
        public required double At;   // its middle, along the strip
        public required Color Tint, Drawn;   // of the frame and of its picture
        public required List<(Word Word, Point[][] Rings)> Words;   // round the frame's middle, as is the rest
        public required Point[][] Print;   // the small print on the film's edges
        public required double Rest;   // seconds until the next frame
        public required double Size;   // how close the view comes to it
        public Point[][]? Picture;
        public double Lean;
    }

    readonly Easel _easel;
    readonly List<Frame> _frames = [];
    readonly Dictionary<int, Point[][]> _digits = [];
    Spring _roll, _yaw, _pitch, _lean, _size;
    (double Yaw, double Pitch, double Lean) _pose;
    Matrix3D _view;
    Frame? _now;
    double _t, _leader;   // _leader: where the frame that counts down to the first word is, along the strip
    int _line = -1, _made, _way = 1;   // _way: -1 when the film runs the other way, for right-to-left scripts

    public ReelStyle() => _easel = new Easel(Paint);

    public override string Name => "Reel";
    public override Size Design => new(760, 340);
    public override double Gloom => 0.3;
    public override double Cameo => 1.5;
    public override Palette Own { get; } = Palette.Of("#3FD8A4", "#FF8A5B", "#FFF3DA", "#0B1512",
        ("#0C5546", 0.05, 0.1), ("#168A6B", 0.55, 0.0), ("#0A332E", 0.95, 0.35), ("#A8482A", 0.95, 0.98), ("#0D4238", 0.2, 0.9));

    Typeface Type => Pick("Bahnschrift, Segoe UI", FontWeights.Bold, stretch: FontStretches.Condensed);

    public override void Reset()
    {
        Page.Children.Clear();
        _frames.Clear();
        _digits.Clear();
        (_roll, _yaw, _pitch, _lean, _size) = (default, default, default, default, default);
        (_line, _made, _now, _pose) = (-1, 0, null, default);
        // On the desktop the strip fades out before the edges of the overlay cut it off. In the app window it runs off the sides.
        Root.OpacityMask = Place == Place.Stage ? null : new LinearGradientBrush(
            [new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.Black, 0.15), new GradientStop(Colors.Black, 0.85), new GradientStop(Colors.Transparent, 1)],
            new Point(0, 0), new Point(Root.Width, 0)) { MappingMode = BrushMappingMode.Absolute };
    }

    public override void Render(IReadOnlyList<Line> lines, int index, double t, double dt)
    {
        if (t < _t - 0.3 || index != _line && (t > _t + 0.3 || Way(lines[index]) != _way)) Reset();   // after a break or a jump in the song, the strip starts afresh
        if (Page.Children.Count == 0) Page.Children.Add(_easel);
        (_t, _line) = (t, index);
        bool fresh = _frames.Count == 0;
        if (fresh)
        {
            _way = Way(lines[index]);
            Add(lines[index], index);
            _leader = _frames[0].Words[0].Word.Start - Lead > t ? _frames[0].At - _way * Pitch : double.NaN;
        }
        while (Math.Abs(_frames[^1].At - _roll.Value) < 4 * Pitch && Lrc.NextSungIndex(lines, _frames[^1].Line + 1) is int next and >= 0 && Way(lines[next]) == _way) Add(lines[next], next);

        var now = _frames.FindLast(frame => frame.Words[0].Word.Start - Lead <= t);
        double target = now?.At ?? _leader;
        double near = now?.Size ?? 1;
        var (size, swing) = Place == Place.Stage ? (1.14 * near, 1) : (0.47 + 0.47 * near, 0.6);   // on the desktop, no further than the overlay has room for
        if (fresh) (_roll.Value, _size.Value) = (target, size);
        if (now != _now)
        {
            // Every word swings the view another way.
            var random = new Random((int)(target / Pitch * 7919));
            _pose = ((random.Next(2) * 2 - 1) * (5 + 9 * random.NextDouble()), 14 * (random.NextDouble() - 0.5), 6 * (random.NextDouble() - 0.5));
            _now = now;
        }
        _roll.Pull(target, dt, 560, 36);
        _frames.RemoveAll(frame => _way * (_roll.Value - frame.At) > 5 * Pitch);

        size = _size.Pull(size, dt, 110, 15);
        _view = Matrix3D.Identity;
        _view.Rotate(new Quaternion(new Vector3D(0, 0, 1), _way * -5 + _lean.Pull(swing * _pose.Lean, dt, 45, 9)));
        _view.Rotate(new Quaternion(new Vector3D(0, 1, 0), _yaw.Pull(swing * _pose.Yaw, dt, 45, 9) + 2 * Math.Sin(t * 0.9)));
        _view.Rotate(new Quaternion(new Vector3D(1, 0, 0), _pitch.Pull(swing * _pose.Pitch, dt, 45, 9) + 2 * Math.Sin(t * 0.7 + 1)));
        _view.Append(new Matrix3D(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 1 / 950.0, 0, 0, 0, 1));   // perspective, from 950 units away
        _view.Append(new Matrix3D(size, 0, 0, 0, 0, size, 0, 0, 0, 0, 1, 0, Room.Width / 2, Room.Height / 2, 0, 1));
        _easel.InvalidateVisual();
    }

    static int Way(Line line) => line.Text.Any(c => c is >= '\u0590' and <= '\u08FF') ? -1 : 1;

    const int Grain = 10;
    /// <summary>How the strip curves away from the lamp, every so many units along it: across, up and back, and which way it faces there.</summary>
    static readonly (double X, double Y, double Z, double Turn)[] Curve = Bent();

    static (double, double, double, double)[] Bent()
    {
        var curve = new (double X, double Y, double Z, double Turn)[400];
        for (int i = 1; i < curve.Length; i++)
        {
            double turn = 0.66 * (1 - Math.Exp(-(i - 0.5) * Grain / 440));
            var last = curve[i - 1];
            curve[i] = (last.X + Grain * Math.Cos(turn), last.Y + Grain * 0.17 * turn, last.Z + Grain * Math.Sin(turn), turn);
        }
        return curve;
    }

    /// <summary>Where a point of the strip shows: so far along it, and so far below its middle.</summary>
    Point See(double along, double down)
    {
        along -= _roll.Value;
        double far = Math.Min(Math.Abs(along) / Grain, Curve.Length - 1.001), side = Math.Sign(along);
        int i = (int)far;
        double part = far - i;
        var (a, b) = (Curve[i], Curve[i + 1]);
        var (sin, cos) = Math.SinCos(side * (a.Turn + (b.Turn - a.Turn) * part));
        var (away, up) = Math.SinCos(0.32 * Math.Pow(Math.Tanh(along / 420), 3));   // it twists a little too
        var seen = _view.Transform(new Point3D(
            side * (a.X + (b.X - a.X) * part) - down * away * sin,
            -_way * side * (a.Y + (b.Y - a.Y) * part) + down * up,
            a.Z + (b.Z - a.Z) * part + down * away * cos));
        return new Point(seen.X, seen.Y);
    }

    /// <summary>From 0 to 1 on a spring, so long after it was let go: past the mark, back, and still.</summary>
    static double Settle(double since) => since <= 0 ? 0 : 1 - Math.Exp(-9.5 * since) * (Math.Cos(15 * since) + 0.63 * Math.Sin(15 * since));

    /// <summary>How far a place on the strip is in the light, 0 to 1.</summary>
    double Lit(double along) => Math.Exp(-Math.Pow((along - _roll.Value) / (0.75 * Pitch), 2));

    void Paint(DrawingContext dc)
    {
        double gate = _roll.Value;
        Color film = Palette.Mix(Colours.Ink, Colors.Black, 0.35), warm = Palette.Mix(Colours.Text, Colors.White, 0.4);

        // The strip, as far as it can be seen.
        const double Step = 32;
        double from = gate, to = gate;
        while (from > gate - 3500 && See(from, 0).X > -90) from -= Step;
        while (to < gate + 3500 && See(to, 0).X < Room.Width + 90) to += Step;
        var marks = Enumerable.Range(0, (int)Math.Round((to - from) / Step) + 1).Select(i => from + i * Step).ToList();
        var strip = Shape([[.. marks.Select(s => See(s, -Edge)), .. marks.AsEnumerable().Reverse().Select(s => See(s, Edge))]]);
        dc.DrawGeometry(Solid(film), null, strip);

        // The holes along both edges.
        const double Apart = Pitch / Holes;
        for (double s = Math.Floor(from / Apart) * Apart + Apart / 2; s < to; s += Apart)
            Fill(dc, Solid(Palette.Mix(film, warm, 0.16 + 0.8 * Lit(s))), Lay(Hole, s, -High / 2 - Band * 0.45), Lay(Hole, s, High / 2 + Band * 0.45));

        // Light spills round the frame in the lamp.
        Color lamp = _now?.Tint ?? Colours.Text;
        double middle = _now?.At ?? _leader, bright = Lit(middle);
        var spill = new RadialGradientBrush([new GradientStop(Palette.Fade(lamp, 0.5 * bright), 0.5), new GradientStop(Palette.Fade(lamp, 0.16 * bright), 0.75), new GradientStop(Palette.Fade(lamp, 0), 1)]);
        spill.Freeze();
        if (Place != Place.Stage) dc.PushClip(strip);   // but not onto other windows
        dc.DrawEllipse(spill, null, See(middle, 0), Wide * 0.95, High * 1.02);
        if (Place != Place.Stage) dc.Pop();

        if (_leader > from - Pitch && _leader < to + Pitch) Count(dc, film);
        foreach (var frame in _frames)
        {
            if (frame.At < from - Pitch || frame.At > to + Pitch) continue;
            double since = _t - frame.Words[0].Word.Start + Lead, burnt = Smooth(since / 0.07), light = Lit(frame.At);
            double flash = since > 0 ? Math.Exp(-since / 0.09) * Math.Min(1, frame.Rest / 0.6) : 0;   // softer in fast lines, which would flicker
            Color exposed = Palette.Mix(Palette.Mix(film, frame.Tint, 0.56 + 0.44 * light), Colors.White, 0.65 * flash);
            Color ground = Palette.Mix(Palette.Mix(film, frame.Tint, 0.13), exposed, burnt);
            var plate = Shape([Lay(Plate, frame.At)]);
            dc.DrawGeometry(Glow(ground, light * burnt), null, plate);
            Fill(dc, Solid(Palette.Mix(film, Colours.Second, 0.3 + 0.5 * light)), Lay(frame.Print, frame.At));

            if (frame.Picture is { } picture && since > 0)
            {
                double grown = 1 + 0.35 * (1 - Settle(since)), tilt = frame.Lean + 0.05 * Math.Sin(_t * 1.7 + frame.Lean * 40);
                var turn = new Matrix(grown * Math.Cos(tilt), grown * Math.Sin(tilt), -grown * Math.Sin(tilt), grown * Math.Cos(tilt), 0, 0);
                dc.PushClip(plate);
                Fill(dc, Solid(Palette.Mix(ground, frame.Drawn, (0.3 + 0.3 * light) * burnt)), Lay(picture, frame.At, turn));
                dc.Pop();
            }
            foreach (var (word, rings) in frame.Words)
            {
                double sung = _t - word.Start + Lead, pop = sung > 0 ? 1.1 - 0.1 * Settle(sung) : 1;
                Color waiting = Palette.Mix(Palette.Mix(ground, frame.Tint, 0.5), Palette.Mix(ground, film, 0.45), burnt);   // a pale word on the negative, a faint one on the print
                Fill(dc, Solid(Palette.Mix(waiting, Palette.Mix(film, ground, 0.04), Smooth(sung / 0.07))), Lay(rings, frame.At, new Matrix(pop, 0, 0, pop, 0, 0)));
            }
        }

        // Light catches the film's edges.
        Trace(dc, marks.Select(s => See(s, -Edge)), new Pen(Solid(Palette.Fade(warm, 0.42)), 1.2));
        Trace(dc, marks.Select(s => See(s, Edge)), new Pen(Solid(Palette.Fade(warm, 0.2)), 1.2));
    }

    /// <summary>The frame before the first word counts down to it, as at the start of an old film.</summary>
    void Count(DrawingContext dc, Color film)
    {
        double left = _frames[0].Words[0].Word.Start - _t, light = Lit(_leader), swept = left > 0 ? Math.Ceiling(left) - left : 0;
        if (Math.Abs(_frames[0].At - _leader) > Pitch + 1) return;   // the first word has rolled out of sight
        Point Round(double radius, double part) => See(_leader + radius * Math.Sin(2 * Math.PI * part), -radius * Math.Cos(2 * Math.PI * part));
        Color ground = Palette.Mix(film, Colours.Text, 0.25 + 0.5 * light);
        var plate = Shape([Lay(Plate, _leader)]);
        dc.DrawGeometry(Glow(ground, light), null, plate);
        dc.PushClip(plate);
        if (swept > 0.01) Fill(dc, Solid(Palette.Mix(ground, film, 0.22)), [See(_leader, 0), .. Enumerable.Range(0, 25).Select(i => Round(Wide, swept * i / 24))]);
        var pen = new Pen(Solid(Palette.Mix(film, ground, 0.12)), 1.8);
        Trace(dc, [See(_leader - Wide / 2, 0), See(_leader + Wide / 2, 0)], pen);
        Trace(dc, [See(_leader, -High / 2), See(_leader, High / 2)], pen);
        foreach (double radius in new[] { 60, 68 }) Trace(dc, Enumerable.Range(0, 49).Select(i => Round(radius, i / 48.0)), pen);
        int number = Math.Max(1, (int)Math.Ceiling(left));
        if (!_digits.TryGetValue(number, out var digit)) _digits[number] = digit = Set([new Word($"{number}", 0, 0)], (0, 1), 84, 0)[0].Rings;
        Fill(dc, Solid(film), Lay(digit, _leader));
        dc.Pop();
    }

    /// <summary>A colour with light coming through it: brighter in the middle, deeper in the corners.</summary>
    static Brush Glow(Color color, double strength)
    {
        if (strength < 0.02) return Solid(color);
        var glow = new RadialGradientBrush(Palette.Mix(color, Colors.White, 0.2 * strength), Palette.Mix(color, Colors.Black, 0.2 * strength)) { RadiusX = 0.75, RadiusY = 0.85 };
        glow.Freeze();
        return glow;
    }

    static readonly Point[] Hole = Rounded(13, 17, 4, 1), Plate = Rounded(Wide, High, 9, 8);

    /// <summary>A rectangle with rounded corners round (0, 0), as points; its long sides in parts, so that they can bend.</summary>
    static Point[] Rounded(double wide, double high, double round, int parts)
    {
        double x = wide / 2 - round, y = high / 2 - round;
        IEnumerable<Point> Corner(double cx, double cy, int from) => Enumerable.Range(0, 4).Select(i => (from + i * 30) * Math.PI / 180).Select(a => new Point(cx + round * Math.Cos(a), cy + round * Math.Sin(a)));
        IEnumerable<Point> Side(int way) => Enumerable.Range(1, parts - 1).Select(i => new Point(way * (x - 2 * x * i / parts), way * high / 2));
        return [.. Corner(x, -y, -90), .. Corner(x, y, 0), .. Side(1), .. Corner(-x, y, 90), .. Corner(-x, -y, 180), .. Side(-1)];
    }

    /// <summary>Points round a place on the strip, as they show.</summary>
    Point[] Lay(Point[] ring, double at, double down = 0) => Array.ConvertAll(ring, p => See(at + p.X, down + p.Y));

    Point[][] Lay(Point[][] rings, double at, Matrix turn = default) => Array.ConvertAll(rings, ring => Array.ConvertAll(ring, p =>
    {
        p = turn.Transform(p);
        return See(at + p.X, p.Y);
    }));

    static void Fill(DrawingContext dc, Brush brush, params Point[][] rings) => dc.DrawGeometry(brush, null, Shape(rings));

    static Geometry Shape(Point[][] rings)
    {
        var shape = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var pen = shape.Open())
            foreach (var ring in rings)
            {
                pen.BeginFigure(ring[0], isFilled: true, isClosed: true);
                pen.PolyLineTo(new ArraySegment<Point>(ring, 1, ring.Length - 1), isStroked: false, isSmoothJoin: false);
            }
        shape.Freeze();
        return shape;
    }

    static void Trace(DrawingContext dc, IEnumerable<Point> points, Pen pen)
    {
        var line = new StreamGeometry();
        using (var to = line.Open())
        {
            to.BeginFigure(points.First(), isFilled: false, isClosed: false);
            to.PolyLineTo([.. points.Skip(1)], isStroked: true, isSmoothJoin: true);
        }
        line.Freeze();
        dc.DrawGeometry(null, pen, line);
    }

    /// <summary>A shape's outlines as points close enough together to be bent one by one.</summary>
    Point[][] Rings(Geometry shape, Matrix place) => [.. shape.GetFlattenedPathGeometry(0.2 / Math.Max(0.2, RenderScale * Zoom), ToleranceType.Absolute).Figures
        .Select(figure => figure.Segments.SelectMany(segment => segment is PolyLineSegment many ? many.Points : [((LineSegment)segment).Point]).Prepend(figure.StartPoint).Select(place.Transform).ToArray())];

    /// <summary>Puts a line on the film, after what is there.</summary>
    void Add(Line line, int index)
    {
        var words = line.Words;
        var random = new Random(index * 7919 + words.Count);
        var stack = Stack(words);
        int star = Stressed(words);
        double at = _frames.Count > 0 ? _frames[^1].At + _way * Pitch * 1.5 : 0;
        for (int k = 0; k < stack.Count; k++, at += _way * Pitch)
        {
            var (from, count) = stack[k];
            int last = from + count - 1;
            bool plain = Enumerable.Range(from, count).All(w => IsMinor(words[w]));
            // Little words go small, above the one they lead up to.
            List<(Word, Point[][])> set = count > 1 && !plain && !words[last].Glued
                ? [.. Set(words, (from, count - 1), 32, -High / 2 + 34), .. Set(words, (last, 1), 84, 22)]
                : Set(words, (from, count), plain ? 62 : 118, 0);
            var (tint, drawn) = (_made % 4) switch
            {
                0 => (Colours.Accent, Colours.Text),
                2 => (Colours.Second, Colours.Text),
                1 => (Colours.Text, Colours.Second),
                _ => (Colours.Text, Colours.Accent),
            };
            int number = _made++ % 36 + 1;
            _frames.Add(new Frame
            {
                Line = index, At = at, Tint = tint, Drawn = drawn, Words = set, Lean = (random.NextDouble() - 0.5) * 0.4,
                Size = plain ? 0.94 : star >= from && star <= last ? 1.2 : 1,
                Rest = (k + 1 < stack.Count ? words[stack[k + 1].From].Start : line.End) - words[from].Start,
                Print = [.. Small(number % 2 == 0 ? "WORDGLOW" : "SAFETY FILM", 0, -Edge + 6.3), .. Small($"{number}", -Wide / 2 + 14, Edge - 1.6), .. Small($"{number}A", 8, Edge - 1.6)],
                Picture = Pictures.Draw(Plain(words[last]), High * 0.98) is { } picture ? Rings(picture, Matrix.Identity) : null,
            });
        }
    }

    Point[][] Small(string text, double x, double y) => Rings(Draw(text, Type, 7).Shape, new Matrix(1, 0, 0, 1, x, y));

    /// <summary>Sets words in capitals side by side, centred so far below a frame's middle: as tall as asked, but no wider than the frame, and a little stretched if need be.</summary>
    List<(Word Word, Point[][] Rings)> Set(IReadOnlyList<Word> words, (int From, int Count) row, double tall, double middle)
    {
        var shapes = Enumerable.Range(row.From, row.Count).Select(w => Draw(Plain(words[w]).ToUpper(CultureInfo.InvariantCulture), Type, 100)).ToList();
        var widths = new double[words.Count];
        for (int i = 0; i < row.Count; i++) widths[row.From + i] = shapes[i].Width;
        var across = Across(words, widths, row, 26);
        var ink = Rect.Empty;
        for (int i = 0; i < row.Count; i++)
            if (shapes[i].Shape.Bounds is { IsEmpty: false } bounds) ink.Union(Rect.Offset(bounds, across[i], 0));
        if (ink.IsEmpty) ink = new Rect(0, 0, 1, 1);
        double x = Math.Min((Wide - 30) / ink.Width, tall / ink.Height), y = Math.Min(tall / ink.Height, x * 1.55);
        return [.. Enumerable.Range(0, row.Count).Select(i => (words[row.From + i], Rings(shapes[i].Shape, new Matrix(x, 0, 0, y, (across[i] - ink.X - ink.Width / 2) * x, middle - (ink.Y + ink.Height / 2) * y))))];
    }

    /// <summary>
    /// A frame for every word, except that little ones share, with each other or with the word they lead up to, and so do words
    /// sung too fast to follow one by one: (first word, how many).
    /// </summary>
    internal static List<(int From, int Count)> Stack(IReadOnlyList<Word> words)
    {
        var rows = new List<(int, int)>();
        for (int i = 0; i < words.Count;)
        {
            int from = i, letters = Bare(words[i++].Text).Length;
            for (; i < words.Count; i++)
            {
                Word before = words[i - 1], word = words[i];
                int more = Bare(word.Text).Length;
                bool quick = word.Start - words[from].Start < 0.3;
                bool joins = word.Glued ? letters + more <= 4
                    : !Pauses(before) && (quick && letters + more <= 10 || IsMinor(before) && (IsMinor(word) ? letters + more <= 8 : letters <= 3 && letters + more <= 9));
                if (!joins) break;
                letters += more;
            }
            rows.Add((from, i - from));
        }
        return rows;
    }
}

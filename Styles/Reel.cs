using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace WordGlow;

/// <summary>
/// Type on a turning drum, large rows and small. Each word flips up as it is sung, on a block of colour, and words that name
/// something bring a picture. Every new row rolls the ones before it back over the top.
/// </summary>
public sealed class ReelStyle : LyricStyle
{
    const double Radius = 250;
    const double Lead = 0.07, Long = 99;   // Lead: seconds a word starts to move before it is sung

    sealed class Card
    {
        public required Word Word;
        public required double Until;   // when its block goes
        public required double Left, Right, Size, Foot;   // across from the row's middle; Foot is how far the block reaches below the baseline
        public required List<(Point[][] Rings, double Middle, UIElement? Shade)> Letters;
        public Point[][]? Picture;
        public double PictureX, Lean;
        public double Far => Picture is null ? Right : PictureX + Size * 0.35;
        public UIElement? PictureShade;
        public bool Seen;
    }

    sealed class Row
    {
        public required int Line;
        public required double Top, Base, Bottom;   // places round the drum
        public required List<Card> Cards;
        public Spring Shift;   // keeps the words sung so far centred
    }

    readonly Easel _easel;
    readonly Canvas _shades = new();
    readonly List<Row> _rows = [];
    Spring _roll, _middle, _yaw, _pitch, _lean;
    (double Yaw, double Pitch, double Lean) _pose;
    Matrix3D _view;
    double _t;
    int _line = -1, _word = -1;

    public ReelStyle() => _easel = new Easel(Paint);

    public override string Name => "Reel";
    public override Size Design => new(760, 320);
    public override double Gloom => 0.72;
    public override double Cameo => 1.7;
    public override Palette Own { get; } = Palette.Of("#E0607F", "#FFB08A", "#FBE9EE", "#1B060C",
        ("#A81E42", 0.02, 0.25), ("#1A0710", 0.45, 0.1), ("#5C1230", 0.95, 0.2), ("#12060A", 0.6, 0.6), ("#8E1A38", 0.05, 0.95), ("#3A0C1E", 0.95, 0.95));

    /// <summary>The size of the large type: a little smaller on the desktop, where the words lie over other things.</summary>
    double Big => Place == Place.Stage ? 138 : 106;

    /// <summary>Pale accents, such as yellow, carry dark type; the rest are deepened until white reads on them.</summary>
    bool Pale => (0.3 * Colours.Accent.R * Colours.Accent.R + 0.59 * Colours.Accent.G * Colours.Accent.G + 0.11 * Colours.Accent.B * Colours.Accent.B) / 65025 > 0.48;
    Color Block => Pale ? Colours.Accent : Palette.Mix(Colours.Accent, Colours.Ink, 0.2);
    Color Hot => Pale ? Colours.Ink : Colors.White;
    Color Sung => Palette.Mix(Colours.Accent, Colours.Text, 0.4);

    public override void Reset()
    {
        Page.Children.Clear();
        _shades.Children.Clear();
        _rows.Clear();
        (_roll, _middle, _yaw, _pitch, _lean) = (default, default, default, default, default);
        (_line, _word) = (-1, -1);
    }

    public override void Render(IReadOnlyList<Line> lines, int index, double t, double dt)
    {
        if (index != _line && Math.Abs(t - _t) > 0.3) Reset();   // after a break or a jump in the song, the last line doesn't come back
        if (Page.Children.Count == 0)
        {
            Page.Children.Add(_shades);
            Page.Children.Add(_easel);
        }
        if (Lrc.NextSungIndex(lines, index + 1) is int next and >= 0 && lines[next].Start - t is > 0 and < 0.16) index = next;   // a line rolls in just before it is sung
        bool fresh = _rows.Count == 0;
        if (index != _line)
        {
            Add(lines[index], index);
            (_line, _word) = (index, -1);
        }
        _t = t;

        // Up to three rows of the line stay in view, down to the newest. Until its first word, the line before stays.
        int last = Math.Max(0, _rows.FindLastIndex(row => row.Line != _line || row.Cards[0].Word.Start - 0.16 <= t)), first = last;
        double tallest = Place == Place.Stage ? Room.Height : Room.Height - 44;
        double Tall(int from) => 2 * Radius * Math.Sin((_rows[last].Bottom - _rows[from].Top) / 2 / Radius);   // as seen, round the drum
        while (first > 0 && last - first < 2 && _rows[first - 1].Line == _rows[last].Line && Tall(first - 1) <= tallest) first--;
        double top = _rows[first].Top, bottom = _rows[last].Bottom, half = Tall(first) / 2;
        double centre = Place switch { Place.Top => 14 + half, Place.Bottom => Room.Height - 14 - half, _ => Room.Height / 2 };
        if (fresh) (_roll.Value, _middle.Value) = ((top + bottom) / 2, centre);
        _roll.Pull((top + bottom) / 2, dt, 120, 17);
        _middle.Pull(centre, dt, 120, 17);

        // Every word swings the view another way.
        var words = lines[index].Words;
        int word = Enumerable.Range(0, words.Count).LastOrDefault(w => words[w].Start - Lead <= t, -1);
        if (word != _word)
        {
            var random = new Random(index * 7919 + word);
            int side = word % 2 == 0 ? 1 : -1;
            _pose = (side * (7 + 9 * random.NextDouble()), 14 * (random.NextDouble() - 0.5), -side * 3 * random.NextDouble());
            _word = word;
        }
        _view = Matrix3D.Identity;
        _view.Rotate(new Quaternion(new Vector3D(0, 0, 1), _lean.Pull(_pose.Lean, dt, 45, 9)));
        _view.Rotate(new Quaternion(new Vector3D(0, 1, 0), _yaw.Pull(_pose.Yaw, dt, 45, 9) + 3 * Math.Sin(t * 0.9)));
        _view.Rotate(new Quaternion(new Vector3D(1, 0, 0), _pitch.Pull(_pose.Pitch, dt, 45, 9) + 2 * Math.Sin(t * 0.7 + 1)));
        _view.Append(new Matrix3D(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 1 / 950.0, 0, 0, 0, 1));   // perspective, from 950 units away
        _view.Append(new Matrix3D(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, Room.Width / 2, _middle.Value, 0, 1));

        for (int i = _rows.Count - 1; i >= 0; i--)
        {
            var row = _rows[i];
            bool gone = row.Line != _line && _rows.Count > 1 && Math.Abs(row.Base - _roll.Value) > Radius * 1.5;
            if (row.Cards.FindAll(card => Since(row, card) > 0) is { Count: > 0 } sung)
            {
                double shift = -(sung.Min(card => card.Left) + sung.Max(card => card.Far)) / 2;
                if (!sung.Exists(card => card.Seen)) row.Shift.Value = shift;
                row.Shift.Pull(shift, dt, 160, 20);
            }
            foreach (var card in row.Cards)
            {
                double since = Since(row, card), fade = Fade(row), off = Sweep(card, since).Off;
                foreach (var (_, middle, shade) in card.Letters) Cast(shade, row, middle, fade * off);   // on its block a word needs none
                Cast(card.PictureShade, row, card.PictureX, fade * Smooth((since - 0.15) / 0.2));
            }
            if (!gone) continue;
            foreach (var card in row.Cards)
            {
                foreach (var (_, _, shade) in card.Letters) _shades.Children.Remove(shade);
                _shades.Children.Remove(card.PictureShade);
            }
            _rows.RemoveAt(i);
        }
        _easel.InvalidateVisual();
    }

    /// <summary>Lays the soft shade of a letter or picture under it, turned and squeezed as it is.</summary>
    void Cast(UIElement? shade, Row row, double x, double opacity)
    {
        if (shade is null) return;
        shade.Opacity = opacity;
        Point at = See(row, x, 0);
        Vector across = See(row, x + 1, 0) - at, down = See(row, x, 1) - at;
        shade.RenderTransform = new MatrixTransform(across.X, across.Y, down.X, down.Y, at.X - across.X * x, at.Y - across.Y * x);
    }

    /// <summary>How far a word's block has swept on, from the left, and off again, to the right.</summary>
    (double On, double Off) Sweep(Card card, double since) => (Smooth(since / 0.16), since == Long ? 1 : Smooth((_t - card.Until) / 0.16));

    /// <summary>Seconds since a word began to move. Words already sung stay so when the song jumps back past them.</summary>
    double Since(Row row, Card card)
    {
        double since = _t - card.Word.Start + Lead;
        return since <= 0 && row.Line != _line && card.Seen ? Long : since;
    }

    /// <summary>How much of a row shows: it fades as it rolls away, and before an edge of the overlay cuts it off, unless that is the edge of the screen.</summary>
    double Fade(Row row)
    {
        double angle = Math.Abs((row.Top + row.Bottom) / 2 - _roll.Value) / Radius;
        if (angle > 1.3) return 0;
        double top = See(row, 0, row.Top - row.Base).Y, bottom = See(row, 0, row.Bottom - row.Base).Y;
        double clear = Place switch { Place.Stage => top + 40, Place.Top => Math.Min(bottom + 8, Room.Height - bottom), Place.Bottom => top, _ => Math.Min(top, Room.Height - bottom) };
        return (1 - Smooth((angle - 0.75) / 0.45)) * Smooth((clear - 8) / 22);
    }

    /// <summary>Where a point of a row shows: so far across, so far below the baseline, and so far out from the drum's face.</summary>
    Point See(Row row, double x, double y, double rise = 0)
    {
        x += row.Shift.Value;
        double angle = (row.Base + y - _roll.Value) / Radius, r = Radius + rise - x * x / 1900;   // the drum is a barrel: its ends fall away
        var seen = _view.Transform(new Point3D(x, r * Math.Sin(angle), Radius - r * Math.Cos(angle)));
        return new Point(seen.X, seen.Y);
    }

    /// <summary>From 0 to 1 on a spring, so long after it was let go: past the mark, back, and still.</summary>
    static double Settle(double since) => since <= 0 ? 0 : 1 - Math.Exp(-9.5 * since) * (Math.Cos(15 * since) + 0.63 * Math.Sin(15 * since));

    void Paint(DrawingContext dc)
    {
        foreach (var row in _rows)
        {
            double fade = Fade(row);
            if (fade < 0.01) continue;
            foreach (var card in row.Cards)
            {
                double since = Since(row, card);
                if (since <= 0) continue;
                card.Seen = true;
                double middle = card.Size * -0.36, shown = fade * Math.Min(1, since / 0.05);

                // A word flips up from left to right, like flaps on a station board.
                double Turned(double x) => since > 1 ? 1 : Settle(since - 0.08 * (x - card.Left) / (card.Right - card.Left));
                Point Bend(Point p)
                {
                    double turn = 1.5 * (1 - Turned(p.X)), up = p.Y - middle;
                    return See(row, p.X, middle + up * Math.Cos(turn), -up * Math.Sin(turn) + 60 * turn);
                }
                void Type(Color color, Func<double, bool> which) =>
                    Draw(dc, card.Letters.Where(letter => which(letter.Middle) && Turned(letter.Middle) > 0.05).SelectMany(letter => letter.Rings), Palette.Fade(color, shown), Bend);

                var (on, off) = Sweep(card, since);
                double pad = card.Size * 0.1, wide = card.Right - card.Left + 2 * pad, from = card.Left - pad + wide * off, to = card.Left - pad + wide * on;
                if (to - from > 0.5)
                {
                    const int Parts = 12;
                    double high = card.Size * -0.81, low = card.Foot;
                    var edge = Enumerable.Range(0, Parts + 1).Select(i => new Point(from + (to - from) * i / Parts, high)).Concat(Enumerable.Range(0, Parts + 1).Select(i => new Point(to - (to - from) * i / Parts, low)));
                    Draw(dc, [[.. edge]], Palette.Fade(Block, shown), Bend);
                }
                Type(Sung, x => x < from || x > to);
                Type(Hot, x => x >= from && x <= to);

                if (card.Picture is null || since < 0.1) continue;
                // The picture spins in just after, floating a little off the drum with a darker extruded back face.
                double grown = Settle(since - 0.1), spin = 2.8 * (1 - grown) + 1.6 * card.Lean, tilt = card.Lean + 0.07 * Math.Sin(_t * 2.3 + card.Lean * 40);
                double picAlpha = fade * Math.Min(1, (since - 0.1) / 0.05);
                Point PinAt(Point p, double lift)
                {
                    double x = grown * (p.X * Math.Cos(tilt) - p.Y * Math.Sin(tilt)), y = grown * (p.X * Math.Sin(tilt) + p.Y * Math.Cos(tilt));
                    return See(row, card.PictureX + x * Math.Cos(spin), middle + y, lift + x * Math.Sin(spin));
                }
                Draw(dc, card.Picture, Palette.Fade(Palette.Mix(Block, Colors.Black, 0.45), picAlpha), p => PinAt(p, 15));
                Draw(dc, card.Picture, Palette.Fade(Block, picAlpha), p => PinAt(p, 22));
            }
        }
    }

    static void Draw(DrawingContext dc, IEnumerable<Point[]> rings, Color color, Func<Point, Point> bend)
    {
        var shape = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var pen = shape.Open())
            foreach (var ring in rings)
            {
                pen.BeginFigure(bend(ring[0]), isFilled: true, isClosed: true);
                pen.PolyLineTo([.. ring.Skip(1).Select(bend)], isStroked: false, isSmoothJoin: false);
            }
        shape.Freeze();
        dc.DrawGeometry(Solid(color), null, shape);
    }

    /// <summary>A shape's outlines as points close enough together to be bent one by one.</summary>
    Point[][] Rings(Geometry shape, Vector move) => [.. shape.GetFlattenedPathGeometry(0.2 / Math.Max(0.2, RenderScale * Zoom), ToleranceType.Absolute).Figures
        .Select(figure => figure.Segments.SelectMany(segment => segment is PolyLineSegment many ? many.Points : [((LineSegment)segment).Point]).Prepend(figure.StartPoint).Select(p => p + move).ToArray())];

    /// <summary>Puts a line on the drum, below what is there and out of sight of it.</summary>
    void Add(Line line, int index)
    {
        var face = Pick("Segoe UI Variable Display, Segoe UI", FontWeights.Bold);
        var random = new Random(index * 7919 + line.Words.Count);
        var words = line.Words;
        var stack = Stack(words);
        int star = Stressed(words), starred = stack.FindIndex(row => star < row.From + row.Count);
        double y = _rows.Count > 0 ? _rows[^1].Bottom + Radius : 0;
        for (int r = 0; r < stack.Count; r++)
        {
            var (from, count) = stack[r];
            // The word that carries the line is big, and big and small rows take turns from there. Little words stay little.
            var little = words.Select(IsMinor).ToList();
            bool plain = Enumerable.Range(from, count).All(w => little[w]);
            double size = Big * (plain ? 0.46 : (r - starred) % 2 == 0 ? 1 : 0.58);
            var spelled = new List<(Geometry Shape, double X, double Width)>[words.Count];
            var pictures = new Geometry?[words.Count];
            var widths = new double[words.Count];
            double[] across;
            double Tall(int w) => little[w] && !plain ? size * 0.52 : size;
            while (true)
            {
                for (int w = from; w < from + count; w++)
                {
                    string text = Plain(words[w]);
                    spelled[w] = Spell(text, face, Tall(w));
                    pictures[w] = Pictures.Draw(text, Tall(w) * 0.7);
                    widths[w] = spelled[w].Max(letter => letter.X + letter.Width) + (pictures[w] is null ? 0 : Tall(w) * (w + 1 < words.Count && words[w + 1].Glued ? 1.12 : 0.9));
                }
                across = Across(words, widths, (from, count), size * 0.24);
                double wide = -2 * across.Min();
                if (wide <= Room.Width - 80 || size < 20) break;
                size *= 0.98 * (Room.Width - 80) / wide;
            }

            var row = new Row { Line = index, Top = y, Base = y + size * 0.76, Bottom = y + size * 0.76, Cards = [] };
            for (int i = 0; i < count; i++)
            {
                int w = from + i;
                double x = across[i], right = x + spelled[w].Max(letter => letter.X + letter.Width), tall = Tall(w);
                double low = Math.Max(0, spelled[w].Max(letter => letter.Shape.Bounds is { IsEmpty: false } ink ? ink.Bottom : 0));
                row.Bottom = Math.Max(row.Bottom, row.Base + low);
                var card = new Card
                {
                    Word = words[w], Until = w + 1 < words.Count ? Math.Min(words[w + 1].Start - Lead, words[w].End + 0.5) : words[w].End + 0.35,
                    Left = x, Right = right, Size = tall, Foot = low + tall * 0.09, Lean = (random.NextDouble() - 0.5) * 0.5, PictureX = right + tall * 0.58,
                    Letters = [.. spelled[w].Select(letter => (Rings(letter.Shape, new Vector(x + letter.X, 0)), x + letter.X + letter.Width / 2, Shade(letter.Shape, x + letter.X, 0, tall)))],
                };
                if (pictures[w] is { } picture) (card.Picture, card.PictureShade) = (Rings(picture, default), Shade(picture, card.PictureX, tall * -0.36, tall));
                row.Cards.Add(card);
            }
            _rows.Add(row);
            y = row.Bottom + Big * 0.24;
        }
    }

    /// <summary>What keeps a shape readable over light windows. The app window needs none.</summary>
    Canvas? Shade(Geometry shape, double x, double y, double size)
    {
        if (Place == Place.Stage) return null;
        var shade = new Canvas { Opacity = 0 };
        Put(shade, Halo(shape, size), x, y);
        _shades.Children.Add(Cached(shade, 0.4));
        return shade;
    }

    /// <summary>
    /// A row for every word, except that little ones share, with each other or with the word they lead up to, and so do words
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
                bool joins = word.Glued ? letters + more <= 6
                    : !Pauses(before) && (quick && letters + more <= 10 || IsMinor(before) && (IsMinor(word) ? letters + more <= 8 : letters <= 3 && letters + more <= 9));
                if (!joins) break;
                letters += more;
            }
            rows.Add((from, i - from));
        }
        return rows;
    }
}

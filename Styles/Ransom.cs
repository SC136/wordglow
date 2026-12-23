using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace WordGlow;

/// <summary>A ransom note: letters cut from different magazines, slapped down as they are sung. When the line ends, the glue gives.</summary>
public sealed class RansomStyle : LyricStyle
{
    // Typefaces to cut from. Half of these come with every Windows; the rest join in where Office is installed.
    static readonly (Typeface Face, bool Capitals)[] Magazines = [.. new (string Family, FontWeight Weight, FontStyle Style, bool Capitals)[]
    {
        ("Impact", FontWeights.Normal, FontStyles.Normal, true), ("Arial", FontWeights.Black, FontStyles.Normal, false), ("Georgia", FontWeights.Bold, FontStyles.Italic, false),
        ("Times New Roman", FontWeights.Bold, FontStyles.Normal, true), ("Courier New", FontWeights.Bold, FontStyles.Normal, false), ("Segoe UI", FontWeights.Black, FontStyles.Normal, false),
        ("Cooper", FontWeights.Black, FontStyles.Normal, false), ("Bodoni MT", FontWeights.Black, FontStyles.Normal, true), ("Rockwell", FontWeights.UltraBold, FontStyles.Normal, true),
        ("Old English Text MT", FontWeights.Normal, FontStyles.Normal, false), ("Playbill", FontWeights.Normal, FontStyles.Normal, true), ("Broadway", FontWeights.Normal, FontStyles.Normal, true),
        ("Franklin Gothic", FontWeights.Black, FontStyles.Normal, false), ("Elephant", FontWeights.Normal, FontStyles.Italic, false), ("Bernard MT", FontWeights.Normal, FontStyles.Normal, true),
    }.Where(m => Looks.Installed(m.Family).Length > 0).Select(m => (new Typeface(new FontFamily(m.Family), m.Style, m.Weight, FontStretches.Normal), m.Capitals))];
    static readonly Typeface Typewriter = new(new FontFamily("Courier New"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    sealed class Scrap
    {
        public required double At, Tilt, Spin, Drift;
        public required Canvas Root;
        public readonly ScaleTransform Size = new();
        public readonly RotateTransform Turn = new();
        public readonly TranslateTransform Move = new();
        public double X, Y;
    }

    sealed class Note
    {
        public required int Index;
        public readonly Canvas Panel = new();
        public readonly List<Scrap> Scraps = [];
        public readonly TranslateTransform Shake = new();
        public double Gone = -1;   // seconds since the next line took over; -1 while it is being sung
    }

    readonly List<Note> _notes = [];

    public override string Name => "Ransom";
    public override Size Design => new(760, 290);
    public override double Cameo => 1.5;
    public override bool OneFace => false;
    public override Palette Own { get; } = Palette.Of("#FFE02B", "#1FC7B6", "#FFF7E6", "#17120E",
        ("#FF3D8B", 0.25, 0.25), ("#FF8A3C", 0.95, 0.1), ("#C1126B", 0.8, 0.75), ("#4B0F6B", 0.05, 0.95), ("#F0206F", 0.5, 0.55));

    public override void Reset()
    {
        Page.Children.Clear();
        _notes.Clear();
    }

    public override void Render(IReadOnlyList<Line> lines, int index, double t, double dt)
    {
        var current = _notes.Find(note => note.Gone < 0);
        if (current?.Index != index)
        {
            if (current is not null) current.Gone = 0;
            _notes.Add(current = Paste(lines[index], index));
            Page.Children.Insert(0, current.Panel);   // the old note falls in front
        }
        for (int i = _notes.Count - 1; i >= 0; i--)
        {
            var note = _notes[i];
            if (note.Gone >= 0) note.Gone += dt;
            if (note.Gone > 0.9)
            {
                Page.Children.Remove(note.Panel);
                _notes.RemoveAt(i);
                continue;
            }
            Show(note, t);
        }
    }

    void Show(Note note, double t)
    {
        double hit = 0;
        for (int i = 0; i < note.Scraps.Count; i++)
        {
            var scrap = note.Scraps[i];
            double since = t - scrap.At;
            if (since < 0 && note.Gone < 0) { scrap.Root.Opacity = 0; continue; }
            double e = Back(since / 0.17);
            double fall = Math.Max(0, note.Gone - 0.02 * (i % 7));   // they let go one after another
            scrap.Size.ScaleX = scrap.Size.ScaleY = 1.55 - 0.55 * e;
            scrap.Turn.Angle = scrap.Tilt + 16 * (1 - e) * Math.Sign(scrap.Tilt) + 0.7 * Math.Sin(t * 1.3 + i) + scrap.Spin * fall;
            scrap.Move.X = scrap.X + scrap.Drift * fall;
            scrap.Move.Y = scrap.Y - 26 * (1 - e) - 70 * fall + 950 * fall * fall;
            scrap.Root.Opacity = since < 0 ? 0 : Math.Min(1, since / 0.05) * (1 - Smooth((fall - 0.4) / 0.3));
            if (since is >= 0 and < 0.2) hit = Math.Max(hit, Math.Exp(-since / 0.05));
        }
        note.Shake.Y = 3 * hit;   // the table jumps with every slap
    }

    Note Paste(Line line, int index)
    {
        var random = new Random(index * 7919 + line.Words.Count);   // the same line is always cut the same way
        var note = new Note { Index = index };
        var words = line.Words;
        for (double tall = 104; ; tall *= 0.9)
        {
            note.Scraps.Clear();
            note.Panel.Children.Clear();
            var cut = words.Select(word => Cut(word, tall, random)).ToList();
            var widths = cut.Select(c => c.Sum(piece => piece.Width) + 2).ToList();
            double gap = tall * 0.2, row = tall * 1.06;
            var rows = Wrap(words, widths, gap, Room.Width - 40);
            bool fits = rows.Count * row <= Room.Height - 24 && widths.Max() <= Room.Width - 30;
            if (!fits && tall > 30) continue;

            double height = rows.Count * row;
            double top = Place == Place.Top ? 16 : Place == Place.Bottom ? Room.Height - height - 16 : (Room.Height - height) / 2;
            for (int r = 0; r < rows.Count; r++)
            {
                var across = Across(words, widths, rows[r], gap);
                double lean = (random.NextDouble() - 0.5) * tall * 0.5;
                for (int i = 0; i < rows[r].Count; i++)
                {
                    int w = rows[r].From + i;
                    double x = Room.Width / 2 + across[i] + lean;
                    foreach (var (scrap, width) in cut[w])
                    {
                        scrap.X = x + width / 2;
                        scrap.Y = top + (r + 0.5) * row + (random.NextDouble() - 0.5) * tall * 0.13;
                        x += width;
                        note.Scraps.Add(scrap);
                        note.Panel.Children.Add(scrap.Root);
                    }
                }
            }
            note.Panel.RenderTransform = note.Shake;
            return note;
        }
    }

    /// <summary>Cuts a word out: letter by letter, or in one strip of typewriting for the little words.</summary>
    List<(Scrap Scrap, double Width)> Cut(Word word, double tall, Random random)
    {
        string text = Bare(word.Text) is { Length: > 0 } bare ? bare : word.Text;
        var letters = IsMinor(word) || text.Length > 13 ? [text] : Letters(text);
        var pieces = new List<(Scrap, double)>();
        double step = Math.Min(0.06, (word.End - word.Start) * 0.75 / letters.Count);
        int last = -1;
        for (int i = 0; i < letters.Count; i++)
        {
            Geometry shape;
            double size;
            bool strip = letters.Count == 1 && text.Length > 1;
            if (strip)
            {
                size = tall * (IsMinor(word) ? 0.5 : 0.62);
                shape = Draw(text.ToLowerInvariant(), Typewriter, size).Shape;
            }
            else
            {
                int pick;
                do pick = random.Next(Magazines.Length); while (pick == last && Magazines.Length > 1);
                last = pick;
                var (face, capitals) = Magazines[pick];
                // Every face's capitals stand about as tall, whatever its design size.
                size = tall * (0.6 + 0.12 * random.NextDouble()) / (face.CapsHeight > 0 ? face.CapsHeight : 0.7);
                string letter = capitals || random.NextDouble() < 0.45 ? letters[i].ToUpperInvariant() : letters[i].ToLowerInvariant();
                shape = Draw(letter, face, size).Shape;
            }
            var ink = shape.Bounds;
            if (ink.IsEmpty) continue;
            double padX = tall * (0.07 + 0.07 * random.NextDouble()), padY = tall * (0.07 + 0.08 * random.NextDouble());
            double w = ink.Width + 2 * padX, h = ink.Height + 2 * padY;
            var (paper, print) = Stock(random, strip);
            var scrapShape = Scissors(w, h, tall * 0.045, random);
            var grain = new ImageBrush(Backdrop.Noise) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 128, 128), Opacity = 0.28 };
            var root = new Canvas
            {
                Children =
                {
                    new Path { Data = scrapShape, Fill = Solid(paper), Stroke = Solid(Palette.Fade(Colors.White, 0.5)), StrokeThickness = 0.8, Effect = new DropShadowEffect { BlurRadius = 9, ShadowDepth = 3.5, Direction = 290, Opacity = 0.5 } },
                    new Path { Data = scrapShape, Fill = grain },
                    new Path { Data = shape, Fill = Solid(print), RenderTransform = new TranslateTransform(-ink.X - ink.Width / 2, -ink.Y - ink.Height / 2) },
                },
            };
            // Occasional translucent masking-tape strip pinning down larger cutouts.
            if (!strip && random.NextDouble() < 0.2)
            {
                double side = random.NextDouble() < 0.5 ? -1 : 1;
                var tape = new Rectangle
                {
                    Width = tall * 0.34, Height = tall * 0.11, RadiusX = 1, RadiusY = 1,
                    Fill = Solid(Color.FromArgb(0x78, 0xF5, 0xE8, 0xC4)),
                    Stroke = Solid(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), StrokeThickness = 0.6,
                    RenderTransform = new RotateTransform(side * (24 + random.NextDouble() * 14)),
                };
                Put(root, tape, side * (w * 0.32) - tape.Width / 2, -h * 0.48);
            }
            var scrap = new Scrap
            {
                Root = Cached(root),
                At = word.Start - 0.07 + i * step,
                Tilt = (random.NextDouble() - 0.5) * (strip ? 9 : 17),
                Spin = (random.NextDouble() - 0.5) * 260,
                Drift = (random.NextDouble() - 0.5) * 260,
            };
            root.RenderTransform = new TransformGroup { Children = { scrap.Size, scrap.Turn, scrap.Move } };
            pieces.Add((scrap, w * 0.96));   // edges overlap a little
        }
        return pieces;
    }

    /// <summary>A paper and an ink that reads on it.</summary>
    (Color Paper, Color Print) Stock(Random random, bool strip)
    {
        var black = Color.FromRgb(0x17, 0x13, 0x10);
        var cream = Color.FromRgb(0xF6, 0xEC, 0xD6);
        (Color, Color)[] papers = [(cream, black), (black, cream), (Colours.Accent, black), (Colors.White, black), (Colours.Second, black), (black, Colours.Accent), (Color.FromRgb(0xE2, 0x2B, 0x2B), Colors.White)];
        return papers[random.Next(strip ? 2 : papers.Length)];
    }

    /// <summary>A rectangle as scissors leave it: no corner square, no side quite straight.</summary>
    static Geometry Scissors(double w, double h, double wobble, Random random)
    {
        double J() => (random.NextDouble() - 0.5) * 2 * wobble;
        var points = new List<Point>
        {
            new(-w / 2 + J(), -h / 2 + J()), new((random.NextDouble() - 0.5) * w * 0.5, -h / 2 + J() * 0.5), new(w / 2 + J(), -h / 2 + J()),
            new(w / 2 + J(), h / 2 + J()), new((random.NextDouble() - 0.5) * w * 0.5, h / 2 + J() * 0.5), new(-w / 2 + J(), h / 2 + J()),
        };
        var shape = new PathGeometry([new PathFigure(points[0], points.Skip(1).Select(p => new LineSegment(p, true)), closed: true)]);
        shape.Freeze();
        return shape;
    }
}

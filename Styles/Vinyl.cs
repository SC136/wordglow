using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace WordGlow;

/// <summary>A record rises over the edge of the screen like a sun, and the lyrics ride round its rim, each word turning to the top as it is sung.</summary>
public sealed class VinylStyle : LyricStyle
{
    const double Radius = 560, Lift = 9, Near = 3, Size = 66;   // Lift: how far the words stand off the rim. Near: how close their accents may come

    sealed class Cell
    {
        public required Word Word;
        public required UIElement Dim, Lit, Shine, Hot;
    }

    sealed class Ring
    {
        public required int Index;
        public required (Word Word, double Angle, double Wide)[] Words;   // where each word's middle is and how much it takes up, in degrees round the ring
        public readonly Canvas Panel = new();
        public readonly List<Cell> Cells = [];
        public double Alpha, Offset;   // Offset: where on the record this line was written
    }

    readonly List<Ring> _rings = [];
    readonly Canvas _spinner = new();
    readonly RotateTransform _turn = new(), _dust = new(), _sheen = new();
    Spring _angle;
    bool _built;
    int _at = -1;

    public override string Name => "Vinyl";
    public override Size Design => new(900, 236);
    public override double Cameo => 2.7;
    public override Palette Own { get; } = Palette.Of("#FFC44D", "#FF7A45", "#FFF3DC", "#2A1005",
        ("#2B0F08", 0.05, 0.05), ("#B8431A", 0.35, 0.3), ("#F0A03C", 0.75, 0.15), ("#1F5A52", 1.0, 0.75), ("#5E1E12", 0.5, 0.8), ("#153A38", 0.05, 0.95));

    /// <summary>+1 when the record rises from the bottom, −1 when it hangs from the top of the screen.</summary>
    double Up => Place == Place.Top ? -1 : 1;

    Point Centre => new(Room.Width / 2, Place == Place.Top ? 118 - Radius : Place == Place.Stage ? Room.Height * 0.5 + Radius : Room.Height - 118 + Radius);

    public override void Reset()
    {
        Page.Children.Clear();
        (_spinner.Parent as Panel)?.Children.Remove(_spinner);   // it goes on the next record too
        _spinner.Children.Clear();
        _rings.Clear();
        _built = false;
        _at = -1;
    }

    public override void Render(IReadOnlyList<Line> lines, int index, double t, double dt)
    {
        if (!_built) Press();
        int way = Way(lines[index].Text);
        if (index != _at)
        {
            bool jump = _at < 0;
            _at = index;
            var ring = Write(lines[index], index, way);
            // Each line is written further round the record, so the next one comes round as the last leaves.
            ring.Offset = jump ? 0 : _angle.Value + way * 64;
            ring.Panel.RenderTransform = new RotateTransform(Up * ring.Offset);
            _rings.Add(ring);
            _spinner.Children.Add(ring.Panel);
            if (jump) _angle = new() { Value = ring.Words[0].Angle - way * 26 };
        }

        var current = _rings[^1];
        var (word, target, wide) = current.Words[Math.Max(0, Array.FindLastIndex(current.Words, w => t >= w.Word.Start - 0.1))];
        // Short lines sit still in the middle; long ones turn so the word being sung is near the top.
        double half = Math.Abs(current.Words[^1].Angle - current.Words[0].Angle) / 2, centre = (current.Words[^1].Angle + current.Words[0].Angle) / 2;
        target = current.Offset + centre + (target - centre) * Math.Clamp((half - 9) / 14, 0.25, 0.85);
        // A word longer than the part of the rim that shows goes past as it is sung.
        target += way * Math.Max(0, wide - 60) * (Math.Clamp((t - word.Start) / Math.Max(0.1, word.End - word.Start), 0, 1) - 0.5);
        double at = _angle.Pull(target, dt, 60, 12);
        _turn.Angle = -Up * at;
        _dust.Angle = -Up * at - Up * t * 9;
        _sheen.Angle = 1.6 * Math.Sin(t * 1.1);   // the light slides a little, as it does on a warped record

        for (int i = _rings.Count - 1; i >= 0; i--)
        {
            var ring = _rings[i];
            ring.Alpha = Approach(ring.Alpha, i == _rings.Count - 1 ? 1 : 0, dt, i == _rings.Count - 1 ? 10 : 7);
            ring.Panel.Opacity = ring.Alpha;
            if (i < _rings.Count - 1 && ring.Alpha < 0.02)
            {
                _spinner.Children.Remove(ring.Panel);
                _rings.RemoveAt(i);
                continue;
            }
            foreach (var cell in ring.Cells)
            {
                double on = Smooth((t - cell.Word.Start + 0.05) / 0.12), over = Smooth((t - cell.Word.End) / 0.3);
                cell.Shine.Opacity = cell.Hot.Opacity = on * (1 - over);
                cell.Lit.Opacity = on;
                cell.Dim.Opacity = 1 - on;
            }
        }
    }

    Ring Write(Line line, int index, int way)
    {
        var face = Pick("Cooper, Arial Rounded MT, Segoe UI Black", FontWeights.Black);
        double cap = Size * (face.CapsHeight > 0 ? face.CapsHeight : 0.7);
        // The baseline runs round the rim; hung from the top, the letters stand on the inside of the curve instead.
        double baseline = Radius + (Up > 0 ? Lift : Near + Reach(line.Words.Select(word => Draw(word.Text, face, Size).Shape), Lift - Near + cap, 0).Up), perDegree = baseline * Math.PI / 180;
        double angle = 0, gap = Size * 0.3 / perDegree;
        var ring = new Ring { Index = index, Words = new (Word, double, double)[line.Words.Count] };
        var halos = new Canvas();
        ring.Panel.Children.Add(Cached(halos, 0.4));
        for (int w = 0; w < ring.Words.Length; w++)
        {
            var word = line.Words[w];
            if (w > 0 && !word.Glued) angle += gap;
            var letters = Spell(word.Text, face, Size);
            // Letters that join come as one piece. That is bent itself, or a long word would leave the rim and run out of the box.
            if (letters.Count == 1 && word.Text.Length > 1) letters[0] = letters[0] with { Shape = Curve(letters[0].Shape, letters[0].Width / 2, Up * baseline) };
            double start = angle;
            angle += letters.Max(letter => letter.X + letter.Width) / perDegree;
            double middle = (start + angle) / 2;
            ring.Words[w] = (word, way * middle, angle - start);

            // The word's letters, bent round the rim about its own middle.
            Canvas Bend(Func<Geometry, Path> draw)
            {
                var bent = new Canvas();
                foreach (var (shape, x, width) in letters)
                {
                    var letter = draw(shape);
                    letter.RenderTransform = new MatrixTransform(Around(Up * (start + (x + width / 2) / perDegree - middle), new Vector(-width / 2, -Up * baseline)));
                    bent.Children.Add(letter);
                }
                return bent;
            }
            var place = new RotateTransform(Up * way * middle);
            var halo = Bend(shape => Halo(shape, Size));
            halo.RenderTransform = place;
            halos.Children.Add(halo);
            var shine = Bend(shape => Fill(shape, Colours.Accent));
            shine.Effect = Blur(22);
            var cell = new Cell
            {
                Word = word,
                Dim = Cached(Bend(shape => Fill(shape, Palette.Fade(Colours.Text, Place == Place.Stage ? 0.42 : 0.55)))),
                Lit = Cached(Bend(shape => Fill(shape, Colours.Text))),
                Shine = Cached(new Canvas { Children = { shine } }, 0.4),
                Hot = Cached(Bend(shape => Fill(shape, Colours.Accent))),
            };
            ring.Panel.Children.Add(new Canvas { Children = { cell.Dim, cell.Lit, cell.Shine, cell.Hot }, RenderTransform = place });
            ring.Cells.Add(cell);
        }
        return ring;
    }

    /// <summary>Bends a shape round a circle whose centre is this far below the middle of its baseline, or above it if less than 0.</summary>
    internal static Geometry Curve(Geometry shape, double middle, double centre)
    {
        var flat = shape.GetFlattenedPathGeometry(0.05, ToleranceType.Absolute);
        var bent = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var pen = bent.Open())
            foreach (var figure in flat.Figures)
            {
                var from = figure.StartPoint;
                pen.BeginFigure(Bend(from), true, true);
                foreach (var to in figure.Segments.SelectMany(s => s is PolyLineSegment many ? many.Points : [((LineSegment)s).Point]))
                {
                    int steps = (int)Math.Ceiling((to - from).Length / 8);   // straight edges bend too
                    for (int i = 1; i <= steps; i++) pen.LineTo(Bend(from + (to - from) * i / steps), true, false);
                    from = to;
                }
            }
        bent.Freeze();
        return bent;

        Point Bend(Point p)
        {
            var (sin, cos) = Math.SinCos((p.X - middle) / centre);
            return new Point(middle + (centre - p.Y) * sin, centre - (centre - p.Y) * cos);
        }
    }

    static Matrix Around(double degrees, Vector from)
    {
        var m = Matrix.Identity;
        m.Translate(from.X, from.Y);
        m.Rotate(degrees);
        return m;
    }

    /// <summary>Builds the record. Only the part that can show is drawn; the light on it stays put while specks of dust turn with it.</summary>
    void Press()
    {
        _built = true;
        // In the middle of the screen there is no edge to hide the rest of the record, so it fades out.
        Root.OpacityMask = Place == Place.Middle ? new LinearGradientBrush(Colors.Black, Colors.Transparent, new Point(0, Root.Height * 0.62), new Point(0, Root.Height)) { MappingMode = BrushMappingMode.Absolute } : null;
        double scale = Math.Min(1.6, RenderScale * Zoom), wide = Math.Min(2 * Radius, Root.Width / Zoom + 40), tall = Math.Min(2 * Radius, Root.Height / Zoom);
        var disc = new Image { Source = Groove(Colours, wide, tall, scale), Width = wide, Height = tall, RenderTransformOrigin = new Point(0.5, Radius / tall), RenderTransform = _sheen };
        RenderOptions.SetBitmapScalingMode(disc, BitmapScalingMode.HighQuality);
        Canvas.SetLeft(disc, -wide / 2);
        Canvas.SetTop(disc, -Radius);
        // The record's shadow is a gradient: blurring something this big takes 50 MB of graphics memory.
        const double Soft = 40, Out = Radius + Soft;
        var shade = new Ellipse
        {
            Width = 2 * Out, Height = 2 * Out,
            Fill = new RadialGradientBrush([.. Enumerable.Range(0, 9).Select(i => new GradientStop(Palette.Fade(Colors.Black, 0.45 * (1 - Smooth(i / 8.0))), (Radius - Soft + i * Soft / 4) / Out))]),
        };
        Canvas.SetLeft(shade, -Out);
        Canvas.SetTop(shade, -Out);

        var specks = new Canvas { RenderTransform = _dust };
        var random = new Random(3);
        for (int i = 0; i < 150; i++)
        {
            double r = Radius - 12 - random.NextDouble() * 260, a = random.NextDouble() * Math.Tau, s = 0.5 + random.NextDouble() * 1.1;
            var speck = new Ellipse { Width = s * (1 + 5 * random.NextDouble()), Height = s, Fill = Solid(Palette.Fade(Colours.Text, 0.1 + 0.25 * random.NextDouble())), RenderTransform = new MatrixTransform(Around(a * 180 / Math.PI, new Vector(0, -r))) };
            specks.Children.Add(speck);
        }

        var record = new Canvas { Children = { disc, specks } };
        if (Up < 0) record.RenderTransform = new ScaleTransform(1, -1);
        _spinner.RenderTransform = _turn;
        var place = new Canvas { Children = { shade, record, _spinner } };
        Canvas.SetLeft(place, Centre.X);
        Canvas.SetTop(place, Centre.Y);
        Page.Children.Add(place);
    }

    /// <summary>The top of a record, lit from two sides: thousands of fine grooves catch the light in streaks.</summary>
    static BitmapSource Groove(Palette colours, double wide, double tall, double scale)
    {
        int columns = (int)(wide * scale), rows = (int)(tall * scale);
        var random = new Random(8);
        var ridges = Enumerable.Range(0, 4096).Select(_ => random.NextDouble()).ToArray();
        var pixels = new int[columns * rows];
        double[] gaps = [0.955, 0.83, 0.715, 0.60, 0.49];
        Parallel.For(0, rows, row =>
        {
            double y = Radius - (row + 0.5) / scale;
            for (int column = 0, at = row * columns; column < columns; column++, at++)
            {
                double x = (column + 0.5) / scale - wide / 2, r = Math.Sqrt(x * x + y * y), cover = Math.Clamp((Radius - r) * scale + 0.5, 0, 1);
                if (cover <= 0) continue;
                if (r < Radius * 0.34)
                {
                    // The paper label, for windows tall enough to show it.
                    double shine = r < 9 ? 0.05 : Math.Abs(r / Radius - 0.31) < 0.002 || Math.Abs(r / Radius - 0.12) < 0.002 ? 0.45 : 0.72 - 0.0004 * (Radius - y);
                    pixels[at] = 255 << 24 | (int)(colours.Accent.R * shine) << 16 | (int)(colours.Accent.G * shine) << 8 | (int)(colours.Accent.B * shine);
                    continue;
                }
                double angle = Math.Atan2(x, y);   // 0 at the top
                double fine = ridges[(int)(r * 1.7) & 4095], broad = ridges[(int)(r * 0.31) & 4095 ^ 77];
                bool gap = gaps.Any(g => Math.Abs(r / Radius - g) < 0.0035);
                double cut = gap ? 0.1 : 0.45 + 0.4 * fine + 0.3 * broad;
                double left = Math.Exp(-Math.Pow((angle + 0.42) / 0.13, 2)) + 0.4 * Math.Exp(-Math.Pow((angle + 0.42) / 0.34, 2));
                double right = Math.Exp(-Math.Pow((angle - 0.5) / 0.1, 2)) + 0.4 * Math.Exp(-Math.Pow((angle - 0.5) / 0.3, 2));
                double faint = 0.16 * Math.Exp(-Math.Pow(angle / 0.12, 2));
                double rim = 0.75 * Math.Exp(-Math.Pow((Radius - 2.2 - r) / 1.3, 2)) + 0.18 * Math.Exp(-Math.Pow((Radius - 8 - r) / 2.2, 2));
                double a = 0.5 * left * cut + rim * 0.55, b = 0.44 * right * cut + rim * 0.25, w = faint * cut;
                int Channel(byte accent, byte second) => (int)Math.Clamp(13 + 7 * fine + a * accent + b * second + w * 255, 0, 255);
                int alpha = (int)(255 * cover);
                pixels[at] = alpha << 24 | (int)(Channel(colours.Accent.R, colours.Second.R) * cover) << 16 | (int)(Channel(colours.Accent.G, colours.Second.G) * cover) << 8 | (int)(Channel(colours.Accent.B, colours.Second.B) * cover);
            }
        });
        var bitmap = BitmapSource.Create(columns, rows, 96, 96, PixelFormats.Pbgra32, null, pixels, columns * 4);
        bitmap.Freeze();
        return bitmap;
    }
}

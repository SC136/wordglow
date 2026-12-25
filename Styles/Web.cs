using System.Windows;
using System.Windows.Media;

namespace WordGlow;

/// <summary>Words suspended across an ethereal web of delicate tension threads that pluck and glow as each word is sung.</summary>
public sealed class WebStyle : LyricStyle
{
    sealed record Node(Word Word, Point Anchor, Geometry Shape, double Width, double Size, double Seed);

    readonly Easel _easel;
    readonly List<Node> _nodes = [];
    int _line = -1;
    double _t;

    bool Stage => Place == Place.Stage;

    public WebStyle() => _easel = new Easel(Paint);

    public override string Name => "Web";
    public override Size Design => new(880, 290);
    public override double Gloom => 0.36;
    public override double Cameo => 2.5;
    public override Palette Own { get; } = Palette.Of("#A5B4FC", "#F472B6", "#F8FAFC", "#111026",
        ("#0B0B1E", 0.08, 0.12), ("#1E1B4B", 0.48, 0.28), ("#3B0764", 0.88, 0.35), ("#0F172A", 0.2, 0.9), ("#312E81", 0.86, 0.9));

    public override void Reset()
    {
        Page.Children.Clear();
        _nodes.Clear();
        _line = -1;
    }

    public override void Render(IReadOnlyList<Line> lines, int index, double t, double dt)
    {
        if (Page.Children.Count == 0) Page.Children.Add(_easel);
        if (index != _line)
        {
            Build(lines[index], index);
            _line = index;
        }
        _t = t;
        _easel.InvalidateVisual();
    }

    void Build(Line line, int index)
    {
        _nodes.Clear();
        if (line.Words.Count == 0) return;

        var random = new Random(index * 9173 + line.Words.Count);
        var face = Pick("Segoe UI Variable Display, Segoe UI", FontWeights.SemiBold);
        int n = line.Words.Count;
        double padX = Stage ? 115 : 80;
        double padY = Stage ? 88 : 54;
        double usableW = Math.Max(120, Room.Width - padX * 2);
        double usableH = Math.Max(60, Room.Height - padY * 2);

        // Arrange words in a staggered zig-zag weave across two or three horizontal bands.
        int bands = n >= 6 ? 3 : n >= 3 ? 2 : 1;
        double baseSize = Stage ? (n > 7 ? 42 : 52) : (n > 6 ? 30 : 38);
        for (int i = 0; i < n; i++)
        {
            var word = line.Words[i];
            double fracX = n == 1 ? 0.5 : (double)i / (n - 1);
            int band = bands switch
            {
                3 => (i % 3) switch { 0 => 1, 1 => 0, _ => 2 },
                2 => i % 2,
                _ => 0,
            };
            double fracY = bands == 1 ? 0.5 : (double)band / (bands - 1);
            double jitterX = (random.NextDouble() - 0.5) * usableW * 0.05;
            double jitterY = (random.NextDouble() - 0.5) * usableH * 0.14;
            double x = Math.Clamp(padX + fracX * usableW + jitterX, padX, Room.Width - padX);
            double y = Math.Clamp(padY + fracY * usableH + jitterY, padY, Room.Height - padY);
            double size = IsMinor(word) ? baseSize * 0.78 : baseSize;
            var (shape, width) = Draw(Plain(word), face, size);
            _nodes.Add(new Node(word, new Point(x, y), shape, width, size, random.NextDouble() * Math.Tau));
        }
    }

    Point FloatAt(Node node) => new(
        node.Anchor.X + 4 * Math.Sin(_t * 0.9 + node.Seed),
        node.Anchor.Y + 5 * Math.Cos(_t * 0.7 + node.Seed * 1.3));

    void Paint(DrawingContext dc)
    {
        if (_nodes.Count == 0) return;

        var pts = _nodes.Select(FloatAt).ToArray();
        double w = Room.Width, h = Room.Height;

        // Subtle outer web anchors radiating from edge nodes toward the stage perimeter.
        for (int i = 0; i < _nodes.Count; i++)
        {
            if (i != 0 && i != _nodes.Count - 1 && i % 2 != 0) continue;
            var p = pts[i];
            var edge = p.Y < h * 0.5 ? new Point(p.X + (p.X - w / 2) * 0.25, -20) : new Point(p.X + (p.X - w / 2) * 0.25, h + 20);
            dc.DrawLine(new Pen(Solid(Palette.Fade(Colours.Text, 0.08 + 0.05 * Pulse)), 0.8), p, edge);
        }

        // Cross-links between non-adjacent nodes create the delicate gossamer lattice.
        for (int i = 0; i < _nodes.Count; i++)
            for (int j = i + 2; j < Math.Min(_nodes.Count, i + 4); j++)
            {
                double lit = Smooth((_t - _nodes[j].Word.Start + 0.1) / 0.2);
                double alpha = 0.07 + 0.11 * lit;
                dc.DrawLine(new Pen(Solid(Palette.Fade(Colours.Second, alpha)), 0.8), pts[i], pts[j]);
            }

        // Primary curved elastic filaments between consecutive words that pluck when sung.
        for (int i = 1; i < _nodes.Count; i++)
        {
            var a = pts[i - 1];
            var b = pts[i];
            double since = _t - _nodes[i].Word.Start + 0.05;
            double lit = Smooth(since / 0.14);
            double pluck = since is > 0 and < 0.7 ? Math.Exp(-since * 4.5) * Math.Sin(since * 26) * 14 * (1 + 0.4 * Pulse) : 0;
            var mid = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2 + pluck + 10 * Math.Sin(_t + i));

            var curve = new PathGeometry([new PathFigure(a, [new QuadraticBezierSegment(mid, b, true)], false)]);
            curve.Freeze();
            if (lit > 0.05)
                dc.DrawGeometry(null, new Pen(Solid(Palette.Fade(Colours.Accent, 0.28 * lit)), 3.2), curve);
            dc.DrawGeometry(null, new Pen(Solid(Palette.Fade(Palette.Mix(Colours.Text, Colours.Accent, lit * 0.65), 0.14 + 0.56 * lit)), 1.25), curve);
        }

        // Render glowing anchor pins and words.
        for (int i = 0; i < _nodes.Count; i++)
        {
            var node = _nodes[i];
            var p = pts[i];
            double since = _t - node.Word.Start + 0.05;
            double on = Smooth(since / 0.12);
            double active = on * (1 - Smooth((_t - node.Word.End) / 0.3));
            double scale = 1 + 0.24 * active;

            // Node pin & halo above the word.
            double r = 3.2 + 2.8 * active + 1.4 * Pulse;
            if (on > 0.05)
                dc.DrawEllipse(new RadialGradientBrush(Palette.Fade(Colours.Accent, 0.52 * (0.4 + 0.6 * active)), Palette.Fade(Colours.Accent, 0)), null, p, r * 4.5, r * 4.5);
            dc.DrawEllipse(Solid(Palette.Fade(on > 0.1 ? Colors.White : Colours.Text, 0.35 + 0.65 * on)), null, p, r, r);

            // Position each word outward from the web interior so connecting filaments never cross through glyphs.
            double neighborY = 0;
            int count = 0;
            if (i > 0) { neighborY += pts[i - 1].Y; count++; }
            if (i + 1 < _nodes.Count) { neighborY += pts[i + 1].Y; count++; }
            bool above = count == 0 ? p.Y < h * 0.5 : p.Y <= neighborY / count;
            double textY = p.Y + (above ? -node.Size * 0.48 : node.Size * 1.05);
            dc.PushTransform(new TranslateTransform(p.X, textY));
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.PushTransform(new TranslateTransform(-node.Width / 2, 0));

            if (!Stage)
                dc.DrawGeometry(null, new Pen(Solid(Palette.Fade(Colors.Black, 0.65)), node.Size * 0.14) { LineJoin = PenLineJoin.Round }, node.Shape);
            if (active > 0.05)
                dc.DrawEllipse(new RadialGradientBrush(Palette.Fade(Colours.Accent, 0.32 * active), Palette.Fade(Colours.Accent, 0)), null, new Point(node.Width / 2, -node.Size * 0.3), Math.Max(node.Size * 0.9, node.Width * 0.72), node.Size * 0.72);

            Color color = on > 0 ? Palette.Mix(Colours.Text, Colors.White, active * 0.6) : Palette.Fade(Colours.Text, 0.28);
            dc.DrawGeometry(Solid(on > 0 ? Palette.Fade(color, 0.45 + 0.55 * on) : color), null, node.Shape);
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }
    }
}

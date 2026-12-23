using System.Windows;
using System.Windows.Media;

namespace WordGlow;

/// <summary>An organic stem grows smoothly across the screen, sprouting curved twigs, glowing leaves, and lyrics as each word is sung.</summary>
public sealed class BranchesStyle : LyricStyle
{
    sealed record Bud(Word Word, double StemX, int Side, double TwigLen, Geometry Shape, double Width, double Size, double Seed);

    readonly Easel _easel;
    readonly List<Bud> _buds = [];
    int _line = -1;
    double _t;

    bool Stage => Place == Place.Stage;

    public BranchesStyle() => _easel = new Easel(Paint);

    public override string Name => "Branches";
    public override Size Design => new(900, 270);
    public override double Gloom => 0.22;
    public override double Cameo => 2.6;
    public override Palette Own { get; } = Palette.Of("#6EE7B7", "#FDE68A", "#F0FDF4", "#062118",
        ("#051C16", 0.08, 0.12), ("#0F3D2E", 0.48, 0.25), ("#14532D", 0.88, 0.4), ("#071A17", 0.2, 0.92), ("#1D4E3E", 0.85, 0.9));

    public override void Reset()
    {
        Page.Children.Clear();
        _buds.Clear();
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
        _buds.Clear();
        if (line.Words.Count == 0) return;

        var random = new Random(index * 6299 + line.Words.Count);
        var face = Pick("Georgia, Segoe UI Variable Display", FontWeights.Normal, FontStyles.Italic);
        int n = line.Words.Count;
        double padX = Stage ? 115 : 85;
        double usableW = Math.Max(120, Room.Width - padX * 2);
        double baseSize = Stage ? (n > 7 ? 42 : 52) : (n > 6 ? 29 : 36);

        for (int i = 0; i < n; i++)
        {
            var word = line.Words[i];
            double stemX = n == 1 ? Room.Width / 2 : padX + usableW * i / (n - 1);
            int side = i % 2 == 0 ? -1 : 1;
            double twigLen = (Stage ? 70 : 44) + random.NextDouble() * (Stage ? 22 : 12);
            double size = IsMinor(word) ? baseSize * 0.78 : baseSize;
            var (shape, width) = Draw(Plain(word), face, size);
            _buds.Add(new Bud(word, stemX, side, twigLen, shape, width, size, random.NextDouble() * Math.Tau));
        }
    }

    double StemY(double x, double centerY) => centerY + (Stage ? 18 : 9) * Math.Sin(x / Math.Max(1, Room.Width) * Math.Tau * 0.85 + 0.4);

    void Paint(DrawingContext dc)
    {
        if (_buds.Count == 0) return;
        double w = Room.Width, h = Room.Height;
        double centerY = h * 0.5;

        // Calculate stem growth progress from the line's words.
        double startX = 24;
        double endX = w - 24;
        double tipX = startX;
        double tFirst = _buds[0].Word.Start - 0.15;
        double tLast = _buds[^1].Word.End;
        double span = Math.Max(0.25, tLast - tFirst);
        double overall = Smooth((_t - tFirst) / span);
        tipX = startX + (endX - startX) * Math.Max(0.06, overall);

        // Faint un-grown stem guide on the stage.
        var fullStem = new StreamGeometry();
        using (var ctx = fullStem.Open())
        {
            for (int s = 0; s <= 48; s++)
            {
                double x = startX + (endX - startX) * s / 48;
                var pt = new Point(x, StemY(x, centerY));
                if (s == 0) ctx.BeginFigure(pt, false, false);
                else ctx.LineTo(pt, true, false);
            }
        }
        fullStem.Freeze();
        dc.DrawGeometry(null, new Pen(Solid(Palette.Fade(Colours.Accent, 0.12)), Stage ? 2 : 1.4), fullStem);

        // Growing luminous stem.
        var grownStem = new StreamGeometry();
        using (var ctx = grownStem.Open())
        {
            for (int s = 0; s <= 48; s++)
            {
                double x = startX + (tipX - startX) * s / 48;
                var pt = new Point(x, StemY(x, centerY));
                if (s == 0) ctx.BeginFigure(pt, false, false);
                else ctx.LineTo(pt, true, false);
            }
        }
        grownStem.Freeze();
        dc.DrawGeometry(null, new Pen(Solid(Palette.Fade(Colours.Accent, 0.25)), Stage ? 8 : 5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, grownStem);
        dc.DrawGeometry(null, new Pen(new LinearGradientBrush(Palette.Fade(Colours.Accent, 0.85), Palette.Fade(Colours.Second, 0.9), new Point(0, 0), new Point(1, 0)), Stage ? 2.8 : 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, grownStem);

        // Draw each sprouting twig, pair of leaves, blossom glow, and word.
        foreach (var bud in _buds)
        {
            double since = _t - bud.Word.Start + 0.08;
            if (since <= 0) continue;
            double grow = Smooth(since / 0.26);
            double active = grow * (1 - Smooth((_t - bud.Word.End) / 0.34));
            double sway = 3.5 * Math.Sin(_t * 1.4 + bud.Seed);

            var root = new Point(bud.StemX, StemY(bud.StemX, centerY));
            var tip = new Point(bud.StemX + sway * grow, root.Y + bud.Side * bud.TwigLen * grow);
            var ctrl = new Point(bud.StemX + bud.Side * 18 * grow, (root.Y + tip.Y) / 2);

            var twig = new PathGeometry([new PathFigure(root, [new QuadraticBezierSegment(ctrl, tip, true)], false)]);
            twig.Freeze();
            dc.DrawGeometry(null, new Pen(Solid(Palette.Fade(Colours.Accent, 0.68 * grow)), Stage ? 2 : 1.5) { EndLineCap = PenLineCap.Round }, twig);

            // Two dainty leaves sprouting halfway up the twig.
            double leafSize = (Stage ? 13 : 9) * Smooth((since - 0.06) / 0.24) * (1 + 0.14 * Pulse);
            if (leafSize > 0.5)
            {
                var leafBase = new Point((root.X + tip.X) * 0.5, (root.Y + tip.Y) * 0.5);
                foreach (double dir in new[] { -1.0, 1.0 })
                {
                    var leaf = new StreamGeometry();
                    using (var lctx = leaf.Open())
                    {
                        lctx.BeginFigure(leafBase, true, true);
                        lctx.QuadraticBezierTo(
                            new Point(leafBase.X + dir * leafSize * 1.3, leafBase.Y + bud.Side * leafSize * 0.2),
                            new Point(leafBase.X + dir * leafSize * 1.5, leafBase.Y + bud.Side * leafSize * 0.9), true, false);
                        lctx.QuadraticBezierTo(
                            new Point(leafBase.X + dir * leafSize * 0.4, leafBase.Y + bud.Side * leafSize * 0.8),
                            leafBase, true, false);
                    }
                    leaf.Freeze();
                    dc.DrawGeometry(Solid(Palette.Fade(Colours.Accent, 0.48 * grow)), null, leaf);
                }
            }

            // Glowing blossom bud right at the twig tip.
            double bloom = (Stage ? 5.5 : 4) * grow + 3.5 * active;
            dc.DrawEllipse(new RadialGradientBrush(Palette.Fade(Colours.Second, 0.55 * (0.35 + 0.65 * active)), Palette.Fade(Colours.Second, 0)), null, tip, bloom * 3.8, bloom * 3.8);
            dc.DrawEllipse(Solid(Palette.Fade(Palette.Mix(Colours.Second, Colors.White, 0.5), 0.9 * grow)), null, tip, bloom, bloom);

            // Word floating cleanly beyond the blossom tip.
            double wordY = tip.Y + (bud.Side < 0 ? -bud.Size * 0.42 : bud.Size * 0.98);
            double scale = 0.88 + 0.12 * grow + 0.1 * active;
            double wordX = Math.Clamp(tip.X, bud.Width / 2 + 16, w - bud.Width / 2 - 16);

            dc.PushTransform(new TranslateTransform(wordX, wordY));
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.PushTransform(new TranslateTransform(-bud.Width / 2, 0));

            if (!Stage)
                dc.DrawGeometry(null, new Pen(Solid(Palette.Fade(Colors.Black, 0.6 * grow)), bud.Size * 0.14) { LineJoin = PenLineJoin.Round }, bud.Shape);
            if (active > 0.04)
                dc.DrawEllipse(new RadialGradientBrush(Palette.Fade(Colours.Accent, 0.28 * active), Palette.Fade(Colours.Accent, 0)), null, new Point(bud.Width / 2, -bud.Size * 0.28), Math.Max(bud.Size * 0.9, bud.Width * 0.72), bud.Size * 0.72);

            Color ink = Palette.Mix(Colours.Text, Palette.Mix(Colours.Second, Colors.White, 0.45), active * 0.6);
            dc.DrawGeometry(Solid(Palette.Fade(ink, grow)), null, bud.Shape);
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }
    }
}

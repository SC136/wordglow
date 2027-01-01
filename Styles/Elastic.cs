using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WordGlow;

/// <summary>
/// A poster that never sits still: every row of type is stretched to fill the same block, and the row being sung swells
/// while the others give way. When the line changes, new rows push the old ones out of the block.
/// </summary>
public sealed class ElasticStyle : LyricStyle
{
    const double Size = 100, Gap = 7;

    sealed class Strip
    {
        public required int Line;
        public required List<(Word Word, Geometry Shape)> Words;   // set in one row, from x = 0, with the letters' tops at y = 0 and their feet at 1
        public required double Width, Natural;   // Natural: how tall it would stand unstretched, at full width
        public Spring Weight;
        public bool Leaving;
    }

    readonly Easel _easel;
    readonly List<Strip> _strips = [];
    double _t;
    int _line = -1;
    bool _skipped;

    public ElasticStyle() => _easel = new Easel(Paint);

    public override string Name => "Elastic";
    public override Size Design => new(600, 250);
    public override double Cameo => 1;
    public override Palette Own { get; } = Palette.Of("#FFD42E", "#FF7A2E", "#FFF3E2", "#2B0509",
        ("#7E0A1C", 0.02, 0.05), ("#EE2B12", 0.32, 0.3), ("#FF6A1F", 0.85, 0.12), ("#C40F2A", 0.7, 0.7), ("#3A0514", 0.1, 0.98), ("#F5480F", 0.98, 0.95));

    public override void Reset()
    {
        Page.Children.Clear();
        _strips.Clear();
        _line = -1;
    }

    public override void Render(IReadOnlyList<Line> lines, int index, double t, double dt)
    {
        if (Page.Children.Count == 0) Page.Children.Add(_easel);
        bool first = _strips.Count == 0;
        if (index != _line)
        {
            foreach (var strip in _strips) strip.Leaving = true;
            bool back = index < _line;
            _strips.InsertRange(back ? 0 : _strips.Count, Build(lines[index], index));
            _line = index;
        }
        _t = t;
        foreach (var strip in _strips)
        {
            // Rows keep most of their natural proportions; the one being sung takes twice its share.
            double share = strip.Leaving ? 0 : Math.Pow(strip.Natural, 0.55) * (Sung(strip, t) ? 2.3 : 1) * (1 + 0.05 * Math.Sin(t * 1.9 + strip.Width));
            if (first) strip.Weight.Value = share;
            strip.Weight.Pull(share, dt, 150, 17);
        }
        _strips.RemoveAll(strip => strip.Leaving && strip.Weight.Value < 0.15 && Math.Abs(strip.Weight.Speed) < 3);
        // Reshaping every letter is work. Rows that have settled only breathe, and every other frame does for that.
        _skipped = !_skipped && _strips.All(strip => Math.Abs(strip.Weight.Speed) < 6);
        if (!_skipped) _easel.InvalidateVisual();
    }

    static bool Sung(Strip strip, double t) => t >= strip.Words[0].Word.Start - 0.06 && t < strip.Words[^1].Word.End + 0.05;

    /// <summary>The rectangle the type fills.</summary>
    Rect Block()
    {
        double width = Math.Min(Room.Width - 24, Design.Width * 1.16), height = Place == Place.Stage ? Math.Min(Room.Height - 8, Design.Height) : Design.Height - 30;
        double y = Place == Place.Top ? 12 : Place == Place.Bottom ? Room.Height - height - 18 : (Room.Height - height) / 2;
        return new Rect((Room.Width - width) / 2, y, width, height);
    }

    void Paint(DrawingContext dc)
    {
        var block = Block();
        double total = _strips.Sum(strip => Math.Max(0, strip.Weight.Value)), y = block.Y;
        if (total <= 0) return;
        double seen = _strips.Sum(strip => Math.Min(1, Math.Max(0, strip.Weight.Value)));   // rows that are opening or closing open their gaps too
        double height = block.Height - Gap * Math.Max(0, seen - 1);
        var letters = new List<(Word Word, Geometry Shape, bool Leaving)>();
        foreach (var strip in _strips)
        {
            double weight = Math.Max(0, strip.Weight.Value), tall = height * weight / total;
            if (tall > 0.8)
            {
                // Stretching the shape rather than the drawing keeps outlines even while the letters deform.
                var stretch = new MatrixTransform(block.Width / strip.Width, 0, 0, tall, block.X, y);
                stretch.Freeze();
                foreach (var (word, shape) in strip.Words) letters.Add((word, new GeometryGroup { Children = { shape }, Transform = stretch, FillRule = FillRule.Nonzero }, strip.Leaving));
            }
            y += tall + Gap * Math.Min(1, weight);
        }
        if (Place != Place.Stage)
        {
            // On the desktop the block is cut out like a sticker, so it reads over anything.
            var border = new Pen(Solid(Colours.Ink), 13) { LineJoin = PenLineJoin.Round };
            foreach (var (_, shape, _) in letters) dc.DrawGeometry(null, border, shape);
        }
        foreach (var (word, shape, leaving) in letters)
        {
            double on = Smooth((_t - word.Start + 0.05) / 0.09), over = leaving ? 1 : Smooth((_t - word.End) / 0.25);
            if (on < 1) dc.DrawGeometry(Solid(Palette.Fade(Colours.Text, 0.1 * (1 - on))), new Pen(Solid(Palette.Fade(Colours.Text, 0.62 * (1 - on))), 1.1) { LineJoin = PenLineJoin.Round }, shape);
            if (on > 0) dc.DrawGeometry(Solid(Palette.Fade(Palette.Mix(Colours.Accent, Colours.Text, over), on)), null, shape);
        }
    }

    List<Strip> Build(Line line, int index)
    {
        var face = Pick("Impact, Arial Black", FontWeights.Normal);
        double cap = Size * (face.CapsHeight > 0 ? face.CapsHeight : 0.72);
        var words = line.Words;
        var set = words.Select(word => Draw(Bare(word.Text).ToUpperInvariant() is { Length: > 0 } text ? text : word.Text, face, Size)).ToList();
        var widths = set.Select(s => s.Width).ToList();
        double gap = Size * 0.2;
        var block = Block();
        double hair = cap * 0.03;   // how far round letters always stand out
        var reach = set.Select(s => Reach([s.Shape], cap + hair, hair)).ToList();

        // Try every number of rows; keep the one whose letters need the least stretching to fill the block.
        List<(int From, int Count)> best = [(0, words.Count)];
        double least = double.MaxValue;
        for (double max = widths.Max(); max < widths.Sum() + gap * words.Count + 1; max *= 1.08)
        {
            var rows = Wrap(words, widths, gap, max);
            double natural = rows.Sum(row => (Tall(row).Up + Tall(row).Down) * block.Width / RowWidth(row)), fit = Math.Abs(Math.Log(natural / (block.Height - Gap * (rows.Count - 1)))) + rows.Count * 0.02;
            if (fit < least) (least, best) = (fit, rows);
        }

        return best.Select(row =>
        {
            var parts = new List<(Word, Geometry)>();
            var across = Across(words, widths, row, gap);
            var (up, down) = Tall(row);
            double left = double.MaxValue, right = double.MinValue;
            for (int i = 0; i < row.Count; i++)
            {
                var ink = set[row.From + i].Shape.Bounds;
                if (ink.IsEmpty) continue;
                left = Math.Min(left, across[i] + ink.Left);
                right = Math.Max(right, across[i] + ink.Right);
            }
            if (left >= right) (left, right) = (0, 1);
            for (int i = 0; i < row.Count; i++)
            {
                var shape = set[row.From + i].Shape.Clone();
                // From the row's own x to 0–width, and from its height to 0–1, so painting only has to stretch it.
                shape.Transform = new MatrixTransform(1, 0, 0, 1 / (up + down), across[i] - left, up / (up + down));
                shape.Freeze();
                parts.Add((words[row.From + i], shape));
            }
            return new Strip { Line = index, Words = parts, Width = right - left, Natural = (up + down) * block.Width / (right - left) };
        }).ToList();

        // A row is as tall as its capitals, or as their accents and whatever else stands out.
        (double Up, double Down) Tall((int From, int Count) row)
        {
            var own = reach.GetRange(row.From, row.Count);
            return (own.Max(r => r.Up) - hair, own.Max(r => r.Down) - hair);
        }

        double RowWidth((int From, int Count) row) =>
            Enumerable.Range(row.From, row.Count).Sum(i => widths[i] + (i > row.From && !words[i].Glued ? gap : 0));
    }
}

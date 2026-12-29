using System.Windows;
using System.Windows.Media;

namespace WordGlow;

/// <summary>A retro analog cassette tape shell with spinning spoked reels, beat-reactive VU bars, and lyrics printed across its label.</summary>
public sealed class CassetteStyle : LyricStyle
{
    sealed record CachedLayout(int Index, double LabelW, double TextH, double Size, List<(Geometry Shape, double Width)> Words, List<double> Widths, List<(int From, int Count)> Rows, double Gap);

    readonly Easel _easel;
    IReadOnlyList<Line>? _lines;
    CachedLayout? _layout;
    int _index = -1;
    double _t;

    bool Stage => Place == Place.Stage;

    public CassetteStyle() => _easel = new Easel(Paint);

    public override string Name => "Cassette";
    public override Size Design => new(760, 260);
    public override double Gloom => 0.25;
    public override double Cameo => 1.8;
    public override Palette Own { get; } = Palette.Of("#FF6B35", "#FFD166", "#FFF3E0", "#1E1410",
        ("#1D100C", 0.08, 0.12), ("#5C2214", 0.42, 0.28), ("#9A3412", 0.88, 0.35), ("#1A1412", 0.22, 0.92), ("#431407", 0.88, 0.9));

    public override void Reset()
    {
        Page.Children.Clear();
        _lines = null;
        _layout = null;
        _index = -1;
    }

    public override void Render(IReadOnlyList<Line> lines, int index, double t, double dt)
    {
        if (Page.Children.Count == 0) Page.Children.Add(_easel);
        if (!ReferenceEquals(lines, _lines) || index != _index) _layout = null;
        _lines = lines;
        _index = index;
        _t = t;
        _easel.InvalidateVisual();
    }

    CachedLayout GetLayout(Line line, double maxTextW, double textSpaceH)
    {
        if (_layout is { } c && c.Index == _index && Math.Abs(c.LabelW - maxTextW) < 0.5 && Math.Abs(c.TextH - textSpaceH) < 0.5)
            return c;

        var face = Pick("Rockwell, Georgia, Segoe UI", FontWeights.Bold);
        double size = Math.Min(Stage ? 40 : 28, textSpaceH * 0.62);
        while (true)
        {
            var words = line.Words.Select(word => Draw(word.Text, face, size)).ToList();
            var widths = words.Select(s => s.Width).ToList();
            double gap = size * 0.26;
            var rows = Wrap(line.Words, widths, gap, maxTextW);
            double totalH = rows.Count * size * 1.18;
            bool fits = totalH <= textSpaceH && widths.Max() <= maxTextW;
            if (fits || size <= 10.5)
            {
                _layout = new CachedLayout(_index, maxTextW, textSpaceH, size, words, widths, rows, gap);
                return _layout;
            }
            size *= 0.88;
        }
    }

    void Paint(DrawingContext dc)
    {
        if (_lines is null || _index < 0 || _index >= _lines.Count) return;
        var line = _lines[_index];
        double w = Room.Width, h = Room.Height;
        double cw = Math.Min(w - (Stage ? 120 : 32), Stage ? 720 : 660);
        double ch = Math.Min(h - 20, cw * (Stage ? 0.56 : 0.42));
        double x = (w - cw) / 2;
        double y = Place switch { Place.Top => 10, Place.Bottom => h - ch - 10, _ => (h - ch) / 2 };

        // Outer dark cassette shell & subtle specular rim.
        var body = new Rect(x, y, cw, ch);
        dc.DrawRoundedRectangle(Solid(Color.FromArgb(0xF0, 0x16, 0x15, 0x18)), new Pen(new LinearGradientBrush(Color.FromArgb(0x66, 255, 255, 255), Color.FromArgb(0x1E, 255, 255, 255), new Point(0, 0), new Point(1, 1)), 1.6), body, 18, 18);

        // Corner screws.
        double sOff = 14;
        foreach (var (sx, sy) in new[] { (x + sOff, y + sOff), (x + cw - sOff, y + sOff), (x + sOff, y + ch - sOff), (x + cw - sOff, y + ch - sOff) })
        {
            dc.DrawEllipse(Solid(Color.FromRgb(0x3A, 0x38, 0x40)), null, new Point(sx, sy), 4.5, 4.5);
            dc.DrawLine(new Pen(Solid(Color.FromRgb(0x16, 0x15, 0x18)), 1.1), new Point(sx - 3, sy - 2), new Point(sx + 3, sy + 2));
        }

        // Cream printed label card across the upper portion of the tape.
        double pad = cw * 0.055;
        double labelH = ch * (Stage ? 0.74 : 0.78);
        var label = new Rect(x + pad, y + ch * 0.07, cw - pad * 2, labelH);
        dc.DrawRoundedRectangle(Solid(Color.FromRgb(0xF5, 0xEB, 0xD6)), null, label, 10, 10);

        // Bold accent stripe band across top of the label.
        double stripeH = labelH * (Stage ? 0.14 : 0.10);
        dc.PushClip(new RectangleGeometry(label, 10, 10));
        dc.DrawRectangle(Solid(Colours.Accent), null, new Rect(label.X, label.Y, label.Width, stripeH));
        dc.DrawRectangle(Solid(Colours.Second), null, new Rect(label.X, label.Y + stripeH, label.Width, stripeH * 0.45));
        dc.Pop();

        // Dark central tape window with two spinning spoked reels.
        double winW = label.Width * 0.74;
        double winH = label.Height * (Stage ? 0.34 : 0.30);
        var win = new Rect(x + (cw - winW) / 2, label.Y + labelH - winH - (Stage ? 18 : 8), winW, winH);
        dc.DrawRoundedRectangle(Solid(Color.FromRgb(0x12, 0x11, 0x14)), new Pen(Solid(Color.FromArgb(0x60, 0x00, 0x00, 0x00)), 1.5), win, winH / 2, winH / 2);

        double reelR = winH * 0.38;
        double reelOffset = winW * 0.27;
        double spin = _t * 95;
        foreach (double rx in new[] { win.X + winW / 2 - reelOffset, win.X + winW / 2 + reelOffset })
        {
            double ry = win.Y + winH / 2;
            dc.DrawEllipse(Solid(Color.FromRgb(0x2B, 0x1D, 0x19)), null, new Point(rx, ry), reelR * 1.45, reelR * 1.45);
            dc.DrawEllipse(Solid(Color.FromRgb(0xEE, 0xE6, 0xD6)), null, new Point(rx, ry), reelR, reelR);
            for (int k = 0; k < 6; k++)
            {
                double ang = (spin + k * 60) * Math.PI / 180;
                var p1 = new Point(rx + Math.Cos(ang) * reelR * 0.38, ry + Math.Sin(ang) * reelR * 0.38);
                var p2 = new Point(rx + Math.Cos(ang) * reelR * 0.85, ry + Math.Sin(ang) * reelR * 0.85);
                dc.DrawLine(new Pen(Solid(Color.FromRgb(0x16, 0x15, 0x18)), 2.2), p1, p2);
            }
            dc.DrawEllipse(Solid(Color.FromRgb(0x16, 0x15, 0x18)), null, new Point(rx, ry), reelR * 0.34, reelR * 0.34);
        }

        // Miniature glowing VU meter between the two reels reacting to Pulse.
        int bars = 7;
        double vuW = winW * 0.2, vuX = win.X + (winW - vuW) / 2, vuY = win.Y + winH * 0.7;
        double barStep = vuW / bars;
        for (int b = 0; b < bars; b++)
        {
            double wave = 0.25 + 0.55 * Math.Abs(Math.Sin(_t * 4.5 + b * 0.85)) * (0.55 + 0.65 * Pulse);
            double bh = winH * 0.42 * Math.Clamp(wave, 0.15, 1);
            Color col = b >= 5 ? Colours.Second : Colours.Accent;
            dc.DrawRoundedRectangle(Solid(col), null, new Rect(vuX + b * barStep + 1, vuY - bh, Math.Max(2, barStep - 3), bh), 1.5, 1.5);
        }

        // Printed lyrics across the upper cream label, inked word-by-word as sung.
        if (line.Words.Count > 0)
        {
            double maxTextW = label.Width - 28;
            double textTop = label.Y + stripeH * 1.45 + 6;
            double textSpaceH = Math.Max(24, win.Y - textTop - 6);
            var lay = GetLayout(line, maxTextW, textSpaceH);
            double rowH = lay.Size * 1.18;
            double startY = textTop + (textSpaceH - lay.Rows.Count * rowH) / 2;
            dc.PushClip(new RectangleGeometry(new Rect(label.X + 8, textTop, label.Width - 16, textSpaceH)));
            for (int r = 0; r < lay.Rows.Count; r++)
            {
                var across = Across(line.Words, lay.Widths, lay.Rows[r], lay.Gap);
                double by = startY + r * rowH + lay.Size * 0.88;
                for (int i = 0; i < lay.Rows[r].Count; i++)
                {
                    int idx = lay.Rows[r].From + i;
                    var word = line.Words[idx];
                    double on = Smooth((_t - word.Start + 0.04) / 0.12);
                    double active = on * (1 - Smooth((_t - word.End) / 0.25));
                    Color ink = on > 0 ? Palette.Mix(Color.FromRgb(0x1C, 0x16, 0x14), Palette.Mix(Colours.Accent, Color.FromRgb(0x1C, 0x16, 0x14), 0.3), active) : Color.FromArgb(0x52, 0x1C, 0x16, 0x14);
                    dc.PushTransform(new TranslateTransform(label.X + label.Width / 2 + across[i], by));
                    dc.DrawGeometry(Solid(ink), null, lay.Words[idx].Shape);
                    dc.Pop();
                }
            }
            dc.Pop();
        }
    }
}

using System.Windows;
using System.Windows.Media;

namespace WordGlow;

/// <summary>Warm glowing lyrics with drifting embers rising upward and flaring bright as each word is sung.</summary>
public sealed class EmberStyle : LyricStyle
{
    sealed class Spark
    {
        public double X, Y, Vx, Vy, Life, MaxLife, Size;
        public bool Hot;
    }

    readonly Easel _easel;
    readonly List<Spark> _sparks = [];
    readonly Random _rng = new(77);
    IReadOnlyList<Line>? _lines;
    int _index = -1, _lastWord = -1;
    double _t;

    bool Stage => Place == Place.Stage;

    public EmberStyle() => _easel = new Easel(Paint);

    public override string Name => "Ember";
    public override Size Design => new(900, 220);
    public override double Gloom => 0.36;
    public override double Cameo => 2.8;
    public override Palette Own { get; } = Palette.Of("#FF7A18", "#FFE066", "#FFF5E6", "#1C0800",
        ("#140503", 0.08, 0.1), ("#4F1408", 0.45, 0.25), ("#8C2406", 0.85, 0.7), ("#120504", 0.2, 0.92), ("#3D0E06", 0.9, 0.95));

    public override void Reset()
    {
        Page.Children.Clear();
        _sparks.Clear();
        _lines = null;
        _index = -1;
        _lastWord = -1;
    }

    public override void Render(IReadOnlyList<Line> lines, int index, double t, double dt)
    {
        if (Page.Children.Count == 0) Page.Children.Add(_easel);
        _lines = lines;
        if (index != _index) { _index = index; _lastWord = -1; }
        _t = t;

        // Ambient rising embers drifting from below.
        double targetAmbient = Stage ? 42 : 16;
        while (_sparks.Count < targetAmbient && _rng.NextDouble() < 0.45)
            _sparks.Add(new Spark
            {
                X = _rng.NextDouble() * Room.Width,
                Y = Room.Height + 10 + _rng.NextDouble() * 40,
                Vx = (_rng.NextDouble() - 0.5) * 28,
                Vy = -(36 + _rng.NextDouble() * 68),
                MaxLife = 2.0 + _rng.NextDouble() * 2.8,
                Size = 1.6 + _rng.NextDouble() * 3.0,
                Hot = _rng.NextDouble() < 0.4,
            });

        // Burst sparks when each new word ignites.
        var line = lines[index];
        int activeWord = Enumerable.Range(0, line.Words.Count).LastOrDefault(i => t >= line.Words[i].Start - 0.04, -1);
        if (activeWord >= 0 && activeWord != _lastWord)
        {
            _lastWord = activeWord;
            int burst = Stage ? 10 : 5;
            double bx = Room.Width * (line.Words.Count <= 1 ? 0.5 : 0.2 + 0.6 * activeWord / (line.Words.Count - 1));
            double by = Room.Height * 0.5;
            for (int k = 0; k < burst && _sparks.Count < 140; k++)
                _sparks.Add(new Spark
                {
                    X = bx + (_rng.NextDouble() - 0.5) * 90,
                    Y = by + (_rng.NextDouble() - 0.5) * 26,
                    Vx = (_rng.NextDouble() - 0.5) * 85,
                    Vy = -(65 + _rng.NextDouble() * 115),
                    MaxLife = 0.9 + _rng.NextDouble() * 1.4,
                    Size = 2.2 + _rng.NextDouble() * 3.6,
                    Hot = true,
                });
        }

        for (int i = _sparks.Count - 1; i >= 0; i--)
        {
            var s = _sparks[i];
            s.Life += dt;
            s.X += (s.Vx + 18 * Math.Sin(t * 2.1 + i)) * dt;
            s.Y += s.Vy * dt * (1 + 0.35 * Pulse);
            if (s.Life >= s.MaxLife || s.Y < -60) _sparks.RemoveAt(i);
        }
        _easel.InvalidateVisual();
    }

    void Paint(DrawingContext dc)
    {
        if (_lines is null || _index < 0 || _index >= _lines.Count) return;
        double w = Room.Width, h = Room.Height;

        // Warm hearth glow from below.
        if (Stage)
        {
            dc.DrawEllipse(
                new RadialGradientBrush(Palette.Fade(Colours.Accent, 0.22 + 0.1 * Pulse), Palette.Fade(Colours.Accent, 0)),
                null, new Point(w / 2, h * 0.98), w * 0.72, h * 0.58);
        }

        // Draw drifting embers behind and around the text.
        foreach (var s in _sparks)
        {
            double p = s.Life / s.MaxLife;
            double alpha = Math.Sin(Math.PI * Math.Clamp(p, 0, 1)) * (s.Hot ? 0.95 : 0.58);
            Color col = s.Hot ? Palette.Mix(Colours.Second, Colors.White, 0.35) : Colours.Accent;
            double r = s.Size * (1 - 0.4 * p);
            dc.DrawEllipse(new RadialGradientBrush(Palette.Fade(col, alpha * 0.65), Palette.Fade(col, 0)), null, new Point(s.X, s.Y), r * 3.8, r * 3.8);
            dc.DrawEllipse(Solid(Palette.Fade(Palette.Mix(col, Colors.White, 0.5), alpha)), null, new Point(s.X, s.Y), r, r);
        }

        var line = _lines[_index];
        if (line.Words.Count == 0) return;

        var face = Pick("Georgia, Segoe UI Variable Display", FontWeights.Bold);
        double size = Stage ? 68 : 46;
        var set = line.Words.Select(word => Draw(word.Text, face, size)).ToList();
        var widths = set.Select(s => s.Width).ToList();
        double gap = size * 0.3;
        var rows = Wrap(line.Words, widths, gap, w - (Stage ? 100 : 54));
        if (rows.Count > 2 && size > 26)
        {
            size *= 0.8;
            set = [.. line.Words.Select(word => Draw(word.Text, face, size))];
            widths = [.. set.Select(s => s.Width)];
            gap = size * 0.3;
            rows = Wrap(line.Words, widths, gap, w - (Stage ? 100 : 54));
        }

        double rowH = size * 1.18;
        double startY = Place switch { Place.Top => 20, Place.Bottom => h - rows.Count * rowH - 18, _ => (h - rows.Count * rowH) / 2 };

        for (int r = 0; r < rows.Count; r++)
        {
            var across = Across(line.Words, widths, rows[r], gap);
            double by = startY + r * rowH + size * 0.88;
            for (int i = 0; i < rows[r].Count; i++)
            {
                int idx = rows[r].From + i;
                var word = line.Words[idx];
                double on = Smooth((_t - word.Start + 0.05) / 0.14);
                double active = on * (1 - Smooth((_t - word.End) / 0.38));
                double ww = widths[idx];
                double lift = -size * 0.07 * active;

                dc.PushTransform(new TranslateTransform(w / 2 + across[i], by + lift));
                if (!Stage)
                    dc.DrawGeometry(null, new Pen(Solid(Palette.Fade(Colors.Black, 0.72)), size * 0.15) { LineJoin = PenLineJoin.Round }, set[idx].Shape);
                if (active > 0.03)
                    dc.DrawEllipse(new RadialGradientBrush(Palette.Fade(Colours.Accent, 0.45 * active), Palette.Fade(Colours.Accent, 0)), null, new Point(ww / 2, -size * 0.3), Math.Max(size * 0.9, ww * 0.78), size * 0.78);

                Brush fill = active > 0.1
                    ? new LinearGradientBrush(Colors.White, Palette.Mix(Colours.Second, Colours.Accent, 0.4), new Point(0, 0), new Point(0, 1))
                    : on > 0
                        ? Solid(Palette.Mix(Colours.Text, Colours.Accent, 0.22))
                        : Solid(Palette.Fade(Colours.Text, 0.34));
                dc.DrawGeometry(fill, null, set[idx].Shape);
                dc.Pop();
            }
        }
    }
}

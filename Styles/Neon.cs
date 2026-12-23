using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace WordGlow;

/// <summary>A neon sign: the line hangs there in dark glass, and each word stutters alight as it is sung.</summary>
public sealed class NeonStyle : LyricStyle
{
    sealed class Tube
    {
        public required Word Word;
        public required UIElement[] Lit;
        public required UIElement Wash;
        public required double Seed;
    }

    sealed class Sign
    {
        public required int Index;
        public readonly Canvas Panel = new();
        public readonly List<Tube> Tubes = [];
        public double Age, Gone = -1;
    }

    readonly List<Sign> _signs = [];

    public override string Name => "Neon";
    public override Size Design => new(800, 250);
    public override double Gloom => 0.42;
    public override double Cameo => 2.5;
    public override Palette Own { get; } = Palette.Of("#FF2D9B", "#1FE0FF", "#FFF0FA", "#1C0216",
        ("#0A0618", 0.1, 0.1), ("#3B0F6E", 0.75, 0.25), ("#0B0A26", 0.45, 0.55), ("#7A1160", 0.95, 0.9), ("#0A1B45", 0.05, 0.9));

    public override void Reset()
    {
        Page.Children.Clear();
        _signs.Clear();
    }

    public override void Render(IReadOnlyList<Line> lines, int index, double t, double dt)
    {
        var current = _signs.Find(sign => sign.Gone < 0);
        if (current?.Index != index)
        {
            if (current is not null) current.Gone = 0;
            _signs.Add(current = Hang(lines[index], index));
            Page.Children.Add(current.Panel);
        }
        for (int i = _signs.Count - 1; i >= 0; i--)
        {
            var sign = _signs[i];
            sign.Age += dt;
            if (sign.Gone >= 0) sign.Gone += dt;
            if (sign.Gone > 0.34)
            {
                Page.Children.Remove(sign.Panel);
                _signs.RemoveAt(i);
                continue;
            }
            Show(sign, t);
        }
    }

    static void Show(Sign sign, double t)
    {
        double off = sign.Gone < 0 ? 1 : Stutter(0.34 - sign.Gone, 0.4);   // the power dips and dies
        foreach (var tube in sign.Tubes)
        {
            double since = t - tube.Word.Start + 0.05;
            double surge = since is > 0 and < 0.14 ? 1 + 0.25 * Math.Exp(-since / 0.04) : 1;
            double on = since <= 0 ? 0 : Stutter(since, tube.Seed) * (1 - 0.05 * Math.Pow(Math.Sin(t * 37 + tube.Seed * 60), 8)) * off;   // then a faint mains hum
            foreach (var layer in tube.Lit) layer.Opacity = Math.Min(1, on * surge);
            tube.Wash.Opacity = on;
        }
        sign.Panel.Opacity = Smooth(sign.Age / 0.25) * (sign.Gone < 0 ? 1 : 1 - Smooth((sign.Gone - 0.14) / 0.2));
    }

    /// <summary>How bright a tube is this long after the switch: a flash, a dropout, another flash, then steady.</summary>
    static double Stutter(double since, double seed)
    {
        double s = since / (0.75 + 0.5 * seed);
        return s < 0.045 ? 0.9 : s < 0.085 ? 0.12 : s < 0.13 ? 1 : s < 0.155 ? 0.35 : 1;
    }

    Sign Hang(Line line, int index)
    {
        var random = new Random(index * 7919 + line.Words.Count);
        var sign = new Sign { Index = index };
        var words = line.Words;
        int star = Stressed(words);
        var script = Pick("Harlow Solid, Segoe Script", FontWeights.Normal, Face.Length > 0 ? FontStyles.Normal : FontStyles.Italic);
        for (double size = 104; ; size *= 0.93)
        {
            var set = words.Select(word => Draw(word.Text, script, size)).ToList();
            var widths = set.Select(s => s.Width).ToList();
            double gap = size * 0.24, row = size * 1.02;
            var rows = Wrap(words, widths, gap, Room.Width - 70);
            if ((rows.Count * row > Room.Height - 40 || widths.Max() > Room.Width - 60) && size > 24) continue;

            double height = rows.Count * row;
            double top = Place == Place.Top ? 22 : Place == Place.Bottom ? Room.Height - height - 22 : (Room.Height - height) / 2;
            var washes = new Canvas();
            var rails = new Canvas();
            for (int r = 0; r < rows.Count; r++)
            {
                var across = Across(words, widths, rows[r], gap);
                double rowWidth = -2 * across.Min(), baseline = top + r * row + size * 0.78;
                // Subtle horizontal mounting bars behind each row on the stage give the glass tubes physical depth.
                if (Place == Place.Stage)
                {
                    double railW = rowWidth + size * 0.45, railX = Room.Width / 2 - railW / 2;
                    foreach (double dy in new[] { -size * 0.42, -size * 0.16 })
                    {
                        var bar = new Rectangle { Width = railW, Height = Math.Max(2, size * 0.032), RadiusX = 1.5, RadiusY = 1.5, Fill = Solid(Color.FromArgb(0x5A, 0x05, 0x04, 0x08)) };
                        Put(rails, bar, railX, baseline + dy);
                    }
                }
                for (int i = 0; i < rows[r].Count; i++)
                {
                    int w = rows[r].From + i;
                    Color gas = w == star ? Colours.Second : Colours.Accent;
                    var (dark, lit) = Bend(set[w].Shape, size, gas);
                    var sheet = new Canvas();
                    foreach (var layer in dark.Concat(lit)) sheet.Children.Add(layer);
                    double wx = Room.Width / 2 + across[i];
                    Put(sign.Panel, sheet, wx, baseline);

                    // Per-word gas-colored wall wash so stressed words cast their own light onto the wall.
                    double washW = widths[w] + (Place == Place.Stage ? size * 2.5 : size * 1.4);
                    double washH = size * (Place == Place.Stage ? 2.5 : 1.7);
                    double strength = Place == Place.Stage ? 0.34 : 0.18;
                    var wash = new Ellipse
                    {
                        Width = washW, Height = washH, Opacity = 0,
                        Fill = new RadialGradientBrush([new GradientStop(Palette.Fade(gas, strength), 0), new GradientStop(Palette.Fade(gas, strength * 0.35), 0.45), new GradientStop(Palette.Fade(gas, 0), 1)]),
                    };
                    Put(washes, wash, wx + widths[w] / 2 - washW / 2, baseline - size * 0.34 - washH / 2);
                    sign.Tubes.Add(new Tube { Word = words[w], Lit = lit, Wash = wash, Seed = random.NextDouble() });
                }
            }
            sign.Panel.Children.Insert(0, rails);
            sign.Panel.Children.Insert(0, washes);
            return sign;
        }
    }

    /// <summary>A word as glass tubing: once dark, once lit with a white-hot core and a glow in the gas's colour. Soft layers are kept at low detail, or a line would take tens of megabytes.</summary>
    (UIElement[] Dark, UIElement[] Lit) Bend(Geometry shape, double size, Color gas)
    {
        double tube = size * 0.028;
        Path Line(Color color, double width, double blur = 0)
        {
            var line = new Path { Data = shape, Stroke = Solid(color), StrokeThickness = width, StrokeLineJoin = PenLineJoin.Round };
            if (blur > 0) line.Effect = Blur(blur);
            return line;
        }
        var halo = new Path { Data = shape, Fill = Solid(Palette.Fade(Colors.Black, 0.55)), Stroke = Solid(Palette.Fade(Colors.Black, 0.55)), StrokeThickness = size * 0.1, Effect = Blur(size * 0.16) };
        var dark = new Canvas { Children = { Line(Palette.Fade(Palette.Mix(gas, Colors.White, 0.35), 0.32), tube), Line(Palette.Fade(Colors.White, 0.12), tube * 0.35) } };
        var glow = new Canvas { Children = { Line(gas, tube * 3.4, size * 0.42), Line(gas, tube * 2.2, size * 0.14) } };
        var lit = new Canvas { Children = { Line(Palette.Mix(gas, Colors.White, 0.18), tube * 1.25), Line(Palette.Mix(gas, Colors.White, 0.9), tube * 0.62) } };
        return ([Cached(new Canvas { Children = { halo } }, 0.4), Cached(dark)], [Cached(glow, 0.4), Cached(lit)]);
    }
}

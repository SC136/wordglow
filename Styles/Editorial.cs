using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace WordGlow;

/// <summary>A magazine spread: big italics and tiny sans play off each other, each letter easing into focus as its word is sung.</summary>
public sealed class EditorialStyle : LyricStyle
{
    sealed class Glyph
    {
        public required double At;
        public required UIElement Soft, Sharp, Halo;
        public readonly TranslateTransform Move = new();
    }

    sealed class Spread
    {
        public required int Index;
        public readonly Canvas Panel = new(), Halos = new();
        public readonly List<Glyph> Glyphs = [];
        public readonly TranslateTransform Drift = new();
        public Rectangle? Rule;
        public readonly ScaleTransform RuleGrow = new() { ScaleX = 0 };
        public double Age, Gone = -1;
    }

    readonly List<Spread> _spreads = [];

    public override string Name => "Editorial";
    public override Size Design => new(820, 290);
    public override double Cameo => 2;
    public override double Gloom => 0.06;
    public override Palette Own { get; } = Palette.Of("#FFC7A3", "#E98B8B", "#FFF8EF", "#2A0F16",
        ("#2B0F1D", 0.05, 0.1), ("#6E2438", 0.35, 0.45), ("#C76A55", 0.85, 0.25), ("#E8B08C", 1.0, 0.7), ("#451327", 0.55, 0.95), ("#1D0A16", 0.05, 0.95));

    public override void Reset()
    {
        Page.Children.Clear();
        _spreads.Clear();
    }

    public override void Render(IReadOnlyList<Line> lines, int index, double t, double dt)
    {
        var current = _spreads.Find(spread => spread.Gone < 0);
        if (current?.Index != index)
        {
            if (current is not null) current.Gone = 0;
            _spreads.Add(current = Compose(lines[index], index));
            Page.Children.Add(current.Panel);
        }
        for (int i = _spreads.Count - 1; i >= 0; i--)
        {
            var spread = _spreads[i];
            spread.Age += dt;
            if (spread.Gone >= 0) spread.Gone += dt;
            if (spread.Gone > 0.24)
            {
                Page.Children.Remove(spread.Panel);
                _spreads.RemoveAt(i);
                continue;
            }
            double gone = spread.Gone < 0 ? 0 : Smooth(spread.Gone / 0.22);   // quick, so two lines are never readable at once
            spread.Drift.Y = -26 * gone;
            if (spread.Rule is { } rule)
            {
                spread.RuleGrow.ScaleX = Smooth(spread.Age / 0.55);
                rule.Opacity = 0.65 * (1 - gone);
            }
            foreach (var glyph in spread.Glyphs)
            {
                double p = (t - glyph.At) / 0.5, shown = Smooth(p);
                glyph.Halo.Opacity = glyph.Sharp.Opacity = Smooth((p - 0.25) / 0.75) * (1 - gone);
                // Out of focus on the way in, and again on the way out.
                glyph.Soft.Opacity = p <= 0 ? 0 : 0.85 * Math.Max(Math.Sin(Math.PI * Math.Clamp(p, 0, 1)), gone * (1 - gone) * 3.4);
                glyph.Move.Y = 20 * (1 - shown);
                glyph.Move.X = (1 - shown) * 4;
            }
        }
    }

    Spread Compose(Line line, int index)
    {
        var random = new Random(index * 7919 + line.Words.Count);
        var spread = new Spread { Index = index };
        var words = line.Words;
        int star = Stressed(words);
        spread.Panel.Children.Add(spread.Halos);
        var display = Pick("Bodoni MT, Georgia", FontWeights.Normal, FontStyles.Italic);
        var small = Pick("Segoe UI Variable Text, Segoe UI", FontWeights.SemiBold);
        for (double size = 128; ; size *= 0.94)
        {
            double Of(int w) => w == star ? size : IsMinor(words[w]) ? size * 0.27 : size * 0.86;
            var spelled = words.Select((word, w) => Spell(IsMinor(word) ? word.Text.ToLowerInvariant() : word.Text, IsMinor(word) && w != star ? small : display, Of(w))).ToList();
            var widths = spelled.Select(s => s.Max(g => g.X + g.Width)).ToList();
            double gap = size * 0.2, row = size * 0.92;
            var rows = Wrap(words, widths, gap, Room.Width - 60);
            if ((rows.Count * row > Room.Height - 20 || widths.Max() > Room.Width - 50) && size > 26) continue;

            double height = rows.Count * row;
            double top = Place == Place.Top ? 10 : Place == Place.Bottom ? Room.Height - height - 14 : (Room.Height - height) / 2;
            for (int r = 0; r < rows.Count; r++)
            {
                var across = Across(words, widths, rows[r], gap);
                double spare = Room.Width - 60 + 2 * across.Min();   // rows step left and right of centre, as far as they have room to
                double step = rows.Count == 1 ? 0 : Math.Clamp(spare * 0.32, 0, 90) * (r % 2 == 0 ? -1 : 1);
                for (int i = 0; i < rows[r].Count; i++)
                {
                    int w = rows[r].From + i;
                    var colour = w == star ? Colours.Accent : Colours.Text;
                    double length = Math.Clamp(words[w].End - words[w].Start, 0.1, 0.9);
                    for (int g = 0; g < spelled[w].Count; g++)
                    {
                        var (shape, x, _) = spelled[w][g];
                        var blurred = Fill(shape, colour);
                        blurred.Effect = Blur(Math.Max(4, Of(w) * 0.13));
                        var glyph = new Glyph
                        {
                            At = words[w].Start - 0.12 + g * Math.Min(0.035, length * 0.6 / spelled[w].Count),
                            Soft = Cached(new Canvas { Children = { blurred } }, 0.5), Sharp = Cached(Fill(shape, colour)),
                            Halo = Cached(new Canvas { Children = { Halo(shape, Math.Max(30, Of(w) * 0.6)) } }, 0.5),
                        };
                        // Small words hang from the middle of the row, beside the big ones.
                        double left = Room.Width / 2 + step + across[i] + x, y = top + r * row + size * 0.72 - (IsMinor(words[w]) && w != star ? size * 0.13 : 0);
                        Put(spread.Halos, glyph.Halo, left, y);
                        Put(spread.Panel, new Canvas { Children = { glyph.Soft, glyph.Sharp }, RenderTransform = glyph.Move }, left, y);
                        spread.Glyphs.Add(glyph);
                    }
                }
            }
            // Delicate magazine hairline rule anchoring the bottom of the spread.
            double ruleW = Math.Min(Room.Width * 0.26, 170);
            spread.Rule = new Rectangle
            {
                Width = ruleW, Height = 1.5, Opacity = 0,
                Fill = Solid(Palette.Fade(Colours.Accent, 0.85)),
                RenderTransform = spread.RuleGrow,
                RenderTransformOrigin = new Point(0.5, 0.5),
            };
            Put(spread.Panel, spread.Rule, (Room.Width - ruleW) / 2, top + height + (Place == Place.Stage ? 8 : 2));
            spread.Panel.RenderTransform = spread.Drift;
            return spread;
        }
    }
}

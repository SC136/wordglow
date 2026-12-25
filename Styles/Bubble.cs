using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace WordGlow;

/// <summary>Lyrics as sleek glass message bubbles alternating sides like a conversation, with word-by-word highlights and a speech tail.</summary>
public sealed class BubbleStyle : LyricStyle
{
    sealed class Token
    {
        public required Word Word;
        public required UIElement Dim, Lit, Glow;
    }

    sealed class Card
    {
        public required int Index;
        public required bool Right;
        public required double Height;
        public readonly Canvas Panel = new();
        public readonly List<Token> Tokens = [];
        public readonly ScaleTransform Pop = new();
        public readonly TranslateTransform Move = new();
        public Spring Y;
        public double Alpha;
    }

    readonly List<Card> _cards = [];
    IReadOnlyList<Line>? _lines;
    int _at = -1;

    bool Stage => Place == Place.Stage;
    double TextSize => Stage ? 44 : 33;

    public override string Name => "Bubble";
    public override Size Design => new(780, 210);
    public override double Gloom => 0.18;
    public override double Cameo => 2.5;
    public override Palette Own { get; } = Palette.Of("#3B82F6", "#38BDF8", "#F4F8FF", "#081226",
        ("#08112B", 0.08, 0.12), ("#15367A", 0.42, 0.25), ("#0C4A6E", 0.85, 0.35), ("#1E293B", 0.2, 0.9), ("#0A2540", 0.85, 0.9));

    public override void Reset()
    {
        Page.Children.Clear();
        _cards.Clear();
        _lines = null;
        _at = -1;
    }

    public override void Render(IReadOnlyList<Line> lines, int index, double t, double dt)
    {
        if (!ReferenceEquals(lines, _lines)) Reset();
        _lines = lines;
        bool jump = _at < 0 || Math.Abs(index - _at) > 3;
        _at = index;

        var wanted = new Dictionary<int, (double Y, double Alpha, double Scale)>();
        var current = Find(index);
        double gap = Stage ? 22 : 12;
        double anchor = Place switch
        {
            Place.Top => 18 + current.Height / 2,
            Place.Middle => Room.Height / 2,
            Place.Stage => Room.Height * 0.62,
            _ => Room.Height - 18 - current.Height / 2,
        };
        wanted[index] = (anchor, 1, 1);

        // On Stage, keep up to two previous bubbles floating above like a chat thread.
        if (Stage)
        {
            double y = anchor - current.Height / 2;
            for (int i = index - 1, shown = 0; i >= 0 && shown < 2; i--)
            {
                if (lines[i].Words.Count == 0) continue;
                var prev = Find(i);
                y -= gap + prev.Height * 0.86;
                if (y < 6) break;
                wanted[i] = (y + prev.Height * 0.43, shown == 0 ? 0.64 : 0.34, 0.9 - shown * 0.04);
                shown++;
            }
        }

        for (int i = _cards.Count - 1; i >= 0; i--)
        {
            var card = _cards[i];
            bool keep = wanted.TryGetValue(card.Index, out var goal);
            if (!keep) goal = (card.Index < index ? -80 : Room.Height + 80, 0, 0.9);
            if (jump)
            {
                card.Y = new() { Value = goal.Y };
                card.Alpha = goal.Alpha;
            }
            card.Move.Y = card.Y.Pull(goal.Y, dt, 150, 19);
            card.Alpha = Approach(card.Alpha, goal.Alpha, dt, 10);
            double popTarget = keep ? goal.Scale : 0.88;
            card.Pop.ScaleX = card.Pop.ScaleY = Approach(card.Pop.ScaleX, popTarget, dt, 14);
            card.Panel.Opacity = card.Alpha;
            if (!keep && card.Alpha < 0.015)
            {
                Page.Children.Remove(card.Panel);
                _cards.RemoveAt(i);
                continue;
            }
            if (card.Index == index)
            {
                foreach (var token in card.Tokens)
                {
                    double since = t - token.Word.Start + 0.04;
                    double on = Smooth(since / 0.14);
                    double active = on * (1 - Smooth((t - token.Word.End) / 0.28));
                    token.Lit.Opacity = on;
                    token.Dim.Opacity = 1 - on * 0.72;
                    token.Glow.Opacity = Math.Min(1, active * (0.55 + 0.25 * Pulse));
                }
            }
            else
            {
                foreach (var token in card.Tokens)
                {
                    token.Lit.Opacity = 1;
                    token.Dim.Opacity = 0;
                    token.Glow.Opacity = 0;
                }
            }
        }
    }

    Card Find(int index)
    {
        var card = _cards.Find(c => c.Index == index);
        if (card is not null) return card;
        _cards.Add(card = Build(_lines![index], index));
        card.Y.Value = Room.Height + 60;
        card.Pop.ScaleX = card.Pop.ScaleY = 0.76;
        Page.Children.Add(card.Panel);
        return card;
    }

    Card Build(Line line, int index)
    {
        bool right = Stage && index % 2 == 1;
        var face = Pick("Segoe UI Variable Text, Segoe UI", FontWeights.SemiBold);
        var set = line.Words.Select(w => Draw(w.Text, face, TextSize)).ToList();
        var widths = set.Select(s => s.Width).ToList();
        double gap = TextSize * 0.26, padX = TextSize * 0.78, padY = TextSize * 0.42;
        double maxText = Math.Max(TextSize * 3, Room.Width * (Stage ? 0.74 : 0.88) - padX * 2);
        var rows = Wrap(line.Words, widths, gap, maxText);
        double rowH = TextSize * 1.24;
        double textW = rows.Max(r =>
            Enumerable.Range(r.From, r.Count).Sum(i => widths[i] + (i > r.From && !line.Words[i].Glued ? gap : 0)));
        double bubbleW = textW + padX * 2, bubbleH = rows.Count * rowH + padY * 2;
        double radius = Math.Min(bubbleH * 0.44, TextSize * 0.72);

        Color tint = right ? Colours.Second : Colours.Accent;
        var fill = new LinearGradientBrush(
            Palette.Fade(Palette.Mix(tint, Color.FromRgb(0x16, 0x1A, 0x26), 0.28), Stage ? 0.86 : 0.9),
            Palette.Fade(Palette.Mix(tint, Color.FromRgb(0x0A, 0x0D, 0x16), 0.48), Stage ? 0.82 : 0.88),
            new Point(0, 0), new Point(1, 1));
        var rim = new LinearGradientBrush(
            Color.FromArgb(0x70, 255, 255, 255),
            Palette.Fade(tint, 0.35),
            new Point(0, 0), new Point(1, 1));

        var card = new Card { Index = index, Right = right, Height = bubbleH };
        var body = new Border
        {
            Width = bubbleW, Height = bubbleH, CornerRadius = new CornerRadius(radius),
            Background = fill, BorderBrush = rim, BorderThickness = new Thickness(1.2),
        };
        var tail = new Path
        {
            Fill = Solid(Palette.Fade(Palette.Mix(tint, Color.FromRgb(0x0C, 0x10, 0x1A), 0.4), Stage ? 0.85 : 0.9)),
            Data = Geometry.Parse(right ? "M 0,0 Q 10,12 18,16 Q 6,16 0,8 Z" : "M 18,0 Q 8,12 0,16 Q 12,16 18,8 Z"),
        };
        double xLeft = -bubbleW / 2, yTop = -bubbleH / 2;
        if (!Stage)
        {
            var shadow = new Rectangle
            {
                Width = bubbleW + 12, Height = bubbleH + 12, RadiusX = radius + 6, RadiusY = radius + 6,
                Fill = Solid(Palette.Fade(Colors.Black, 0.35)), Effect = Blur(10),
            };
            Put(card.Panel, shadow, xLeft - 6, yTop - 3);
        }
        Put(card.Panel, body, xLeft, yTop);
        Put(card.Panel, tail, right ? xLeft + bubbleW - 10 : xLeft - 8, yTop + bubbleH - 18);

        var wordsLayer = new Canvas();
        for (int r = 0; r < rows.Count; r++)
        {
            var across = Across(line.Words, widths, rows[r], gap);
            double rowW = -2 * across.Min();
            double rowStart = -bubbleW / 2 + padX;
            double baseline = yTop + padY + r * rowH + TextSize * 0.92;
            for (int i = 0; i < rows[r].Count; i++)
            {
                int w = rows[r].From + i;
                double wx = Stage ? rowStart + across[i] + rowW / 2 : across[i];
                var (shape, _) = set[w];
                var glow = Fill(shape, Palette.Mix(tint, Colors.White, 0.5));
                glow.Effect = Blur(TextSize * 0.28);
                var token = new Token
                {
                    Word = line.Words[w],
                    Dim = Cached(Fill(shape, Palette.Fade(Colours.Text, 0.38))),
                    Lit = Cached(Fill(shape, Colours.Text)),
                    Glow = Cached(new Canvas { Children = { glow } }, 0.5),
                };
                Put(wordsLayer, token.Glow, wx, baseline);
                Put(wordsLayer, token.Dim, wx, baseline);
                Put(wordsLayer, token.Lit, wx, baseline);
                card.Tokens.Add(token);
            }
        }
        card.Panel.Children.Add(wordsLayer);
        card.Pop.CenterX = right ? bubbleW / 2 : -bubbleW / 2;
        card.Pop.CenterY = bubbleH / 2;
        card.Panel.RenderTransform = new TransformGroup { Children = { card.Pop, card.Move } };
        double anchorX = Stage ? (right ? Room.Width - bubbleW / 2 - 44 : bubbleW / 2 + 44) : Room.Width / 2;
        Canvas.SetLeft(card.Panel, anchorX);
        return card;
    }
}

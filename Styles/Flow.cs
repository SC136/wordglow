using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace WordGlow;

/// <summary>Lines scroll through soft focus. The one being sung comes forward and fills with light, word by word.</summary>
public sealed class FlowStyle : LyricStyle
{
    const double Away = 0.6;   // how small the other lines are

    sealed class Cell
    {
        public required Word Word;
        public required double Width;
        public required UIElement Lit, Glow;
        public required LinearGradientBrush Edge;
        public readonly TranslateTransform Rise = new();
        public readonly ScaleTransform Swell = new();
    }

    sealed class Verse
    {
        public required int Index;
        public required double Height, Fit;   // Fit: how much smaller a long line is set
        public readonly Canvas Panel = new(), Soft = new(), Sharp = new();   // the same words, out of focus and in
        public readonly List<Cell> Cells = [];
        public readonly ScaleTransform Size = new();
        public readonly TranslateTransform Move = new();
        public Spring Y;
        public double Focus, Alpha;
    }

    readonly List<Verse> _verses = [];
    readonly Dictionary<int, (double Y, double Focus, double Alpha)> _wanted = [];
    IReadOnlyList<Line>? _lines;
    int _at = -1;

    bool Stage => Place == Place.Stage;
    double Size => Stage ? 84 : 47;   // big type fills the app window; the desktop gets one tidy line
    double RowHeight => Size * 1.16;
    double Between => Size * 0.2;

    public override string Name => "Flow";
    public override Size Design => new(1060, 200);   // room for two rows, and two of the next line
    public override double Cameo => 3.6;
    public override Palette Own { get; } = Palette.Of("#7FA2FF", "#FF7A6B", "#F3F5FF", "#0B1030",
        ("#0A1450", 0.05, 0.1), ("#2347F5", 0.3, 0.35), ("#7A3BF0", 0.62, 0.2), ("#FF5F62", 0.98, 0.62), ("#0B0C2C", 0.2, 0.98), ("#3A1C8C", 0.7, 0.95));

    public override void Reset()
    {
        Page.Children.Clear();
        _verses.Clear();
        _lines = null;
        _at = -1;
    }

    public override void Render(IReadOnlyList<Line> lines, int index, double t, double dt)
    {
        if (!ReferenceEquals(lines, _lines)) Reset();
        _lines = lines;
        bool jump = _at < 0 || Math.Abs(index - _at) > 3;   // the first line, or a seek: appear in place
        _at = index;

        // Where each line should be: the current one, then its neighbours above and below.
        double height = Find(index).Height;
        int next = Lrc.NextSungIndex(lines, index + 1);
        double below = Stage ? 0 : (next < 0 ? RowHeight : Find(next).Height) * Away + Between;
        double middle = Stage ? Room.Height * 0.4 : Place == Place.Top ? 14 + height / 2
            : Place == Place.Middle ? (Room.Height - below) / 2
            : Room.Height - 14 - below - height / 2;   // at the bottom of the screen the next line rests on the edge
        _wanted[index] = (middle, 1, 1);
        double y = middle + height / 2;
        for (int i = index + 1, n = 0; n < (Stage ? 3 : 1) && i < lines.Count; i++)
        {
            if (lines[i].Words.Count == 0) continue;
            double tall = Find(i).Height * Away;
            bool fits = !Stage || y + Between + tall < Room.Height + 6;   // in the window, lines stay clear of the controls
            _wanted[i] = (y + Between + tall / 2, 0, !fits ? 0 : n == 0 ? 0.62 : n == 1 ? 0.32 : 0.14);
            y += Between + tall;
            n++;
        }
        y = middle - height / 2;
        for (int i = index - 1, n = 0; n < (Stage ? 2 : 0) && i >= 0; i--)
        {
            if (lines[i].Words.Count == 0) continue;
            double tall = Find(i).Height * Away;
            _wanted[i] = (y - Between - tall / 2, 0, y - Between - tall < -6 ? 0 : n == 0 ? 0.3 : 0.12);
            y -= Between + tall;
            n++;
        }

        for (int i = _verses.Count - 1; i >= 0; i--)
        {
            var verse = _verses[i];
            bool wanted = _wanted.TryGetValue(verse.Index, out var goal);
            if (!wanted) goal = (middle + (verse.Index < index ? -1 : 1) * RowHeight * 1.5, 0, 0);   // no longer wanted: drift off and fade
            if (jump) { verse.Y = new() { Value = goal.Y }; verse.Focus = goal.Focus; }
            verse.Move.Y = verse.Y.Pull(goal.Y, dt, 120, 19);
            verse.Focus = Approach(verse.Focus, goal.Focus, dt, 9);
            verse.Alpha = Approach(verse.Alpha, goal.Alpha, dt, 9);
            if (!wanted && verse.Alpha < 0.01)
            {
                Page.Children.Remove(verse.Panel);
                _verses.RemoveAt(i);
                continue;
            }
            Show(verse, t);
        }
        _wanted.Clear();
    }

    void Show(Verse verse, double t)
    {
        double focus = Smooth(verse.Focus);
        verse.Size.ScaleX = verse.Size.ScaleY = verse.Fit * (Away + (1 - Away) * focus);
        verse.Panel.Opacity = verse.Alpha;
        verse.Soft.Opacity = 1 - focus;
        verse.Sharp.Opacity = focus;
        if (focus < 0.01) return;
        foreach (var cell in verse.Cells)
        {
            double length = Math.Max(0.12, cell.Word.End - cell.Word.Start), p = (t - cell.Word.Start + 0.03) / length;
            double lit = Smooth(p * length / 0.2), glow = lit * (p <= 1 ? 1 : Math.Exp(-(p - 1) * length / 0.5));
            // Light crosses the word with a soft edge, in time with it.
            double soft = Size * 0.45, edge = Math.Clamp(p, 0, 1) * (cell.Width + soft);
            cell.Edge.StartPoint = new Point(edge - soft, 0);
            cell.Edge.EndPoint = new Point(edge, 0);
            cell.Lit.Opacity = p <= 0 ? 0 : 1;
            cell.Lit.OpacityMask = p is > 0 and < 1 ? cell.Edge : null;   // only the word being sung pays for a mask
            cell.Glow.Opacity = glow < 0.02 ? 0 : glow * 0.9;
            cell.Rise.Y = Size * 0.1 * (1 - lit);
            cell.Swell.ScaleX = cell.Swell.ScaleY = 1 + Math.Clamp(length - 0.45, 0, 0.6) * 0.12 * Math.Min(1, Size * 4 / cell.Width) * Math.Sin(Math.PI * Math.Clamp(p, 0, 1));   // held words swell, the longest ones less, or they would run into their neighbours
        }
    }

    Verse Find(int index)
    {
        var verse = _verses.Find(v => v.Index == index);
        if (verse is null)
        {
            _verses.Add(verse = Build(_lines![index], index));
            verse.Y.Value = Room.Height + RowHeight;   // new lines rise from below
            Page.Children.Add(verse.Panel);
        }
        return verse;
    }

    Verse Build(Line line, int index)
    {
        var face = Pick("Segoe UI Variable Display, Segoe UI", FontWeights.Bold);
        var set = line.Words.Select(word => Draw(word.Text, face, Size)).ToList();
        var widths = set.Select(s => s.Width).ToList();
        double gap = Size * 0.25;
        // Long lines and words are set smaller, to stay in the box with the next line below them.
        double fit = 1, most = Stage ? Room.Height * 0.8 + Size * 0.3 : (Room.Height - 14 - Between) / (1 + Away);
        var rows = Wrap(line.Words, widths, gap, Room.Width - 30);
        while ((rows.Count * RowHeight * fit > most || widths.Max() * fit > Room.Width - 30) && fit > 0.4)
            rows = Wrap(line.Words, widths, gap, (Room.Width - 30) / (fit *= 0.94));
        var verse = new Verse { Index = index, Height = rows.Count * RowHeight * fit, Fit = fit };
        Canvas halos = new(), soft = new() { Effect = Stage ? Blur(Size * 0.09) : null };
        for (int r = 0; r < rows.Count; r++)
        {
            var across = Across(line.Words, widths, rows[r], gap);
            double left = Stage ? -across.Min() : 0;   // on the stage, big type hangs from the left edge
            double y = (r - rows.Count / 2.0) * RowHeight + Size * 0.91;
            for (int i = 0; i < rows[r].Count; i++)
            {
                int w = rows[r].From + i;
                double x = across[i] + left;
                var (shape, width) = set[w];
                Put(halos, Halo(shape, Size), x, y);
                Put(soft, Fill(shape, Colours.Text), x, y);

                var shine = Fill(shape, Colours.Accent);
                shine.Effect = Blur(Size * 0.5);
                var edge = new LinearGradientBrush([new GradientStop(Colors.Black, 0), new GradientStop(Colors.Transparent, 1)]) { MappingMode = BrushMappingMode.Absolute };
                var cell = new Cell { Word = line.Words[w], Width = width, Edge = edge, Lit = Cached(new Canvas { Children = { Fill(shape, Colours.Text) } }, fit), Glow = Cached(new Canvas { Children = { shine } }, 0.4) };
                cell.Swell.CenterX = width / 2;
                cell.Swell.CenterY = -Size * 0.3;
                var dim = Cached(Fill(shape, Palette.Fade(Colours.Text, Stage ? 0.36 : 0.5)), fit);
                Put(verse.Sharp, new Canvas { RenderTransform = new TransformGroup { Children = { cell.Swell, cell.Rise } }, Children = { dim, cell.Glow, cell.Lit } }, x, y);
                verse.Cells.Add(cell);
            }
        }
        verse.Soft.Children.Add(soft);
        verse.Panel.Children.Add(Cached(halos, 0.5));
        verse.Panel.Children.Add(Cached(verse.Soft, Stage ? Away : 1));
        verse.Panel.Children.Add(verse.Sharp);
        verse.Panel.RenderTransform = new TransformGroup { Children = { verse.Size, verse.Move } };
        Canvas.SetLeft(verse.Panel, Stage ? -Size * 0.05 : Room.Width / 2);   // big letters carry a little space on their left
        return verse;
    }
}

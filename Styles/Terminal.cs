using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace WordGlow;

/// <summary>Lyrics typed character by character inside a dark syntax-highlighted code window with line numbers and a glowing cursor.</summary>
public sealed class TerminalStyle : LyricStyle
{
    readonly Easel _easel;
    IReadOnlyList<Line>? _lines;
    int _index = -1;
    double _t;

    bool Stage => Place == Place.Stage;

    public TerminalStyle() => _easel = new Easel(Paint);

    public override string Name => "Terminal";
    public override Size Design => new(860, 210);
    public override double Gloom => 0.35;
    public override double Cameo => 2.5;
    public override Palette Own { get; } = Palette.Of("#34D399", "#60A5FA", "#E6EDF3", "#07130E",
        ("#061314", 0.08, 0.12), ("#0C2E2B", 0.45, 0.3), ("#0D2440", 0.9, 0.3), ("#081018", 0.25, 0.95), ("#0F2933", 0.85, 0.92));

    public override void Reset()
    {
        Page.Children.Clear();
        _lines = null;
        _index = -1;
    }

    public override void Render(IReadOnlyList<Line> lines, int index, double t, double dt)
    {
        if (Page.Children.Count == 0) Page.Children.Add(_easel);
        _lines = lines;
        _index = index;
        _t = t;
        _easel.InvalidateVisual();
    }

    void Paint(DrawingContext dc)
    {
        if (_lines is null || _index < 0 || _index >= _lines.Count) return;
        double padX = Stage ? 32 : 16;
        double boxW = Math.Min(Room.Width - padX * 2, Stage ? 960 : Room.Width - 24);
        double fontSize = Stage ? 34 : 27;
        double lineH = fontSize * 1.48;
        double headerH = Stage ? 42 : 28;
        double bodyPadY = Stage ? 22 : 14;
        int contextBefore = Stage ? 2 : 0;
        int contextAfter = Stage ? 1 : 0;

        var rows = new List<(int LineIdx, bool Current)>();
        for (int i = Math.Max(0, _index - contextBefore); i < _index; i++)
            if (_lines[i].Words.Count > 0) rows.Add((i, false));
        rows.Add((_index, true));
        for (int i = _index + 1; i < _lines.Count && rows.Count < contextBefore + contextAfter + 1; i++)
            if (_lines[i].Words.Count > 0) rows.Add((i, false));

        double boxH = headerH + bodyPadY * 2 + rows.Count * lineH;
        double boxX = (Room.Width - boxW) / 2;
        double boxY = Place switch
        {
            Place.Top => 14,
            Place.Middle => (Room.Height - boxH) / 2,
            Place.Stage => (Room.Height - boxH) / 2,
            _ => Room.Height - boxH - 14,
        };
        double radius = Stage ? 18 : 13;

        // Window chrome shadow & body.
        var panelRect = new Rect(boxX, boxY, boxW, boxH);
        dc.DrawRoundedRectangle(Solid(Color.FromArgb(0xEE, 0x0C, 0x10, 0x17)), new Pen(new LinearGradientBrush(Color.FromArgb(0x58, 255, 255, 255), Palette.Fade(Colours.Accent, 0.35), new Point(0, 0), new Point(1, 1)), 1.2), panelRect, radius, radius);

        // Subtle header divider & mac/editor dots.
        dc.DrawLine(new Pen(Solid(Color.FromArgb(0x20, 255, 255, 255)), 1), new Point(boxX + 1, boxY + headerH), new Point(boxX + boxW - 1, boxY + headerH));
        double dotR = Stage ? 5.5 : 4;
        double dotY = boxY + headerH / 2;
        Color[] dots = [Color.FromRgb(0xFF, 0x5F, 0x57), Color.FromRgb(0xFE, 0xBC, 0x2E), Color.FromRgb(0x28, 0xC8, 0x40)];
        for (int d = 0; d < 3; d++)
            dc.DrawEllipse(Solid(Palette.Fade(dots[d], 0.85)), null, new Point(boxX + (Stage ? 22 : 16) + d * (dotR * 3.1), dotY), dotR, dotR);

        var mono = Pick("Cascadia Mono, Consolas, Courier New", FontWeights.Medium);
        var title = new FormattedText("lyrics.now", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, mono, Stage ? 14 : 11, Solid(Color.FromArgb(0x88, 255, 255, 255)), RenderScale);
        dc.DrawText(title, new Point(boxX + (boxW - title.Width) / 2, dotY - title.Height / 2));

        double gutterW = Stage ? 56 : 38;
        double codeX = boxX + gutterW + (Stage ? 18 : 10);
        double maxCodeW = boxW - gutterW - (Stage ? 46 : 26);

        // Subtle gutter separator.
        dc.DrawLine(new Pen(Solid(Color.FromArgb(0x16, 255, 255, 255)), 1), new Point(boxX + gutterW, boxY + headerH + 6), new Point(boxX + gutterW, boxY + boxH - 6));

        for (int r = 0; r < rows.Count; r++)
        {
            var (lineIdx, current) = rows[r];
            var line = _lines[lineIdx];
            double y = boxY + headerH + bodyPadY + r * lineH;
            double rowAlpha = current ? 1 : (lineIdx < _index ? 0.36 : 0.22);

            // Highlight strip behind active line.
            if (current)
            {
                dc.DrawRectangle(Solid(Palette.Fade(Colours.Accent, 0.08 + 0.06 * Pulse)), null, new Rect(boxX + 2, y - 3, boxW - 4, lineH));
                dc.DrawRectangle(Solid(Colours.Accent), null, new Rect(boxX + 2, y - 3, 3, lineH));
            }

            // Line number.
            string num = (lineIdx + 1).ToString().PadLeft(2, '0');
            var numFt = new FormattedText(num, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, mono, fontSize * 0.56, Solid(Palette.Fade(current ? Colours.Accent : Colors.White, current ? 0.9 : 0.28)), RenderScale);
            dc.DrawText(numFt, new Point(boxX + gutterW - numFt.Width - (Stage ? 12 : 8), y + (lineH - numFt.Height) / 2 - 2));

            // Fit line horizontally cleanly if long.
            var fullFt = new FormattedText(line.Text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, mono, fontSize, Brushes.White, RenderScale);
            double drawSize = fullFt.Width > maxCodeW && fullFt.Width > 0 ? Math.Max(14, fontSize * maxCodeW / fullFt.Width) : fontSize;
            double spaceW = new FormattedText(" ", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, mono, drawSize, Brushes.White, RenderScale).WidthIncludingTrailingWhitespace;
            double textY = y + (lineH - drawSize * 1.18) / 2;

            int star = Stressed(line.Words);
            double x = codeX;
            double cursorX = codeX;
            bool drewCursor = false;

            for (int w = 0; w < line.Words.Count; w++)
            {
                var word = line.Words[w];
                if (w > 0 && !word.Glued) x += spaceW;
                Color syntax = w == star ? Colours.Accent : IsMinor(word) ? Colours.Second : Colours.Text;

                string shown = word.Text;
                double wordAlpha = rowAlpha;
                if (current)
                {
                    if (_t < word.Start)
                    {
                        wordAlpha = 0.2;
                        if (!drewCursor)
                        {
                            cursorX = x;
                            drewCursor = true;
                        }
                    }
                    else if (_t < word.End)
                    {
                        double frac = Math.Clamp((_t - word.Start) / Math.Max(0.08, word.End - word.Start), 0, 1);
                        int take = Math.Clamp((int)Math.Ceiling(frac * word.Text.Length), 1, word.Text.Length);
                        shown = word.Text[..take];
                        string rest = word.Text[take..];
                        var typedFt = new FormattedText(shown, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, mono, drawSize, Solid(Palette.Fade(syntax, 1)), RenderScale);
                        dc.DrawText(typedFt, new Point(x, textY));
                        cursorX = x + typedFt.Width;
                        drewCursor = true;
                        if (rest.Length > 0)
                        {
                            var dimFt = new FormattedText(rest, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, mono, drawSize, Solid(Palette.Fade(syntax, 0.2)), RenderScale);
                            dc.DrawText(dimFt, new Point(x + typedFt.Width, textY));
                            x += typedFt.Width + dimFt.Width;
                        }
                        else x += typedFt.Width;
                        continue;
                    }
                }

                var ft = new FormattedText(shown, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, mono, drawSize, Solid(Palette.Fade(syntax, wordAlpha)), RenderScale);
                dc.DrawText(ft, new Point(x, textY));
                x += ft.Width;
            }

            if (current)
            {
                if (!drewCursor) cursorX = x + 3;
                double blink = 0.55 + 0.45 * Math.Sin(_t * 8.2);
                double cw = Math.Max(3, drawSize * 0.22);
                double ch = drawSize * 1.12;
                dc.DrawRectangle(Solid(Palette.Fade(Colours.Accent, 0.25 * blink)), null, new Rect(cursorX - cw * 0.7, textY - 2, cw * 2.4, ch + 4));
                dc.DrawRectangle(Solid(Palette.Fade(Colours.Accent, 0.95 * blink)), null, new Rect(cursorX, textY, cw, ch));
            }
        }
    }
}

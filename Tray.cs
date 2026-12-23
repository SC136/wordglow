using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WordGlow;

/// <summary>The icon by the clock, with a short dark menu.</summary>
sealed class Tray : IDisposable
{
    readonly Controller _app;
    readonly NotifyIcon _icon;
    readonly Bitmap _picture;
    readonly Font _font = new("Segoe UI", 9.75f), _bold = new("Segoe UI Semibold", 9.75f);

    public Tray(Controller app)
    {
        _app = app;
        using var stream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/app.ico")).Stream;
        var icon = new Icon(stream, SystemInformation.SmallIconSize);
        _picture = icon.ToBitmap();
        var menu = new ContextMenuStrip { Font = _font, Renderer = new Dark(), Padding = new Padding(4, 6, 4, 6), ImageScalingSize = SystemInformation.SmallIconSize };
        menu.Opening += (_, _) => Fill(menu);   // rebuilt each time, so the ticks match changes made in the window
        Fill(menu);
        Round(menu);
        _icon = new NotifyIcon { Icon = icon, Text = "WordGlow", ContextMenuStrip = menu, Visible = true };
        _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) _app.Open(); };
    }

    /// <summary>What shows when the mouse rests on the icon.</summary>
    public void Tip(string text) => _icon.Text = text.Length <= 63 ? text : text[..62] + "…";   // Windows caps these

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _picture.Dispose();
        _font.Dispose();
        _bold.Dispose();
    }

    void Fill(ContextMenuStrip menu)
    {
        var style = Item("Style", null);
        (style.DropDown.Padding, style.DropDown.ImageScalingSize) = (menu.Padding, menu.ImageScalingSize);
        foreach (string name in Looks.Names)
        {
            var item = Item(name, () => _app.Change(_app.Settings with { Style = name }));
            item.Checked = name == _app.Settings.Style;
            style.DropDownItems.Add(item);
        }
        Round(style.DropDown);

        var open = Item("Open WordGlow", _app.Open);
        (open.Font, open.Image) = (_bold, _picture);   // the picture also makes room for the ticks below it
        var status = Item(_app.StatusLine().Replace("&", "&&"), null);   // a lone & would underline the next letter
        status.Enabled = false;
        var show = Item("Show on desktop", () => _app.SetEnabled(!_app.Enabled));
        show.Checked = _app.Enabled;
        menu.Items.Clear();
        menu.Items.AddRange(new ToolStripItem[]
        {
            open, status, new ToolStripSeparator(),
            show, style, new ToolStripSeparator(),
            Item("Lyrics sooner (+0.1s)", () => _app.Nudge(0.1)), Item("Lyrics later (-0.1s)", () => _app.Nudge(-0.1)), new ToolStripSeparator(),
            Item("Quit", () => System.Windows.Application.Current.Shutdown()),
        });
    }

    static ToolStripMenuItem Item(string text, Action? pick)
    {
        var item = new ToolStripMenuItem(text) { Padding = new Padding(0, 5, 0, 5) };
        if (pick is not null) item.Click += (_, _) => pick();
        return item;
    }

    static void Round(ToolStripDropDown menu) => menu.HandleCreated += (_, _) =>
    {
        int round = 2;
        DwmSetWindowAttribute(menu.Handle, 33, ref round, sizeof(int));   // DWMWA_WINDOW_CORNER_PREFERENCE; Windows 10 ignores it
    };

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    /// <summary>Draws the menu dark, with a soft highlight, to match the window.</summary>
    sealed class Dark : ToolStripRenderer
    {
        static readonly Color Back = Color.FromArgb(0x1B, 0x1B, 0x1F), Lit = Color.FromArgb(0x36, 0x36, 0x3C), Rule = Color.FromArgb(0x33, 0x33, 0x39), Muted = Color.FromArgb(0x9A, 0x9A, 0xA4);

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(Back);

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            float unit = e.Item.Height / 30f, r = 10 * unit;
            var box = new RectangleF(3 * unit, unit, e.Item.Width - 6 * unit, e.Item.Height - 2 * unit);
            using var path = new GraphicsPath();
            path.AddArc(box.Left, box.Top, r, r, 180, 90);
            path.AddArc(box.Right - r, box.Top, r, r, 270, 90);
            path.AddArc(box.Right - r, box.Bottom - r, r, r, 0, 90);
            path.AddArc(box.Left, box.Bottom - r, r, r, 90, 90);
            using var brush = new SolidBrush(Lit);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.FillPath(brush, path);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Color.White : Muted;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            float s = e.ImageRectangle.Height / 16f, x = e.ImageRectangle.Left + e.ImageRectangle.Width / 2f, y = e.Item.Height / 2f;
            using var pen = new Pen(Color.White, 1.6f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.DrawLines(pen, [new PointF(x - 4.5f * s, y), new PointF(x - 1.5f * s, y + 3.2f * s), new PointF(x + 4.5f * s, y - 3.4f * s)]);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Color.White;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using var pen = new Pen(Rule);
            e.Graphics.DrawLine(pen, 0, e.Item.Height / 2, e.Item.Width, e.Item.Height / 2);
        }
    }
}

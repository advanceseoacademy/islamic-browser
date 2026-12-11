using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace IslamicBrowser;

static class Theme
{
    public static bool Dark;
    static Color C(int r, int g, int b) => Color.FromArgb(r, g, b);
    public static Color Green => Dark ? C(0x07, 0x1F, 0x17) : C(0x0B, 0x3D, 0x2E);
    public static Color GreenLight => Dark ? C(0x14, 0x3A, 0x2E) : C(0x1D, 0x62, 0x4D);
    public static Color Surface => Dark ? C(0x14, 0x1F, 0x1B) : C(0xF7, 0xFA, 0xF8);
    public static Color Field => Dark ? C(0x22, 0x33, 0x2D) : C(0xE8, 0xF0, 0xEC);
    public static Color FieldFocus => Dark ? C(0x2B, 0x40, 0x38) : Color.White;
    public static Color Hover => Dark ? C(0x2A, 0x3E, 0x36) : C(0xDC, 0xEA, 0xE3);
    public static Color Press => Dark ? C(0x35, 0x4E, 0x44) : C(0xC9, 0xDD, 0xD3);
    public static Color Accent => Dark ? C(0x3F, 0xB5, 0x93) : C(0x14, 0x70, 0x5A);
    public static Color Gold => C(0xD4, 0xAF, 0x37);
    public static Color Text => Dark ? C(0xE3, 0xEF, 0xE9) : C(0x13, 0x32, 0x2A);
    public static Color Muted => Dark ? C(0x8F, 0xB0, 0xA2) : C(0x6B, 0x82, 0x79);
    public static Color Disabled => Dark ? C(0x55, 0x6B, 0x61) : C(0xB4, 0xC4, 0xBC);
    public static Color MenuBg => Dark ? C(0x1B, 0x29, 0x23) : Color.White;
    public static readonly string IconFont =
        FontFamily.Families.Any(f => f.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";

    public static GraphicsPath Round(Rectangle r, int rad, bool topOnly = false)
    {
        var p = new GraphicsPath(); int d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        if (topOnly) { p.AddLine(r.Right, r.Y + rad, r.Right, r.Bottom); p.AddLine(r.Right, r.Bottom, r.X, r.Bottom); }
        else { p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); }
        p.CloseFigure();
        return p;
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    static int Col(Color c) => c.R | (c.G << 8) | (c.B << 16);
    public static void StyleTitleBar(IntPtr h)
    {
        int dark = 1, cap = Col(Green), txt = Col(Color.White);
        DwmSetWindowAttribute(h, 20, ref dark, 4);
        DwmSetWindowAttribute(h, 35, ref cap, 4);
        DwmSetWindowAttribute(h, 34, ref cap, 4);
        DwmSetWindowAttribute(h, 36, ref txt, 4);
    }
}

class TabItem
{
    public string Title = "নতুন ট্যাব";
    public Image? Icon;
}

class TabStrip : Control
{
    public readonly List<TabItem> Items = new();
    public int Selected = -1;
    public event Action<int>? SelectedChanged, CloseRequested;
    public event Action? NewTabRequested;
    int hover = -1; bool hoverClose, hoverPlus;
    readonly Font font = new("Segoe UI", 9f);
    Font? iconFont;

    public TabStrip() { DoubleBuffered = true; BackColor = Theme.Green; SetStyle(ControlStyles.ResizeRedraw, true); }

    int S(int v) => v * DeviceDpi / 96;
    Font Icons(float pt) => iconFont ??= new Font(Theme.IconFont, pt);

    Rectangle TabRect(int i)
    {
        int avail = Width - S(8) - S(44);
        int w = Items.Count == 0 ? S(200) : Math.Clamp(avail / Items.Count, S(110), S(230));
        return new Rectangle(S(8) + i * w, S(6), w - S(2), Height - S(6));
    }
    Rectangle CloseRect(Rectangle t) => new(t.Right - S(28), t.Y + (t.Height - S(20)) / 2, S(20), S(20));
    Rectangle PlusRect() => Items.Count == 0 ? new Rectangle(S(8), S(9), S(28), S(28))
        : new Rectangle(TabRect(Items.Count - 1).Right + S(6), S(9), S(28), S(28));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Green);
        for (int i = 0; i < Items.Count; i++)
        {
            var r = TabRect(i); bool sel = i == Selected;
            if (sel) { using var p = Theme.Round(r, S(10), true); using var b = new SolidBrush(Theme.Surface); g.FillPath(b, p); }
            else if (i == hover)
            {
                var hr = new Rectangle(r.X, r.Y + S(3), r.Width, r.Height - S(8));
                using var p = Theme.Round(hr, S(8)); using var b = new SolidBrush(Theme.GreenLight); g.FillPath(b, p);
            }
            var fg = sel ? Theme.Text : Color.White;
            int ix = r.X + S(12), iy = r.Y + (r.Height - S(16)) / 2 - (sel ? 0 : S(2));
            if (Items[i].Icon != null) g.DrawImage(Items[i].Icon!, ix, iy, S(16), S(16));
            else TextRenderer.DrawText(g, "\uE774", Icons(9f), new Rectangle(ix - 2, iy - 2, S(20), S(20)), sel ? Theme.Accent : Color.FromArgb(200, 255, 255, 255), TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);
            var tr = new Rectangle(ix + S(24), r.Y, r.Right - S(32) - (ix + S(24)), r.Height - (sel ? 0 : S(4)));
            TextRenderer.DrawText(g, Items[i].Title, font, tr, fg, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.Left);
            if (sel || i == hover)
            {
                var cr = CloseRect(r);
                if (hoverClose && i == hover) { using var b = new SolidBrush(sel ? Theme.Hover : Theme.GreenLight); g.FillEllipse(b, cr); }
                TextRenderer.DrawText(g, "\uE711", Icons(8f), cr, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
        var pr = PlusRect();
        if (hoverPlus) { using var b = new SolidBrush(Theme.GreenLight); g.FillEllipse(b, pr); }
        TextRenderer.DrawText(g, "\uE710", Icons(9f), pr, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    int Hit(Point p, out bool onClose)
    {
        onClose = false;
        for (int i = 0; i < Items.Count; i++)
            if (TabRect(i).Contains(p)) { onClose = (i == Selected || i == hover) && CloseRect(TabRect(i)).Contains(p); return i; }
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = Hit(e.Location, out bool c); bool pl = PlusRect().Contains(e.Location);
        if (h != hover || c != hoverClose || pl != hoverPlus) { hover = h; hoverClose = c; hoverPlus = pl; Invalidate(); }
        base.OnMouseMove(e);
    }
    protected override void OnMouseLeave(EventArgs e) { hover = -1; hoverClose = hoverPlus = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        int i = Hit(e.Location, out bool c);
        if (e.Button == MouseButtons.Left)
        {
            if (PlusRect().Contains(e.Location)) NewTabRequested?.Invoke();
            else if (i >= 0) { if (c) CloseRequested?.Invoke(i); else SelectedChanged?.Invoke(i); }
        }
        else if (e.Button == MouseButtons.Middle && i >= 0) CloseRequested?.Invoke(i);
        base.OnMouseDown(e);
    }
}

class IconButton : Button
{
    public IconButton(string glyph)
    {
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
        FlatAppearance.MouseOverBackColor = Theme.Hover; FlatAppearance.MouseDownBackColor = Theme.Press;
        BackColor = Theme.Surface; ForeColor = Theme.Text; Text = glyph; Cursor = Cursors.Hand; TabStop = false;
        Font = new Font(Theme.IconFont, 11f);
        UseCompatibleTextRendering = false;
    }
    public void Recolor()
    {
        BackColor = Theme.Surface; ForeColor = Enabled ? Theme.Text : Theme.Disabled;
        FlatAppearance.MouseOverBackColor = Theme.Hover; FlatAppearance.MouseDownBackColor = Theme.Press;
    }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Region?.Dispose();
        Region = new Region(Theme.Round(new Rectangle(0, 0, Width, Height), 8 * DeviceDpi / 96));
    }
    protected override void OnEnabledChanged(EventArgs e) { ForeColor = Enabled ? Theme.Text : Theme.Disabled; base.OnEnabledChanged(e); }
}

class AddressBox : Control
{
    public readonly TextBox Input = new() { BorderStyle = BorderStyle.None, BackColor = Theme.Field, ForeColor = Theme.Text, Font = new Font("Segoe UI", 10f) };
    public bool Secure = true; bool focused;
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, string l);

    public AddressBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
        Controls.Add(Input);
        Input.Enter += (_, _) => { focused = true; Input.BackColor = Theme.FieldFocus; Invalidate(); BeginInvoke(() => Input.SelectAll()); };
        Input.Leave += (_, _) => { focused = false; Input.BackColor = Theme.Field; Invalidate(); };
    }
    int S(int v) => v * DeviceDpi / 96;
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        SendMessage(Input.Handle, 0x1501, (IntPtr)1, "সার্চ করুন বা ঠিকানা লিখুন");
    }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        Input.Left = S(40); Input.Width = Math.Max(10, Width - S(40) - S(16));
        Input.Top = (Height - Input.Height) / 2;
    }
    protected override void OnMouseDown(MouseEventArgs e) { Input.Focus(); base.OnMouseDown(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Surface);
        var r = new Rectangle(1, 1, Width - 3, Height - 3);
        using var p = Theme.Round(r, Height / 2 - 2);
        using (var b = new SolidBrush(focused ? Theme.FieldFocus : Theme.Field)) g.FillPath(b, p);
        using (var pen = new Pen(focused ? Theme.Accent : Theme.Field, focused ? 2f : 1f)) g.DrawPath(pen, p);
        using var f = new Font(Theme.IconFont, 10f);
        TextRenderer.DrawText(g, Secure ? "\uE72E" : "\uE946", f, new Rectangle(S(10), 0, S(26), Height),
            Secure ? Theme.Accent : Color.FromArgb(0xC0, 0x6A, 0x00), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}

class Chip : Control
{
    public Color Fill = Theme.Field, Fore = Theme.Text;
    public Chip() { SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); Font = new Font("Segoe UI", 9f, FontStyle.Bold); }
    public void Fit()
    {
        var s = TextRenderer.MeasureText(Text, Font);
        Size = new Size(s.Width + 28 * DeviceDpi / 96, 30 * DeviceDpi / 96);
    }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Fit(); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Theme.Surface);
        using var p = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), Height / 2);
        using var b = new SolidBrush(Fill); g.FillPath(b, p);
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, Fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

class ProgressLine : Control
{
    readonly System.Windows.Forms.Timer t = new() { Interval = 16 };
    float x; bool busy;
    public bool Busy { get => busy; set { busy = value; if (value) t.Start(); else t.Stop(); Invalidate(); } }
    public ProgressLine() { DoubleBuffered = true; Height = 3; t.Tick += (_, _) => { x += Width / 70f + 1; if (x > Width) x = -Width * 0.35f; Invalidate(); }; }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.Hover);
        if (!busy) return;
        using var b = new LinearGradientBrush(new RectangleF(x, 0, Width * 0.35f, Height), Theme.Accent, Theme.Gold, 0f);
        e.Graphics.FillRectangle(b, x, 0, Width * 0.35f, Height);
    }
    protected override void Dispose(bool d) { if (d) t.Dispose(); base.Dispose(d); }
}

class TextButton : Button
{
    readonly bool primary;
    public TextButton(string text, bool primary = false)
    {
        this.primary = primary; Text = text; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand; TabStop = false; Font = new Font("Segoe UI", 9.5f, primary ? FontStyle.Bold : FontStyle.Regular);
        Recolor();
    }
    public void Recolor()
    {
        BackColor = primary ? Theme.Accent : Theme.Hover; ForeColor = primary ? Color.White : Theme.Text;
        FlatAppearance.MouseOverBackColor = primary ? Theme.GreenLight : Theme.Press;
        FlatAppearance.MouseDownBackColor = primary ? Theme.Green : Theme.Press;
    }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e); Region?.Dispose();
        Region = new Region(Theme.Round(new Rectangle(0, 0, Width, Height), Height / 2));
    }
}

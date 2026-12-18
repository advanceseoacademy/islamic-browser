using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace IslamicBrowser;

static class Theme
{
    public static bool Dark;
    static Color C(int r, int g, int b) => Color.FromArgb(r, g, b);
    public static Color Green => Dark ? C(0x06, 0x12, 0x0E) : C(0x0B, 0x3D, 0x2E);
    public static Color GreenLight => Dark ? C(0x17, 0x2C, 0x25) : C(0x1D, 0x62, 0x4D);
    public static Color Surface => Dark ? C(0x20, 0x31, 0x2A) : C(0xF7, 0xFA, 0xF8);
    public static Color Field => Dark ? C(0x2E, 0x43, 0x3A) : C(0xE8, 0xF0, 0xEC);
    public static Color FieldFocus => Dark ? C(0x38, 0x50, 0x46) : Color.White;
    public static Color Hover => Dark ? C(0x34, 0x4B, 0x41) : C(0xDC, 0xEA, 0xE3);
    public static Color Press => Dark ? C(0x40, 0x5B, 0x4F) : C(0xC9, 0xDD, 0xD3);
    public static Color Accent => Dark ? C(0x3F, 0xB5, 0x93) : C(0x14, 0x70, 0x5A);
    public static Color Gold => C(0xD4, 0xAF, 0x37);
    public static Color Text => Dark ? C(0xE3, 0xEF, 0xE9) : C(0x13, 0x32, 0x2A);
    public static Color Muted => Dark ? C(0x8F, 0xB0, 0xA2) : C(0x6B, 0x82, 0x79);
    public static Color Disabled => Dark ? C(0x55, 0x6B, 0x61) : C(0xB4, 0xC4, 0xBC);
    public static Color MenuBg => Dark ? C(0x25, 0x37, 0x30) : Color.White;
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
    public bool Pinned, Muted;
}

class TabStrip : Control
{
    public readonly List<TabItem> Items = new();
    public int Selected = -1;
    public event Action<int>? SelectedChanged, CloseRequested;
    public event Action? NewTabRequested;
    public event Action<int, Point>? TabContext;
    public event Action<int, int>? TabMoved;     // drag-reorder: (from, to)
    int dragFrom = -1, dragStartX, grabOff, dragX; bool dragging;
    readonly Dictionary<TabItem, float> slide = new();     // easing offsets so neighbours glide into place
    readonly Dictionary<TabItem, float> grow = new();      // 0..1 width factor so a new tab opens smoothly
    readonly System.Windows.Forms.Timer anim = new() { Interval = 15 };
    public void Grow(TabItem it) { if (it.Pinned) return; grow[it] = 0.08f; anim.Start(); Invalidate(); }
    float GW(TabItem t) => grow.TryGetValue(t, out var g) ? g : 1f;
    int hover = -1; bool hoverClose, hoverPlus;
    readonly Font font = new("Segoe UI", 9f);
    Font? iconFont;

    public TabStrip()
    {
        DoubleBuffered = true; BackColor = Theme.Green; SetStyle(ControlStyles.ResizeRedraw, true);
        anim.Tick += (_, _) =>
        {
            foreach (var k in grow.Keys.ToList()) { var g = grow[k] + (1f - grow[k]) * 0.28f; if (g > 0.985f) grow.Remove(k); else grow[k] = g; }
            foreach (var k in slide.Keys.ToList()) { var v = slide[k] * 0.72f; if (Math.Abs(v) < 0.6f) slide.Remove(k); else slide[k] = v; }
            if (slide.Count == 0 && grow.Count == 0 && !dragging) anim.Stop();
            Invalidate();
        };
    }

    // Where a tab is actually painted: dragged tab follows the mouse, others ease from their old slot.
    Rectangle PaintRect(int i)
    {
        var r = TabRect(i);
        if (dragging && i == dragFrom) { r.X = DragLimit(i, dragX - grabOff); return r; }
        if (slide.TryGetValue(Items[i], out var d)) r.X += (int)d;
        return r;
    }
    int DragLimit(int i, int x)
    {
        int pins = Items.Count(t => t.Pinned), lo, hi;
        if (Items[i].Pinned) { lo = 0; hi = pins - 1; } else { lo = pins; hi = Items.Count - 1; }
        return Math.Clamp(x, TabRect(Math.Max(lo, 0)).X, TabRect(Math.Max(hi, 0)).X);
    }

    int S(int v) => v * DeviceDpi / 96;
    Font Icons(float pt) => iconFont ??= new Font(Theme.IconFont, pt);

    Rectangle TabRect(int i)
    {
        int pw = S(46), pinned = Items.Count(t => t.Pinned), normal = Items.Count - pinned;
        int avail = Width - S(8) - S(44) - pinned * pw;
        int w = normal == 0 ? S(200) : Math.Clamp(avail / normal, S(110), S(230));
        int x = S(8);
        for (int k = 0; k < i; k++) x += Items[k].Pinned ? pw : (int)(w * GW(Items[k]));
        int wi = Items[i].Pinned ? pw : (int)(w * GW(Items[i]));
        return new Rectangle(x, S(6), wi - S(2), Height - S(6));
    }
    Rectangle CloseRect(Rectangle t) => new(t.Right - S(28), t.Y + (t.Height - S(20)) / 2, S(20), S(20));
    Rectangle PlusRect() => Items.Count == 0 ? new Rectangle(S(8), S(9), S(28), S(28))
        : new Rectangle(TabRect(Items.Count - 1).Right + S(6), S(9), S(28), S(28));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Green);
        var order = Enumerable.Range(0, Items.Count).Where(k => !(dragging && k == dragFrom)).ToList();
        if (dragging && dragFrom >= 0 && dragFrom < Items.Count) order.Add(dragFrom);   // dragged tab on top
        foreach (int i in order)
        {
            var r = PaintRect(i); bool sel = i == Selected;
            if (sel)
            {
                using var p = Theme.Round(r, S(10), true); using var b = new SolidBrush(Theme.Surface); g.FillPath(b, p);
                if (Theme.Dark) { using var pen = new Pen(Theme.Gold, S(2)); g.DrawLine(pen, r.X + S(10), r.Y + 1, r.Right - S(10), r.Y + 1); }
            }
            else if (i == hover)
            {
                var hr = new Rectangle(r.X, r.Y + S(3), r.Width, r.Height - S(8));
                using var p = Theme.Round(hr, S(8)); using var b = new SolidBrush(Theme.GreenLight); g.FillPath(b, p);
            }
            var fg = sel ? Theme.Text : Color.White;
            if (!sel && i + 1 < Items.Count && i + 1 != Selected && hover != i && hover != i + 1)
            {
                using var sep = new Pen(Color.FromArgb(70, 255, 255, 255));
                g.DrawLine(sep, r.Right + S(1), r.Y + S(10), r.Right + S(1), r.Bottom - S(12));
            }
            if (Items[i].Pinned)
            {
                int px = r.X + (r.Width - S(16)) / 2, py = r.Y + (r.Height - S(16)) / 2 - (sel ? 0 : S(2));
                if (Items[i].Icon != null) g.DrawImage(Items[i].Icon!, px, py, S(16), S(16));
                else TextRenderer.DrawText(g, "\uE774", Icons(9f), new Rectangle(px - 2, py - 2, S(20), S(20)), sel ? Theme.Accent : Color.FromArgb(200, 255, 255, 255), TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);
                continue;
            }
            int ix = r.X + S(12), iy = r.Y + (r.Height - S(16)) / 2 - (sel ? 0 : S(2));
            if (Items[i].Icon != null) g.DrawImage(Items[i].Icon!, ix, iy, S(16), S(16));
            else TextRenderer.DrawText(g, "\uE774", Icons(9f), new Rectangle(ix - 2, iy - 2, S(20), S(20)), sel ? Theme.Accent : Color.FromArgb(200, 255, 255, 255), TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);
            var tr = new Rectangle(ix + S(24), r.Y, r.Right - S(32) - (Items[i].Muted ? S(22) : 0) - (ix + S(24)), r.Height - (sel ? 0 : S(4)));
            TextRenderer.DrawText(g, Items[i].Title, font, tr, fg, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.Left);
            if (Items[i].Muted)
                TextRenderer.DrawText(g, "\uE74F", Icons(9f), new Rectangle(r.Right - S(54), r.Y, S(22), r.Height - (sel ? 0 : S(4))), fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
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
            if (TabRect(i).Contains(p)) { onClose = !Items[i].Pinned && (i == Selected || i == hover) && CloseRect(TabRect(i)).Contains(p); return i; }
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && dragFrom >= 0 && dragFrom < Items.Count)
        {
            if (!dragging && Math.Abs(e.X - dragStartX) > S(6)) { dragging = true; anim.Start(); }
            if (dragging)
            {
                dragX = e.X;
                int cx = DragLimit(dragFrom, dragX - grabOff) + TabRect(dragFrom).Width / 2;   // centre of dragged tab
                int to = cx < TabRect(0).X ? 0 : Items.Count - 1;
                for (int j = 0; j < Items.Count; j++) { var r = TabRect(j); if (cx >= r.X && cx < r.Right + S(2)) { to = j; break; } }
                int pins = Items.Count(t => t.Pinned);
                to = Items[dragFrom].Pinned ? Math.Min(to, pins - 1) : Math.Max(to, pins);
                if (to >= 0 && to < Items.Count && to != dragFrom)
                {
                    var before = Items.ToDictionary(t => t, t => TabRect(Items.IndexOf(t)).X);
                    var from = dragFrom; var moving = Items[from]; dragFrom = to; TabMoved?.Invoke(from, to);
                    for (int k = 0; k < Items.Count; k++)
                        if (Items[k] != moving && before.TryGetValue(Items[k], out var ox))
                        { slide.TryGetValue(Items[k], out var cur); slide[Items[k]] = cur + (ox - TabRect(k).X); }
                    anim.Start();
                }
                Invalidate();
            }
        }
        int h = Hit(e.Location, out bool c); bool pl = PlusRect().Contains(e.Location);
        if (h != hover || c != hoverClose || pl != hoverPlus) { hover = h; hoverClose = c; hoverPlus = pl; Invalidate(); }
        base.OnMouseMove(e);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (dragging && dragFrom >= 0 && dragFrom < Items.Count)   // let the dropped tab glide into its slot
        { slide[Items[dragFrom]] = DragLimit(dragFrom, dragX - grabOff) - TabRect(dragFrom).X; anim.Start(); }
        dragFrom = -1; dragging = false; Invalidate(); base.OnMouseUp(e);
    }
    protected override void OnMouseLeave(EventArgs e) { hover = -1; hoverClose = hoverPlus = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        int i = Hit(e.Location, out bool c);
        if (e.Button == MouseButtons.Left)
        {
            if (PlusRect().Contains(e.Location)) NewTabRequested?.Invoke();
            else if (i >= 0) { if (c) CloseRequested?.Invoke(i); else { SelectedChanged?.Invoke(i); dragFrom = i; dragStartX = e.X; dragX = e.X; grabOff = e.X - TabRect(i).X; dragging = false; } }
        }
        else if (e.Button == MouseButtons.Middle && i >= 0) CloseRequested?.Invoke(i);
        else if (e.Button == MouseButtons.Right && i >= 0) TabContext?.Invoke(i, e.Location);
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
        Input.DoubleClick += (_, _) => Input.SelectAll();    // double-click selects the whole address, not one word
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

class NoFocusList : ListBox
{
    public NoFocusList() { SetStyle(ControlStyles.Selectable, false); }
}

/// Dropdown shown under the address bar (Chrome-style suggestions).
class SuggestPopup : Panel
{
    readonly NoFocusList list = new() { DrawMode = DrawMode.OwnerDrawFixed, BorderStyle = BorderStyle.None, IntegralHeight = false, TabStop = false };
    public event Action<Sugg>? Chosen;
    int S(int v) => v * DeviceDpi / 96;
    public int RowHeight => S(38);
    public int Count => list.Items.Count;
    public int SelectedIndex { get => list.SelectedIndex; set => list.SelectedIndex = value; }
    public Sugg? Current => list.SelectedItem as Sugg;

    public SuggestPopup()
    {
        Padding = new Padding(1, S(6), 1, S(6));
        list.Dock = DockStyle.Fill; list.ItemHeight = S(38);
        Controls.Add(list);
        list.DrawItem += Draw;
        list.MouseMove += (_, e) => { int i = list.IndexFromPoint(e.Location); if (i >= 0 && i != list.SelectedIndex) list.SelectedIndex = i; };
        list.MouseDown += (_, e) => { int i = list.IndexFromPoint(e.Location); if (i >= 0 && e.Button == MouseButtons.Left && list.Items[i] is Sugg s) Chosen?.Invoke(s); };
    }

    public void SetItems(List<Sugg> items)
    {
        list.BeginUpdate(); list.Items.Clear();
        foreach (var s in items) list.Items.Add(s);
        list.EndUpdate();
        list.SelectedIndex = -1;
        BackColor = Theme.MenuBg; list.BackColor = Theme.MenuBg;
    }

    public void Move(int delta)
    {
        if (Count == 0) return;
        int i = list.SelectedIndex + delta;
        if (i < 0) i = Count - 1; else if (i >= Count) i = 0;
        list.SelectedIndex = i;
    }

    void Draw(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || list.Items[e.Index] is not Sugg s) return;
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var b = new SolidBrush(Theme.MenuBg)) g.FillRectangle(b, e.Bounds);
        if ((e.State & DrawItemState.Selected) != 0)
        {
            using var p = Theme.Round(new Rectangle(e.Bounds.X + S(6), e.Bounds.Y + 1, e.Bounds.Width - S(12), e.Bounds.Height - 2), S(8));
            using var b = new SolidBrush(Theme.Hover); g.FillPath(b, p);
        }
        var glyph = s.Kind switch { 'H' => "\uE81C", 'B' => "\uE734", _ => "\uE721" };
        using var f = new Font(Theme.IconFont, 10f);
        TextRenderer.DrawText(g, glyph, f, new Rectangle(e.Bounds.X + S(14), e.Bounds.Y, S(26), e.Bounds.Height), s.Kind == 'B' ? Theme.Gold : Theme.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        int x = e.Bounds.X + S(48);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.Left;
        if (s.Url.Length > 0)
        {
            string host = s.Url; try { host = new Uri(s.Url).Host.Replace("www.", ""); } catch { }
            int half = (e.Bounds.Width - S(60)) * 55 / 100;
            TextRenderer.DrawText(g, s.Text, Font, new Rectangle(x, e.Bounds.Y, half, e.Bounds.Height), Theme.Text, flags);
            TextRenderer.DrawText(g, "— " + host, Font, new Rectangle(x + half, e.Bounds.Y, e.Bounds.Width - x - half - S(12), e.Bounds.Height), Theme.Muted, flags);
        }
        else TextRenderer.DrawText(g, s.Text, Font, new Rectangle(x, e.Bounds.Y, e.Bounds.Width - x - S(12), e.Bounds.Height), Theme.Text, flags);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var p = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), S(12));
        using var pen = new Pen(Theme.Press); e.Graphics.DrawPath(pen, p);
    }
    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        Region?.Dispose(); Region = new Region(Theme.Round(new Rectangle(0, 0, Width, Height), S(12)));
    }
}

/// Chrome-style bookmarks bar: one chip per bookmark, overflow chevron for the rest.
class BookmarkBar : Control
{
    public Func<List<Bookmark>> Source = () => new();
    public event Action<Bookmark, bool>? OpenRequested;        // (bookmark, inNewTab)
    public event Action<Bookmark, Point>? ItemContext;
    public event Action<List<Bookmark>, Point>? OverflowRequested;
    public event Action? ManageRequested;
    readonly List<(Rectangle r, Bookmark b)> hits = new();
    Rectangle more; List<Bookmark> hidden = new(); int hover = -1; bool hoverMore;
    readonly Font font = new("Segoe UI", 9.5f);
    Font? iconFont;

    public BookmarkBar() { DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw, true); }
    int S(int v) => v * DeviceDpi / 96;
    Font Icons => iconFont ??= new Font(Theme.IconFont, 9f);
    static string Label(Bookmark b)
    {
        var t = string.IsNullOrWhiteSpace(b.Title) ? b.Url.Replace("https://", "").Replace("http://", "").TrimEnd('/') : b.Title.Trim();
        return t.Length > 24 ? t[..24] + "…" : t;
    }

    void Relayout()
    {
        hits.Clear(); hidden = new(); more = Rectangle.Empty;
        var list = Source(); int x = S(10), h = Height - S(8), y = S(4), limit = Width - S(44);
        for (int i = 0; i < list.Count; i++)
        {
            int w = TextRenderer.MeasureText(Label(list[i]), font).Width + S(40);
            if (x + w > limit && i < list.Count) { hidden = list.Skip(i).ToList(); break; }
            hits.Add((new Rectangle(x, y, w, h), list[i])); x += w + S(2);
        }
        if (hidden.Count > 0) more = new Rectangle(Width - S(38), y, S(30), h);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Theme.Surface);
        using (var line = new Pen(Theme.Hover)) g.DrawLine(line, 0, Height - 1, Width, Height - 1);
        Relayout();
        if (hits.Count == 0)
        {
            TextRenderer.DrawText(g, "বুকমার্ক নেই — পেজে গিয়ে ☆ চাপুন বা Ctrl+D দিন", font, new Rectangle(S(12), 0, Width - S(24), Height), Theme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            return;
        }
        for (int i = 0; i < hits.Count; i++)
        {
            var (r, b) = hits[i];
            if (i == hover) { using var p = Theme.Round(r, S(8)); using var br = new SolidBrush(Theme.Hover); g.FillPath(br, p); }
            TextRenderer.DrawText(g, "", Icons, new Rectangle(r.X + S(8), r.Y, S(18), r.Height), Theme.Gold, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, Label(b), font, new Rectangle(r.X + S(28), r.Y, r.Width - S(30), r.Height), Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
        if (hidden.Count > 0)
        {
            if (hoverMore) { using var p = Theme.Round(more, S(8)); using var br = new SolidBrush(Theme.Hover); g.FillPath(br, p); }
            TextRenderer.DrawText(g, "", Icons, more, Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    int HitAt(Point p) { for (int i = 0; i < hits.Count; i++) if (hits[i].r.Contains(p)) return i; return -1; }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = HitAt(e.Location); bool m = hidden.Count > 0 && more.Contains(e.Location);
        if (h != hover || m != hoverMore) { hover = h; hoverMore = m; Cursor = (h >= 0 || m) ? Cursors.Hand : Cursors.Default; Invalidate(); }
        base.OnMouseMove(e);
    }
    protected override void OnMouseLeave(EventArgs e) { hover = -1; hoverMore = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        int i = HitAt(e.Location);
        if (i >= 0)
        {
            if (e.Button == MouseButtons.Left) OpenRequested?.Invoke(hits[i].b, ModifierKeys.HasFlag(Keys.Control));
            else if (e.Button == MouseButtons.Middle) OpenRequested?.Invoke(hits[i].b, true);
            else if (e.Button == MouseButtons.Right) ItemContext?.Invoke(hits[i].b, e.Location);
        }
        else if (hidden.Count > 0 && more.Contains(e.Location) && e.Button == MouseButtons.Left) OverflowRequested?.Invoke(hidden, new Point(more.Left, Height));
        else if (e.Button == MouseButtons.Right) ManageRequested?.Invoke();
        base.OnMouseUp(e);
    }
}

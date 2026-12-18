using System.Diagnostics;
using System.Media;
using System.Text.Json;
using Microsoft.Win32;
using System.Security.Cryptography;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace IslamicBrowser;

class BTab
{
    public TabItem Item = new();
    public WebView2 View = null!;
    public bool Loading;
    public string? PendingUrl;   // restored tab that has not been loaded yet
    public bool FocusAddress;    // user-opened new tab: put the cursor in the address bar
}

class MainForm : Form
{
    const string HomeUrl = "https://islamic.home/home.html";
    const string StoreUrl = "https://islamic.home/store.html";
    const string BookmarksUrl = "https://islamic.home/bookmarks.html";
    readonly BookmarkBar bmBar = new() { Dock = DockStyle.Top, Height = 34 * 96 / 96 };
    const string HistoryUrl = "https://islamic.home/history.html";
    const string ExtensionsUrl = "https://islamic.home/extensions.html";
    const string PasswordsUrl = "https://islamic.home/passwords.html";
    const string SettingsUrl = "https://islamic.home/settings.html";
    readonly List<BTab> tabs = new();
    readonly TabStrip strip = new() { Dock = DockStyle.Top };
    readonly Panel toolbar = new() { Dock = DockStyle.Top, BackColor = Theme.Surface };
    readonly ProgressLine progress = new() { Dock = DockStyle.Top };
    readonly Panel content = new() { Dock = DockStyle.Fill, BackColor = Color.White };
    readonly IconButton back = new("\uE72B"), fwd = new("\uE72A"), reload = new("\uE72C"), home = new("\uE80F"), menuBtn = new("\uE712"), starBtn = new("\uE734");
    readonly AddressBox address = new();
    readonly SuggestPopup popup = new() { Visible = false };
    CancellationTokenSource? sugCts;
    bool progText;
    string typedText = "";
    readonly Panel saveBar = new() { Dock = DockStyle.Top, Visible = false };
    readonly Label saveLabel = new() { AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 10f) };
    readonly TextButton saveYes = new("সংরক্ষণ করুন", true), saveNo = new("এখন নয়"), saveNever = new("কখনো নয়");
    (string origin, string user, string pass)? pendingSave;
    readonly Panel findBar = new() { Visible = false };   // floating card over the page, top-right
    readonly TextBox findBox = new() { BorderStyle = BorderStyle.None, Font = new Font("Segoe UI", 10.5f) };
    readonly Label findCount = new() { AutoSize = true, Font = new Font("Segoe UI", 9f) };
    readonly IconButton findCase = new("Aa") { Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
    bool caseOn;
    readonly IconButton findPrev = new("\uE70E"), findNext = new("\uE70D"), findClose = new("\uE711");
    readonly Chip prayerChip = new() { Visible = false, Cursor = Cursors.Hand };
    readonly Chip updateChip = new() { Visible = false, Fill = Theme.Gold, Fore = Theme.Green, Cursor = Cursors.Hand };
    long menuClosedAt;
    // private window profile: a throw-away folder, deleted when the window closes
    static readonly string privDir = Path.Combine(Path.GetTempPath(), "IslamicBrowserPrivate_" + Guid.NewGuid().ToString("N"));
    readonly ContextMenuStrip menu = new() { Font = new Font("Segoe UI", 10f), ShowImageMargin = false };
    static readonly Icon AppIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
    readonly NotifyIcon tray = new() { Icon = AppIcon, Visible = true, Text = "Islamic Browser" };
    readonly System.Windows.Forms.Timer clock = new() { Interval = 20000 };
    CoreWebView2Environment? env;
    PrayerTimes? prayers;
    string lastAlert = "";

    int S(int v) => v * DeviceDpi / 96;
    BTab? Cur => strip.Selected >= 0 && strip.Selected < tabs.Count ? tabs[strip.Selected] : null;

    public MainForm()
    {
        if (Program.Private) { tray.Visible = false; }
        Text = Program.Private ? "🕶 Islamic Browser — প্রাইভেট উইন্ডো" : "Islamic Browser v" + (System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "");
        Size = new Size(1280, 820);
        MinimumSize = new Size(640, 420);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Green;
        Icon = AppIcon;
        KeyPreview = true;

        strip.Height = S(40);
        toolbar.Height = S(48);
        Controls.Add(content); content.Controls.Add(findBar); Controls.Add(saveBar); Controls.Add(progress); Controls.Add(bmBar); Controls.Add(toolbar); Controls.Add(strip);
        foreach (Control c in new Control[] { back, fwd, reload, home, address, starBtn, prayerChip, updateChip, menuBtn }) toolbar.Controls.Add(c);
        toolbar.Resize += (_, _) => LayoutToolbar();
        LayoutToolbar();
        back.Enabled = fwd.Enabled = false;
        Blocker.Enabled = Store.Settings.Blocker;
        Blocker.Load(); _ = Blocker.RefreshAsync();
        starBtn.Click += (_, _) => ToggleBookmark();

        back.Click += (_, _) => Cur?.View.GoBack();
        fwd.Click += (_, _) => Cur?.View.GoForward();
        reload.Click += (_, _) => { if (Cur is { Loading: true }) Cur.View.CoreWebView2.Stop(); else Cur?.View.Reload(); };
        home.Click += (_, _) => Navigate(HomeUrl);
        Controls.Add(popup);
        address.Input.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; HideSuggest(); Navigate(address.Input.Text); Cur?.View.Focus(); }
            else if ((e.KeyCode == Keys.Down || e.KeyCode == Keys.Up) && popup.Visible)
            {
                e.SuppressKeyPress = true; popup.Move(e.KeyCode == Keys.Down ? 1 : -1);
                if (popup.Current is { } sg) SetAddressText(sg.Kind is 'H' or 'B' ? sg.Url : sg.Text);
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                if (popup.Visible) { HideSuggest(); SetAddressText(typedText); } else { UpdateChrome(); Cur?.View.Focus(); }
            }
        };
        address.Input.TextChanged += async (_, _) => { if (progText || !address.Input.Focused) return; typedText = address.Input.Text; await UpdateSuggestions(); };
        address.Input.Leave += (_, _) => HideSuggest();
        popup.Chosen += sg => { HideSuggest(); SetAddressText(sg.Kind is 'H' or 'B' ? sg.Url : sg.Text); Navigate(address.Input.Text); Cur?.View.Focus(); };
        Deactivate += (_, _) => HideSuggest();

        strip.NewTabRequested += async () => await NewTab();
        strip.SelectedChanged += Select;
        strip.CloseRequested += CloseTab;
        strip.TabContext += ShowTabMenu;
        strip.TabMoved += MoveTab;

        BuildMenu();
        // clicking ⋯ again while the menu is open closes it (the click that dismisses the menu must not reopen it)
        menu.Closed += (_, _) => menuClosedAt = Environment.TickCount64;
        menuBtn.Click += (_, _) =>
        {
            if (Environment.TickCount64 - menuClosedAt < 300) return;
            menu.Show(menuBtn, new Point(menuBtn.Width, menuBtn.Height + S(4)), ToolStripDropDownDirection.BelowLeft);
        };

        saveBar.Height = S(46);
        foreach (Control c in new Control[] { saveLabel, saveYes, saveNo, saveNever }) saveBar.Controls.Add(c);
        saveBar.Resize += (_, _) =>
        {
            int h = S(32), y = (saveBar.Height - h) / 2, x = saveBar.Width - S(12);
            foreach (var b in new[] { saveNever, saveNo, saveYes }) { int w = TextRenderer.MeasureText(b.Text, b.Font).Width + S(32); x -= w; b.SetBounds(x, y, w, h); x -= S(8); }
            saveLabel.SetBounds(S(16), 0, Math.Max(100, x - S(16)), saveBar.Height);
        };
        saveBar.Paint += (_, e) => e.Graphics.DrawLine(new Pen(Theme.Hover), 0, saveBar.Height - 1, saveBar.Width, saveBar.Height - 1);
        saveYes.Click += (_, _) => { if (pendingSave is { } p) Vault.Upsert(p.origin, p.user, p.pass); HideSaveBar(); };
        saveNo.Click += (_, _) => HideSaveBar();
        saveNever.Click += (_, _) => { if (pendingSave is { } p) Vault.SetNever(p.origin); HideSaveBar(); };

        bmBar.Height = S(34); bmBar.Visible = Store.Settings.BookmarksBar; bmBar.Source = () => Store.Bookmarks;
        bmBar.OpenRequested += (b, nt) => { if (nt) _ = AddTab(b.Url); else Navigate(b.Url); };
        bmBar.ItemContext += ShowBookmarkMenu;
        bmBar.OverflowRequested += (list, pt) =>
        {
            var m = NewPopupMenu();
            foreach (var b in list.Take(40)) { var bb = b; m.Items.Add(MI(Short(bb.Title.Length > 0 ? bb.Title : bb.Url, 40), () => Navigate(bb.Url))); }
            Round(m); m.Show(bmBar, pt);
        };
        bmBar.ManageRequested += () => _ = AddTab(BookmarksUrl);
        findBar.Size = new Size(S(388), S(48));
        foreach (Control c in new Control[] { findBox, findCount, findCase, findPrev, findNext, findClose }) findBar.Controls.Add(c);
        findBar.Resize += (_, _) => LayoutFind();
        findCount.TextChanged += (_, _) => LayoutFind();
        content.Resize += (_, _) => PlaceFind();
        findBar.Paint += PaintFind;
        findBox.Enter += (_, _) => { RecolorFind(); findBar.Invalidate(); };
        findBox.Leave += (_, _) => { RecolorFind(); findBar.Invalidate(); };
        findCase.Click += (_, _) => { caseOn = !caseOn; RecolorFind(); DoFind(false, true); findBox.Focus(); };
        findPrev.Click += (_, _) => DoFind(true);
        findNext.Click += (_, _) => DoFind(false);
        findClose.Click += (_, _) => CloseFind();
        findBox.TextChanged += (_, _) => DoFind(false, true);
        findBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { DoFind(e.Shift); e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Escape) { CloseFind(); e.SuppressKeyPress = true; }
        };

        KeyDown += (_, e) => { if (Shortcut(e.KeyCode, e.Control, e.Shift, e.Alt)) e.Handled = e.SuppressKeyPress = true; };
        FormClosing += (_, _) => SaveSession();
        FormClosed += (_, _) =>
        {
            tray.Dispose(); Updater.ApplyOnExit();
            if (Program.Private)
            {
                // the process ends right after this, so a detached helper deletes the temp profile once WebView2 has let go of it
                try { Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping -n 5 127.0.0.1 >nul & rmdir /s /q \"{privDir}\"") { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden }); } catch { }
            }
        };

        ApplyTheme();

        Load += async (_, _) =>
        {
            if (Program.Private)
                foreach (var d in Directory.GetDirectories(Path.GetTempPath(), "IslamicBrowserPrivate_*"))
                    try { if (d != privDir && Directory.GetLastWriteTime(d) < DateTime.Now.AddHours(-12)) Directory.Delete(d, true); } catch { }
            var data = Program.Private ? privDir : Store.WebViewDir;
            env = await CoreWebView2Environment.CreateAsync(null, data, new CoreWebView2EnvironmentOptions { AreBrowserExtensionsEnabled = true });
            await RestoreOrHome();
            if (Program.Private) return;     // private window: no prayer chip / update checks of its own
            clock.Tick += (_, _) => Tick();
            clock.Start();
            await RefreshPrayers();
            _ = CheckUpdate();
        };
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.StyleTitleBar(Handle); }

    void LayoutToolbar()
    {
        int sz = S(36), y = S(6), gap = S(2), x = S(8);
        foreach (var b in new[] { back, fwd, reload, home }) { b.SetBounds(x, y, sz, sz); x += sz + gap; }
        menuBtn.SetBounds(toolbar.Width - S(8) - sz, y, sz, sz);
        starBtn.SetBounds(menuBtn.Left - S(2) - sz, y, sz, sz);
        int right = starBtn.Left - S(6);
        if (updateChip.Visible) { updateChip.Fit(); updateChip.Location = new Point(right - updateChip.Width, S(9)); right = updateChip.Left - S(6); }
        bool showPrayer = prayers != null && Store.Settings.Chip && toolbar.Width > S(900);
        prayerChip.Visible = showPrayer;
        if (showPrayer) { prayerChip.Fit(); prayerChip.Location = new Point(right - prayerChip.Width, S(9)); right = prayerChip.Left - S(8); }
        address.SetBounds(x + S(6), S(7), Math.Max(S(120), right - x - S(6)), S(34));
    }

    bool Shortcut(Keys k, bool ctrl, bool shift, bool alt)
    {
        if (ctrl && !alt)
        {
            switch (k)
            {
                case Keys.T when shift: if (closedTabs.Count > 0) _ = AddTab(closedTabs.Pop()); return true;
                case Keys.T: _ = NewTab(); return true;
                case Keys.N when shift: NewPrivateWindow(); return true;
                case Keys.N: NewWindow(); return true;
                case Keys.W: CloseTab(strip.Selected); return true;
                case Keys.L: address.Input.Focus(); return true;
                case Keys.D: ToggleBookmark(); return true;
                case Keys.J: Cur?.View.CoreWebView2?.OpenDefaultDownloadDialog(); return true;
                case Keys.P: Cur?.View.CoreWebView2?.ShowPrintUI(); return true;
                case Keys.F: ShowFind(); return true;
                case Keys.H: _ = AddTab(HistoryUrl); return true;
                case Keys.B when shift: ToggleBookmarksBar(); return true;
                case Keys.O when shift: _ = AddTab(BookmarksUrl); return true;
                case Keys.R: Cur?.View.Reload(); return true;
                case Keys.Oemplus: case Keys.Add: Zoom(+0.1); return true;
                case Keys.OemMinus: case Keys.Subtract: Zoom(-0.1); return true;
                case Keys.D0: case Keys.NumPad0: Zoom(0); return true;
                case Keys.Oemcomma: _ = AddTab(SettingsUrl); return true;
                case Keys.Tab when tabs.Count > 1: Select((strip.Selected + (shift ? tabs.Count - 1 : 1)) % tabs.Count); return true;
            }
        }
        if (alt && k == Keys.Left) { Cur?.View.GoBack(); return true; }
        if (alt && k == Keys.Right) { Cur?.View.GoForward(); return true; }
        if (k == Keys.F5) { Cur?.View.Reload(); return true; }
        if (k == Keys.F12) { Cur?.View.CoreWebView2?.OpenDevToolsWindow(); return true; }
        if (k == Keys.Escape && findBar.Visible) { CloseFind(); return true; }
        return false;
    }

    Rectangle PillRect() => new(S(8), S(9), S(228), S(30));
    void LayoutFind()
    {
        var pill = PillRect();
        int cw = findCount.PreferredSize.Width;
        findCount.Location = new Point(pill.Right - S(12) - cw, pill.Y + (pill.Height - findCount.Height) / 2);
        findBox.SetBounds(pill.X + S(12), pill.Y + (pill.Height - findBox.Height) / 2, Math.Max(S(40), findCount.Left - pill.X - S(18)), findBox.Height);
        int x = pill.Right + S(6), sz = S(32);
        findCase.SetBounds(x, S(8), sz, sz); x += sz + S(8);
        foreach (var b in new[] { findPrev, findNext, findClose }) { b.SetBounds(x, S(8), sz, sz); x += sz; }
    }
    void PlaceFind()
    {
        findBar.Location = new Point(Math.Max(0, content.Width - findBar.Width - S(18)), S(10));
    }
    void RecolorFind()
    {
        var fill = findBox.Focused ? Theme.FieldFocus : Theme.Field;
        findBox.BackColor = fill; findCount.BackColor = fill;
        if (findCount.ForeColor != Color.IndianRed) findCount.ForeColor = Theme.Muted;
        findBar.BackColor = Theme.Surface;
        findCase.BackColor = caseOn ? Theme.Hover : Theme.Surface;
        findCase.ForeColor = caseOn ? Theme.Accent : Theme.Muted;
        findCase.FlatAppearance.MouseOverBackColor = Theme.Hover;
    }
    void PaintFind(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var card = Theme.Round(new Rectangle(0, 0, findBar.Width - 1, findBar.Height - 1), S(14)))
        using (var pen = new Pen(Theme.Press)) g.DrawPath(pen, card);
        var pill = PillRect();
        using (var pp = Theme.Round(pill, S(15)))
        {
            using var fb = new SolidBrush(findBox.Focused ? Theme.FieldFocus : Theme.Field); g.FillPath(fb, pp);
            using var bp = new Pen(findBox.Focused ? Theme.Accent : Color.Transparent, S(1) + 0.5f); if (findBox.Focused) g.DrawPath(bp, pp);
        }
        using var sep = new Pen(Theme.Press); int sx = findCase.Right + S(4);
        g.DrawLine(sep, sx, S(14), sx, findBar.Height - S(14));
    }
    void ShowFind()
    {
        findBar.Visible = true; RecolorFind(); LayoutFind(); PlaceFind(); findBar.BringToFront();
        findBar.Region?.Dispose(); findBar.Region = new Region(Theme.Round(new Rectangle(0, 0, findBar.Width, findBar.Height), S(14)));
        findBox.Focus(); findBox.SelectAll();
    }
    void CloseFind()
    {
        findBar.Visible = false; findCount.Text = ""; findCount.ForeColor = Theme.Muted;
        var core = Cur?.View.CoreWebView2;
        try { core?.Find.Stop(); } catch { _ = core?.ExecuteScriptAsync("window.getSelection().removeAllRanges()"); }
        Cur?.View.Focus();
    }
    string lastTerm = ""; bool lastCase; CoreWebView2? hookedFind;
    // Uses the browser's built-in find (searches every frame, e.g. editor iframes, and highlights all matches).
    async void DoFind(bool backwards, bool fresh = false)
    {
        var core = Cur?.View.CoreWebView2; var t = findBox.Text;
        if (core == null) return;
        if (t.Length == 0) { try { core.Find.Stop(); } catch { } findCount.Text = ""; lastTerm = ""; return; }
        if (caseOn != lastCase) { lastCase = caseOn; fresh = true; }
        try
        {
            var f = core.Find;
            if (hookedFind != core)
            {
                hookedFind = core;
                void upd() { if (Cur?.View.CoreWebView2 == core) findCount.ForeColor = f.MatchCount == 0 ? Color.IndianRed : Theme.Muted; findCount.Text = f.MatchCount == 0 ? "0/0" : $"{f.ActiveMatchIndex}/{f.MatchCount}"; }
                f.MatchCountChanged += (_, _) => upd(); f.ActiveMatchIndexChanged += (_, _) => upd();
            }
            if (fresh || t != lastTerm)
            {
                lastTerm = t;
                var o = env.CreateFindOptions();
                o.FindTerm = t; o.IsCaseSensitive = caseOn; o.ShouldHighlightAllMatches = true; o.SuppressDefaultFindDialog = true;
                await f.StartAsync(o);
            }
            else if (backwards) f.FindPrevious(); else f.FindNext();
        }
        catch   // older WebView2 runtime without the find API
        {
            var js = (fresh ? "window.getSelection().removeAllRanges();" : "") +
                     $"window.find({JsonSerializer.Serialize(t)},false,{(backwards ? "true" : "false")},true)";
            _ = core.ExecuteScriptAsync(js);
        }
    }

    static bool SystemDark() => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int v && v == 0;

    void ApplyTheme()
    {
        var mode = Store.Settings.Theme;
        Theme.Dark = mode == "dark" || (mode == "auto" && SystemDark());
        BackColor = Theme.Green; strip.BackColor = Theme.Green;
        toolbar.BackColor = Theme.Surface; bmBar.BackColor = Theme.Surface; findBar.BackColor = Theme.Surface; saveBar.BackColor = Theme.Surface;
        saveLabel.ForeColor = Theme.Text; saveLabel.BackColor = Theme.Surface; saveYes.Recolor(); saveNo.Recolor(); saveNever.Recolor(); content.BackColor = Theme.Surface;
        foreach (var b in new[] { back, fwd, reload, home, menuBtn, starBtn, findPrev, findNext, findClose }) b.Recolor();
        popup.BackColor = Theme.MenuBg;
        address.Input.ForeColor = Theme.Text; address.Input.BackColor = Theme.Field; address.Invalidate();
        RecolorFind();
        findBox.BackColor = Theme.Field; findBox.ForeColor = Theme.Text;
        if (prayers != null) Tick();
        menu.Items.Clear(); BuildMenu();
        if (IsHandleCreated) Theme.StyleTitleBar(Handle);
        strip.Invalidate(); progress.Invalidate(); findBar.Invalidate(); bmBar.Invalidate();
        var scheme = mode == "dark" ? CoreWebView2PreferredColorScheme.Dark : mode == "light" ? CoreWebView2PreferredColorScheme.Light : CoreWebView2PreferredColorScheme.Auto;
        foreach (var t in tabs) if (t.View.CoreWebView2 != null) t.View.CoreWebView2.Profile.PreferredColorScheme = scheme;
        UpdateChrome();
    }

    class MenuColors : ProfessionalColorTable
    {
        public override Color MenuItemSelected => Theme.Hover;
        public override Color MenuItemBorder => Theme.Hover;
        public override Color MenuItemSelectedGradientBegin => Theme.Hover;
        public override Color MenuItemSelectedGradientEnd => Theme.Hover;
        public override Color MenuBorder => Theme.Press;
        public override Color ToolStripDropDownBackground => Theme.MenuBg;
        public override Color ImageMarginGradientBegin => Theme.MenuBg;
        public override Color ImageMarginGradientMiddle => Theme.MenuBg;
        public override Color ImageMarginGradientEnd => Theme.MenuBg;
        public override Color SeparatorDark => Theme.Hover;
        public override Color SeparatorLight => Theme.MenuBg;
    }

    class MenuRenderer : ToolStripProfessionalRenderer
    {
        public MenuRenderer() : base(new MenuColors()) { RoundedEdges = false; }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        { using var b = new SolidBrush(Theme.MenuBg); e.Graphics.FillRectangle(b, e.AffectedBounds); }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip is not ToolStripDropDown) return;
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var p = Theme.Round(new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1), 10);
            using var pen = new Pen(Theme.Press); e.Graphics.DrawPath(pen, p);
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var p = Theme.Round(new Rectangle(6, 1, e.Item.Width - 12, e.Item.Height - 2), 6);
            using var b = new SolidBrush(Theme.Hover); e.Graphics.FillPath(b, p);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using var pen = new Pen(Theme.Hover);
            int y = e.Item.Height / 2; e.Graphics.DrawLine(pen, 14, y, e.Item.Width - 14, y);
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Theme.Text; base.OnRenderArrow(e); }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Disabled; base.OnRenderItemText(e);
            if (e.Item.Tag is string k && k.Length > 0)
                TextRenderer.DrawText(e.Graphics, k, e.TextFont, new Rectangle(0, e.TextRectangle.Y, e.Item.Width - 18, e.TextRectangle.Height), Theme.Muted,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    static void Round(ToolStripDropDown d)
    {
        d.Opened += (_, _) => { d.Region?.Dispose(); d.Region = new Region(Theme.Round(new Rectangle(0, 0, d.Width, d.Height), 10)); };
    }

    ToolStripMenuItem MI(string text, Action act, string? keys = null)
    {
        var i = new ToolStripMenuItem(text) { Tag = keys, ForeColor = Theme.Text, Padding = new Padding(4, 7, 4, 7) };
        i.Click += (_, _) => act();
        return i;
    }

    void BuildMenu()
    {
        menu.Renderer = new MenuRenderer();
        menu.BackColor = Theme.MenuBg; menu.MinimumSize = new Size(S(300), 0); menu.Padding = new Padding(0, 6, 0, 6);

        var bm = new ToolStripMenuItem("বুকমার্ক") { ForeColor = Theme.Text, Padding = new Padding(4, 7, 4, 7) };
        bm.DropDownOpening += (_, _) =>
        {
            bm.DropDownItems.Clear();
            bm.DropDownItems.Add(MI("এই পেজ বুকমার্ক করুন / সরান", ToggleBookmark, "Ctrl+D"));
            bm.DropDownItems.Add(MI("সব বুকমার্ক দেখুন", () => _ = AddTab(BookmarksUrl), "Ctrl+Shift+O"));
            bm.DropDownItems.Add(MI(Store.Settings.BookmarksBar ? "বুকমার্ক বার লুকান" : "বুকমার্ক বার দেখান", ToggleBookmarksBar, "Ctrl+Shift+B"));
            bm.DropDownItems.Add(MI("Chrome থেকে বুকমার্ক ইমপোর্ট...", () =>
            {
                using var d = new OpenFileDialog { Title = "Chrome থেকে এক্সপোর্ট করা বুকমার্ক (HTML) বাছুন", Filter = "HTML ফাইল (*.html;*.htm)|*.html;*.htm" };
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { var n = Importer.Bookmarks(d.FileName); RefreshBookmarks(); MessageBox.Show(this, $"{n} টি বুকমার্ক ইমপোর্ট হয়েছে।", "ইমপোর্ট", MessageBoxButtons.OK, MessageBoxIcon.Information); }
                catch (Exception ex) { MessageBox.Show(this, "ইমপোর্ট ব্যর্থ: " + ex.Message, "ইমপোর্ট", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }));
            if (Store.Bookmarks.Count > 0) bm.DropDownItems.Add(new ToolStripSeparator());
            foreach (var b in Store.Bookmarks.Take(30))
                bm.DropDownItems.Add(MI(Short(b.Title.Length > 0 ? b.Title : b.Url, 40), () => Navigate(b.Url)));
        };
        bm.DropDownItems.Add(new ToolStripMenuItem("..."));

        var hist = new ToolStripMenuItem("হিস্ট্রি") { ForeColor = Theme.Text, Padding = new Padding(4, 7, 4, 7) };
        hist.DropDownOpening += (_, _) =>
        {
            hist.DropDownItems.Clear();
            hist.DropDownItems.Add(MI("সব হিস্ট্রি দেখুন", () => _ = AddTab(HistoryUrl), "Ctrl+H"));
            hist.DropDownItems.Add(new ToolStripSeparator());
            foreach (var h in Enumerable.Reverse(Store.History).Take(15))
                hist.DropDownItems.Add(MI(Short(h.Title.Length > 0 ? h.Title : h.Url, 40), () => Navigate(h.Url)));
            if (Store.History.Count == 0) hist.DropDownItems.Add(new ToolStripMenuItem("কোনো হিস্ট্রি নেই") { Enabled = false });
            else { hist.DropDownItems.Add(new ToolStripSeparator()); hist.DropDownItems.Add(MI("সব হিস্ট্রি মুছুন", () => { Store.History.Clear(); Store.SaveHistory(); })); }
        };
        hist.DropDownItems.Add(new ToolStripMenuItem("..."));

        var zoom = new ToolStripMenuItem("জুম") { ForeColor = Theme.Text, Padding = new Padding(4, 7, 4, 7) };
        zoom.DropDownItems.Add(MI("বড় করুন", () => Zoom(+0.1), "Ctrl +"));
        zoom.DropDownItems.Add(MI("ছোট করুন", () => Zoom(-0.1), "Ctrl -"));
        zoom.DropDownItems.Add(MI("রিসেট (১০০%)", () => Zoom(0), "Ctrl 0"));

        Round(menu); Round(bm.DropDown); Round(hist.DropDown); Round(zoom.DropDown);
        bm.DropDown.BackColor = hist.DropDown.BackColor = zoom.DropDown.BackColor = Theme.MenuBg;
        menu.Items.AddRange(new ToolStripItem[]
        {
            MI("নতুন ট্যাব", async () => await NewTab(), "Ctrl+T"),
            MI("নতুন উইন্ডো", () => NewWindow(), "Ctrl+N"),
            MI("🕶 নতুন প্রাইভেট উইন্ডো", NewPrivateWindow, "Ctrl+Shift+N"),
            new ToolStripSeparator(),
            bm, hist,
            MI("ডাউনলোড", () => Cur?.View.CoreWebView2?.OpenDefaultDownloadDialog(), "Ctrl+J"),
            new ToolStripSeparator(),
            zoom,
            MI("পেজে খুঁজুন...", ShowFind, "Ctrl+F"),
            MI("প্রিন্ট...", () => Cur?.View.CoreWebView2?.ShowPrintUI(), "Ctrl+P"),
            MI("ডেভেলপার টুলস", () => Cur?.View.CoreWebView2?.OpenDevToolsWindow(), "F12"),
            new ToolStripSeparator(),
            MI(Theme.Dark ? "লাইট মোড চালু করুন" : "ডার্ক মোড চালু করুন", () => BeginInvoke(() =>
            { Store.Settings.Theme = Theme.Dark ? "light" : "dark"; Store.SaveSettings(); ApplyTheme(); })),
            MI("পাসওয়ার্ড ম্যানেজার", async () => await AddTab(PasswordsUrl)),
            MI("এক্সটেনশন স্টোর", async () => await AddTab(StoreUrl)),
            MI("এক্সটেনশন", async () => await AddTab(ExtensionsUrl)),
            MI("সেটিংস", async () => await AddTab(SettingsUrl), "Ctrl+,"),
            MI("Islamic Browser সম্পর্কে", ShowAbout),
            MI("বন্ধ করুন", Close),
        });
    }

    static string Short(string s, int n) => s.Length > n ? s[..n] + "…" : s;

    void ToggleBookmark()
    {
        var core = Cur?.View.CoreWebView2; if (core == null) return;
        var url = core.Source;
        if (url.StartsWith("https://islamic.home")) return;
        var ex = Store.Bookmarks.FirstOrDefault(b => b.Url == url);
        if (ex != null) Store.Bookmarks.Remove(ex);
        else Store.Bookmarks.Insert(0, new Bookmark(core.DocumentTitle, url));
        Store.SaveBookmarks(); RefreshBookmarks();
    }

    void Zoom(double delta)
    {
        if (Cur == null) return;
        Cur.View.ZoomFactor = delta == 0 ? 1.0 : Math.Clamp(Cur.View.ZoomFactor + delta, 0.25, 5.0);
    }

    // components bundled with the WebView2 runtime (PDF viewer, clipboard) — not user extensions
    static readonly HashSet<string> BuiltInExtensions = new() { "dgiklkfkllikcanfonkcabmbdfmgleag", "mhjfbmdgcfjbbpaeojofohoefgiehjai" };

    const string PmScript = @"(()=>{
 if(window.top!==window||location.hostname==='islamic.home')return;
 const wv=window.chrome&&window.chrome.webview;if(!wv)return;
 const send=m=>wv.postMessage(Object.assign({type:'__pm'},m));
 const vis=e=>{const r=e.getBoundingClientRect(),s=getComputedStyle(e);return r.width>0&&r.height>0&&s.visibility!=='hidden'&&s.display!=='none'};
 const pwField=()=>[...document.querySelectorAll('input[type=password]')].find(vis);
 const userField=pw=>{const sc=pw.form||document;let u=null;
  for(const i of sc.querySelectorAll('input:not([type]),input[type=text],input[type=email],input[type=tel]'))
   if(vis(i)&&(pw.compareDocumentPosition(i)&Node.DOCUMENT_POSITION_PRECEDING))u=i;return u};
 const seen=new WeakSet();
 const ask=()=>{const pw=pwField();if(pw&&!seen.has(pw)&&!pw.value){seen.add(pw);send({a:'req'})}};
 const setv=(el,v)=>{Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set.call(el,v);
  el.dispatchEvent(new Event('input',{bubbles:true}));el.dispatchEvent(new Event('change',{bubbles:true}))};
 wv.addEventListener('message',e=>{const d=e.data;if(!d||d.__pm!=='fill')return;const pw=pwField();if(!pw)return;
  const u=userField(pw);if(u&&d.u)setv(u,d.u);setv(pw,d.p)});
 const snap=()=>{const pw=[...document.querySelectorAll('input[type=password]')].find(p=>p.value);if(!pw)return;
  const u=userField(pw);send({a:'sub',u:u?u.value:'',p:pw.value})};
 document.addEventListener('submit',snap,true);
 document.addEventListener('click',e=>{const b=e.target.closest&&e.target.closest('button,input[type=submit],input[type=button],[role=button]');
  if(b&&document.querySelector('input[type=password]'))snap()},true);
 document.addEventListener('keydown',e=>{if(e.key==='Enter'&&e.target&&e.target.type==='password')snap()},true);
 let t;document.addEventListener('DOMContentLoaded',()=>{ask();
  new MutationObserver(()=>{clearTimeout(t);t=setTimeout(ask,400)}).observe(document.documentElement,{childList:true,subtree:true})});
 setTimeout(ask,700);
})();";

    static bool SecureOrigin(Uri u) => u.Scheme == "https" || u.Host == "localhost" || u.Host == "127.0.0.1";

    // credentials traffic from ordinary web pages: the origin always comes from the browser (e.Source), never from the page's payload
    void HandlePm(CoreWebView2 core, Uri src, string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json);
            var r = d.RootElement;
            if (r.GetProperty("type").GetString() != "__pm") return;
            var origin = Vault.OriginOf(src.GetLeftPart(UriPartial.Authority));
            switch (r.GetProperty("a").GetString())
            {
                case "req":
                    if (!Store.Settings.AutoFill || !SecureOrigin(src)) return;
                    if (Vault.Best(origin) is { } c)
                        core.PostWebMessageAsJson(JsonSerializer.Serialize(new Dictionary<string, string> { ["__pm"] = "fill", ["u"] = c.Username, ["p"] = c.Password }));
                    break;
                case "sub":
                    if (Program.Private || !Store.Settings.SavePasswords || Vault.IsNever(origin)) return;
                    var u = r.GetProperty("u").GetString() ?? ""; var p = r.GetProperty("p").GetString() ?? "";
                    if (p.Length == 0) return;
                    var ex = Vault.Find(origin, u);
                    if (ex != null && ex.Password == p) return;
                    pendingSave = (origin, u, p);
                    var host = new Uri(origin).Host;
                    saveLabel.Text = ex != null ? $"{host} এর পাসওয়ার্ড আপডেট করবেন? ({u})" : $"{host} এর জন্য পাসওয়ার্ড সংরক্ষণ করবেন? ({(u.Length > 0 ? u : "ইউজারনেম নেই")})";
                    saveYes.Text = ex != null ? "আপডেট করুন" : "সংরক্ষণ করুন";
                    saveBar.Visible = true; saveBar.PerformLayout(); saveBar.Height = S(46);
                    break;
            }
        }
        catch { }
    }

    void HideSaveBar() { saveBar.Visible = false; pendingSave = null; }

    System.Windows.Forms.Timer? clipTimer;
    void CopySecret(string secret)
    {
        Clipboard.SetText(secret);
        clipTimer?.Stop();
        clipTimer = new System.Windows.Forms.Timer { Interval = 30000 };
        clipTimer.Tick += (_, _) =>
        {
            clipTimer!.Stop();
            try { if (Clipboard.ContainsText() && Clipboard.GetText() == secret) Clipboard.Clear(); } catch { }
        };
        clipTimer.Start();
    }

    static async Task SendStore(CoreWebView2 core, bool done = false, string? error = null)
        => core.PostWebMessageAsJson(JsonSerializer.Serialize(new { store = await ExtStore.ListAsync(core.Profile), hasPin = Pin.Has, storeDone = done, error }));

    static async Task SendExtensions(CoreWebView2 core, string? error = null)
    {
        var list = await core.Profile.GetBrowserExtensionsAsync();
        core.PostWebMessageAsJson(JsonSerializer.Serialize(new
        {
            extensions = list.Where(x => !BuiltInExtensions.Contains(x.Id)).Select(x => new { id = x.Id, name = x.Name, enabled = x.IsEnabled }),
            error
        }));
    }

    // messages from our own pages (home / settings)
    async void HandleMessage(CoreWebView2 core, string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json);
            var r = d.RootElement;
            switch (r.GetProperty("type").GetString())
            {
                case "getSettings": SendSettings(core); break;
                case "suggest":
                {
                    var sq = r.GetProperty("q").GetString() ?? ""; var sid = r.TryGetProperty("id", out var idv) ? idv.GetInt32() : 0;
                    var (ss, se) = Suggest.Local(sq);
                    var rem = await Suggest.Remote(sq, CancellationToken.None);
                    var comb = Suggest.Combine(sq, ss, se, rem).Where(x => x.Kind != 'T').Select(x => new { text = x.Text, url = x.Url, kind = x.Kind.ToString() });
                    core.PostWebMessageAsJson(JsonSerializer.Serialize(new { suggestions = comb, id = sid }));
                    break;
                }
                case "go":
                {
                    var gu = r.GetProperty("url").GetString() ?? "";
                    if (Uri.TryCreate(gu, UriKind.Absolute, out var gx) && (gx.Scheme == "http" || gx.Scheme == "https")) core.Navigate(gu);
                    break;
                }
                case "getBookmarks": core.PostWebMessageAsJson(JsonSerializer.Serialize(new { bookmarks = Store.Bookmarks })); break;
                case "deleteBookmark":
                    var bu = r.GetProperty("url").GetString(); Store.Bookmarks.RemoveAll(b => b.Url == bu); Store.SaveBookmarks(); RefreshBookmarks(); break;
                case "setPin":
                {
                    var np = r.GetProperty("pin").GetString() ?? ""; var op = r.TryGetProperty("old", out var o1) ? o1.GetString() : null;
                    bool ok = Pin.Verify(op) && Pin.Set(np);
                    core.PostWebMessageAsJson(ok ? "{\"pinResult\":\"set\"}" : "{\"pinResult\":\"bad\"}"); SendSettings(core); break;
                }
                case "removePin":
                {
                    bool ok = Pin.Verify(r.GetProperty("pin").GetString());
                    if (ok) Pin.Clear();
                    core.PostWebMessageAsJson(ok ? "{\"pinResult\":\"removed\"}" : "{\"pinResult\":\"bad\"}"); SendSettings(core); break;
                }
                case "getHistory":
                    core.PostWebMessageAsJson(JsonSerializer.Serialize(new { history = Enumerable.Reverse(Store.History).Take(500) })); break;
                case "deleteHistory":
                    var du = r.GetProperty("url").GetString(); Store.History.RemoveAll(h => h.Url == du); Store.SaveHistory(); break;
                case "clearHistory": Store.History.Clear(); Store.SaveHistory(); break;
                case "getExtensions": await SendExtensions(core); break;
                case "getStore": await SendStore(core); break;
                case "installStoreExt":
                {
                    if (!Pin.Verify(r.TryGetProperty("pin", out var sp) ? sp.GetString() : null)) { core.PostWebMessageAsJson("{\"pinResult\":\"bad\"}"); break; }
                    var err = await ExtStore.InstallAsync(core.Profile, r.GetProperty("id").GetString() ?? "");
                    await SendStore(core, true, err); break;
                }
                case "removeStoreExt":
                {
                    if (!Pin.Verify(r.TryGetProperty("pin", out var sp2) ? sp2.GetString() : null)) { core.PostWebMessageAsJson("{\"pinResult\":\"bad\"}"); break; }
                    await ExtStore.RemoveAsync(core.Profile, r.GetProperty("id").GetString() ?? "");
                    await SendStore(core); break;
                }
                case "addExtension":
                {
                    using var dlg = new FolderBrowserDialog { Description = "যে ফোল্ডারে manifest.json আছে সেটি বাছাই করুন", UseDescriptionForTitle = true };
                    if (dlg.ShowDialog(this) != DialogResult.OK) { await SendExtensions(core); break; }
                    if (!File.Exists(Path.Combine(dlg.SelectedPath, "manifest.json")))
                    { await SendExtensions(core, "এই ফোল্ডারে manifest.json নেই। এক্সট্র্যাক্ট করা ফোল্ডারটি বাছাই করুন।"); break; }
                    try { await core.Profile.AddBrowserExtensionAsync(dlg.SelectedPath); await SendExtensions(core); }
                    catch (Exception ex) { await SendExtensions(core, "এক্সটেনশন যোগ করা যায়নি: " + ex.Message); }
                    break;
                }
                case "toggleExtension":
                {
                    var id = r.GetProperty("id").GetString(); var on = r.GetProperty("enabled").GetBoolean();
                    var ext = (await core.Profile.GetBrowserExtensionsAsync()).FirstOrDefault(x => x.Id == id);
                    if (ext != null) await ext.EnableAsync(on);
                    await SendExtensions(core); break;
                }
                case "removeExtension":
                {
                    var id = r.GetProperty("id").GetString();
                    var ext = (await core.Profile.GetBrowserExtensionsAsync()).FirstOrDefault(x => x.Id == id);
                    if (ext != null) await ext.RemoveAsync();
                    await SendExtensions(core); break;
                }
                case "getPasswords":
                    core.PostWebMessageAsJson(JsonSerializer.Serialize(new { passwords = Vault.All().Select(c => new { origin = c.Origin, username = c.Username, updated = c.Updated }) })); break;
                case "revealPassword":
                case "copyPassword":
                {
                    var ro = r.GetProperty("origin").GetString() ?? ""; var ru = r.GetProperty("username").GetString() ?? "";
                    var cr = Vault.Find(ro, ru); if (cr == null) break;
                    var copy = r.GetProperty("type").GetString() == "copyPassword";
                    if (MessageBox.Show(this, copy ? $"{ro} এর পাসওয়ার্ড কপি করবেন?" : $"{ro} এর পাসওয়ার্ড দেখাবেন?", "নিশ্চিত করুন",
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) break;
                    if (copy) { CopySecret(cr.Password); core.PostWebMessageAsJson("{\"copied\":true}"); }
                    else core.PostWebMessageAsJson(JsonSerializer.Serialize(new { reveal = new { origin = ro, username = ru, password = cr.Password } }));
                    break;
                }
                case "deletePassword":
                    Vault.Delete(r.GetProperty("origin").GetString() ?? "", r.GetProperty("username").GetString() ?? ""); break;
                case "addPassword":
                {
                    var ao = Vault.OriginOf(r.GetProperty("origin").GetString() ?? ""); var au = r.GetProperty("username").GetString() ?? "";
                    var ap = r.GetProperty("password").GetString() ?? "";
                    if (ao.Length > 0 && ap.Length > 0) Vault.Upsert(ao, au, ap);
                    break;
                }
                case "importPasswords":
                {
                    using var dlg = new OpenFileDialog { Title = "Chrome থেকে এক্সপোর্ট করা পাসওয়ার্ড CSV ফাইল বাছুন", Filter = "CSV ফাইল (*.csv)|*.csv" };
                    if (dlg.ShowDialog(this) != DialogResult.OK) break;
                    try
                    {
                        var (ok, skip) = Importer.Passwords(dlg.FileName);
                        MessageBox.Show(this, $"{ok} টি পাসওয়ার্ড ইমপোর্ট হয়েছে" + (skip > 0 ? $" ({skip} টি বাদ গেছে)" : "") + ".\n\nনিরাপত্তার জন্য ইমপোর্টের পর CSV ফাইলটি মুছে ফেলুন, কারণ এতে পাসওয়ার্ড সাধারণ টেক্সটে থাকে।",
                            "ইমপোর্ট", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex) { MessageBox.Show(this, "ইমপোর্ট ব্যর্থ: " + ex.Message, "ইমপোর্ট", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                    core.PostWebMessageAsJson(JsonSerializer.Serialize(new { passwords = Vault.All().Select(c => new { origin = c.Origin, username = c.Username, updated = c.Updated }) }));
                    break;
                }
                case "search": core.Navigate(Store.SearchUrl(r.GetProperty("q").GetString() ?? "")); break;
                case "clearData":
                    await core.Profile.ClearBrowsingDataAsync();
                    Store.History.Clear(); Store.SaveHistory();
                    core.PostWebMessageAsJson("{\"done\":\"clear\"}");
                    break;
                case "set":
                    var v = r.GetProperty("value"); var st = Store.Settings;
                    switch (r.GetProperty("key").GetString())
                    {
                        case "SearchEngine": st.SearchEngine = v.GetString() ?? "google"; break;
                        case "Blocker":
                            if (!v.GetBoolean() && Pin.Has && !Pin.Verify(r.TryGetProperty("pin", out var pp) ? pp.GetString() : null))
                            { core.PostWebMessageAsJson("{\"pinResult\":\"bad\"}"); SendSettings(core); return; }
                            st.Blocker = v.GetBoolean(); Blocker.Enabled = st.Blocker; break;
                        case "Theme": st.Theme = v.GetString() ?? "auto"; ApplyTheme(); break;
                        case "SearchSuggest": st.SearchSuggest = v.GetBoolean(); break;
                        case "RestoreTabs": st.RestoreTabs = v.GetBoolean(); break;
                        case "SavePasswords": st.SavePasswords = v.GetBoolean(); break;
                        case "AutoFill": st.AutoFill = v.GetBoolean(); break;
                        case "Azan": st.Azan = v.GetBoolean(); break;
                        case "PrivatePin":
                            if (!v.GetBoolean() && Pin.Has && !Pin.Verify(r.TryGetProperty("pin", out var pp2) ? pp2.GetString() : null))
                            { core.PostWebMessageAsJson("{\"pinResult\":\"bad\"}"); SendSettings(core); return; }
                            st.PrivatePin = v.GetBoolean(); break;
                        case "Chip": st.Chip = v.GetBoolean(); LayoutToolbar(); break;
                        case "Method": st.Method = v.GetInt32(); _ = RefreshPrayers(); break;
                        case "City":
                            if (v.ValueKind == JsonValueKind.Object)
                            { st.CityName = v.GetProperty("name").GetString() ?? ""; st.CityLat = v.GetProperty("lat").GetDouble(); st.CityLon = v.GetProperty("lon").GetDouble(); }
                            else { st.CityName = ""; st.CityLat = st.CityLon = 0; }
                            _ = RefreshPrayers(); break;
                    }
                    Store.SaveSettings();
                    break;
            }
        }
        catch { }
    }

    // ---------- tabs ----------
    void Select(int i)
    {
        if (i < 0 || i >= tabs.Count) return;
        strip.Selected = i;
        HideSuggest();
        for (int k = 0; k < tabs.Count; k++) tabs[k].View.Visible = k == i;
        strip.Invalidate();
        var cur = tabs[i];
        if (cur.PendingUrl != null && cur.View.CoreWebView2 != null) { var u = cur.PendingUrl; cur.PendingUrl = null; cur.View.CoreWebView2.Navigate(u); }
        UpdateChrome();
        SaveSession();
    }

    void UpdateChrome()
    {
        var t = Cur; if (t == null) return;
        var src = t.View.Source?.ToString() ?? "";
        bool isHome = src.StartsWith("https://islamic.home") || src == "" || src == "about:blank";
        SetAddressText(isHome ? "" : src);
        address.Secure = isHome || src.StartsWith("https://");
        address.Invalidate();
        var core = t.View.CoreWebView2;
        back.Enabled = core?.CanGoBack ?? false;
        fwd.Enabled = core?.CanGoForward ?? false;
        bool bm = Store.Bookmarks.Any(b => b.Url == src);
        starBtn.Text = bm ? "\uE735" : "\uE734";
        starBtn.ForeColor = bm ? Theme.Gold : Theme.Text;
        reload.Text = t.Loading ? "\uE711" : "\uE72C";
        progress.Busy = t.Loading;
        var title = t.Item.Title;
        if (!Text.StartsWith("Islamic Browser")) return;
    }

    void SetAddressText(string t)
    {
        progText = true;
        try { address.Input.Text = t; address.Input.SelectionStart = t.Length; } finally { progText = false; }
    }

    void HideSuggest() { sugCts?.Cancel(); popup.Visible = false; }

    void ShowSuggest(List<Sugg> items)
    {
        if (items.Count == 0 || !address.Input.Focused) { popup.Visible = false; return; }
        popup.SetItems(items);
        var loc = PointToClient(address.PointToScreen(new Point(0, address.Height + S(4))));
        popup.SetBounds(loc.X, loc.Y, address.Width, items.Count * popup.RowHeight + S(14));
        popup.Visible = true; popup.BringToFront();
    }

    async Task UpdateSuggestions()
    {
        sugCts?.Cancel();
        var q = typedText.Trim();
        if (q.Length == 0) { popup.Visible = false; return; }
        var cts = sugCts = new CancellationTokenSource(); var ct = cts.Token;
        var (sites, searches) = Suggest.Local(q);
        ShowSuggest(Suggest.Combine(q, sites, searches, new List<string>()));
        try
        {
            await Task.Delay(150, ct);
            var remote = await Suggest.Remote(q, ct);
            if (ct.IsCancellationRequested || remote.Count == 0) return;
            ShowSuggest(Suggest.Combine(q, sites, searches, remote));
        }
        catch (OperationCanceledException) { }
    }

    /// New empty tab the user asked for (Ctrl+T, "+", menu): the cursor goes straight into the address bar.
    async Task NewTab(int? insertAt = null)
    {
        var before = tabs.Count;
        var t = AddTab(HomeUrl, insertAt: insertAt);
        if (tabs.Count > before) { var tab = tabs[Math.Clamp(insertAt ?? before, 0, tabs.Count - 1)]; tab.FocusAddress = true; }
        FocusAddressBar();
        await t;
        if (tabs.Any(x => x.FocusAddress)) FocusAddressBar();
    }
    void FocusAddressBar() { address.Input.Focus(); address.Input.SelectAll(); }

    async Task AddTab(string url, string? title = null, bool lazy = false, int? insertAt = null, bool background = false)
    {
        if (env == null) return;
        var tab = new BTab();
        if (title != null) tab.Item.Title = title;
        tab.View = new WebView2 { Dock = DockStyle.Fill, Visible = false, DefaultBackgroundColor = Theme.Surface };   // no white flash while the page loads
        content.Controls.Add(tab.View);
        int at = Math.Clamp(insertAt ?? tabs.Count, 0, tabs.Count);
        tabs.Insert(at, tab); strip.Items.Insert(at, tab.Item);
        if (!restoring) strip.Grow(tab.Item);
        if (!background) Select(at);
        await tab.View.EnsureCoreWebView2Async(env);
        var core = tab.View.CoreWebView2;
        var mode = Store.Settings.Theme;
        core.Profile.PreferredColorScheme = mode == "dark" ? CoreWebView2PreferredColorScheme.Dark : mode == "light" ? CoreWebView2PreferredColorScheme.Light : CoreWebView2PreferredColorScheme.Auto;
        var ctl = typeof(WebView2).GetField("_coreWebView2Controller", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(tab.View) as CoreWebView2Controller;
        if (ctl != null) ctl.AcceleratorKeyPressed += (_, e) =>
        {
            if (e.KeyEventKind != CoreWebView2KeyEventKind.KeyDown && e.KeyEventKind != CoreWebView2KeyEventKind.SystemKeyDown) return;
            var m = ModifierKeys;
            if (Shortcut((Keys)e.VirtualKey, (m & Keys.Control) != 0, (m & Keys.Shift) != 0, (m & Keys.Alt) != 0)) e.Handled = true;
        };

        core.SetVirtualHostNameToFolderMapping("islamic.home", AppContext.BaseDirectory, CoreWebView2HostResourceAccessKind.Allow);
        await core.AddScriptToExecuteOnDocumentCreatedAsync(PmScript);
        HookBlocker(core);
        core.NavigationStarting += (_, _) => { tab.Loading = true; if (Cur == tab) UpdateChrome(); };
        core.NavigationCompleted += (_, e) =>
        {
            tab.Loading = false; if (Cur == tab) UpdateChrome();
            if (tab.FocusAddress) { tab.FocusAddress = false; if (Cur == tab) FocusAddressBar(); }
            SaveSession();
            var src = core.Source;
            if (!Program.Private && e.IsSuccess && src.StartsWith("http") && !src.StartsWith("https://islamic.home")
                && !(Store.History.Count > 0 && Store.History[^1].Url == src))
            { Store.History.Add(new HistoryItem(core.DocumentTitle, src, DateTime.Now)); Store.SaveHistory(); }
        };
        core.WebMessageReceived += (_, e) =>
        {
            if (!Uri.TryCreate(e.Source, UriKind.Absolute, out var su)) return;
            if (su.Host == "islamic.home") HandleMessage(core, e.WebMessageAsJson);
            else HandlePm(core, su, e.WebMessageAsJson);
        };
        core.HistoryChanged += (_, _) => { if (Cur == tab) UpdateChrome(); };
        core.SourceChanged += (_, _) => { if (Cur == tab) UpdateChrome(); };
        core.DocumentTitleChanged += (_, _) =>
        {
            tab.Item.Title = string.IsNullOrWhiteSpace(core.DocumentTitle) ? "নতুন ট্যাব" : core.DocumentTitle;
            strip.Invalidate();
        };
        core.FaviconChanged += async (_, _) =>
        {
            try
            {
                using var s = await core.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png);
                tab.Item.Icon = s == null ? null : new Bitmap(s);
            }
            catch { tab.Item.Icon = null; }
            strip.Invalidate();
        };
        core.NewWindowRequested += async (_, e) =>
        {
            if (e.IsUserInitiated && (e.WindowFeatures.HasSize || e.WindowFeatures.HasPosition)) { OpenPopup(e); return; }
            e.Handled = true;
            // links opened from a page: new tab goes right next to this one, and you stay where you are
            int from = tabs.IndexOf(tab); if (from < 0) { await AddTab(e.Uri); return; }
            int after = from;
            if (bgOpener == tab && bgLast != null && tabs.IndexOf(bgLast) > from) after = tabs.IndexOf(bgLast);
            var before = tabs.ToHashSet();
            await AddTab(e.Uri, insertAt: after + 1, background: true);
            bgOpener = tab; bgLast = tabs.FirstOrDefault(x => !before.Contains(x));
        };
        if (lazy) { tab.PendingUrl = url; strip.Invalidate(); }
        else core.Navigate(url);
        SaveSession();
    }

    BTab? bgOpener, bgLast;

    /// Blocker / safe-search / ad-filter hooks; used by every tab and by popup windows.
    static void HookBlocker(CoreWebView2 core)
    {
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, e) =>
        {
            if (!Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var u)) return;
            var host = u.Host;
            if (host == "islamic.home") return;
            bool doc = e.ResourceContext == CoreWebView2WebResourceContext.Document;
            if (Blocker.IsHaram(host))
            {
                var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(doc ? Blocker.BlockedPage : ""));
                e.Response = core.Environment.CreateWebResourceResponse(stream, 403, "Blocked", "Content-Type: text/html; charset=utf-8");
            }
            else if (doc && Blocker.IsBadSearch(u))
            {
                var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Blocker.BlockedSearchPage));
                e.Response = core.Environment.CreateWebResourceResponse(stream, 403, "Blocked", "Content-Type: text/html; charset=utf-8");
            }
            else if (doc && Blocker.SafeSearchUrl(u) is { } safe)
                e.Response = core.Environment.CreateWebResourceResponse(new MemoryStream(), 302, "Found", "Location: " + safe + "\r\nCache-Control: no-store");
            else if (Blocker.NeedsYouTubeRestrict(host)) e.Request.Headers.SetHeader("YouTube-Restrict", "Strict");
            else if (Blocker.IsAd(host))
                e.Response = core.Environment.CreateWebResourceResponse(new MemoryStream(), 204, "No Content", "");
        };
    }

    /// window.open(...) with size/position (calls, sign-in, payment) needs a real popup that keeps window.opener.
    void OpenPopup(CoreWebView2NewWindowRequestedEventArgs e)
    {
        var deferral = e.GetDeferral();
        var f = new Form { Text = "Islamic Browser", StartPosition = FormStartPosition.CenterParent, Icon = Icon, BackColor = Theme.Surface,
            ClientSize = new Size(Math.Clamp((int)e.WindowFeatures.Width, 360, 1600), Math.Clamp((int)e.WindowFeatures.Height, 300, 1200)) };
        if (e.WindowFeatures.Width == 0 || e.WindowFeatures.Height == 0) f.ClientSize = new Size(900, 650);
        var wv = new WebView2 { Dock = DockStyle.Fill };
        f.Controls.Add(wv);
        f.FormClosed += (_, _) => wv.Dispose();
        f.Load += async (_, _) =>
        {
            try
            {
                await wv.EnsureCoreWebView2Async(env);
                var c = wv.CoreWebView2;
                c.SetVirtualHostNameToFolderMapping("islamic.home", AppContext.BaseDirectory, CoreWebView2HostResourceAccessKind.Allow);
                HookBlocker(c);
                c.DocumentTitleChanged += (_, _) => f.Text = string.IsNullOrWhiteSpace(c.DocumentTitle) ? "Islamic Browser" : c.DocumentTitle;
                c.WindowCloseRequested += (_, _) => f.Close();
                c.NewWindowRequested += (_, e2) => { e2.Handled = true; _ = AddTab(e2.Uri); };
                e.NewWindow = c;
            }
            catch { }
            finally { deferral.Complete(); }
        };
        f.Show(this);
    }


    void CloseTab(int i)
    {
        if (i < 0 || i >= tabs.Count) return;
        var t = tabs[i];
        var closedUrl = t.PendingUrl ?? t.View.CoreWebView2?.Source;
        if (!string.IsNullOrEmpty(closedUrl) && !closedUrl.StartsWith("https://islamic.home")) { closedTabs.Push(closedUrl); }
        tabs.RemoveAt(i); strip.Items.RemoveAt(i);
        content.Controls.Remove(t.View); t.View.Dispose();
        if (tabs.Count == 0) { SaveSession(); Close(); return; }
        Select(Math.Min(i, tabs.Count - 1));
    }

    void Navigate(string input)
    {
        input = input.Trim();
        if (input.Length == 0 || Cur?.View.CoreWebView2 == null) return;
        string url;
        if (Uri.TryCreate(input, UriKind.Absolute, out var u) && (u.Scheme == "http" || u.Scheme == "https")) url = input;
        else if (!input.Contains(' ') && input.Contains('.') && !System.Text.RegularExpressions.Regex.IsMatch(input, @"^[A-Za-z]+:(?!\d)")) url = "https://" + input;   // "site:https://…" etc. is a search, not a host
        else url = Store.SearchUrl(input);
        Cur.View.CoreWebView2.Navigate(url);
    }

    // ---------- tab context menu ----------
    void NewPrivateWindow()
    {
        if (Pin.Has && Store.Settings.PrivatePin && !AskPin("প্রাইভেট উইন্ডো খুলতে আপনার PIN লিখুন")) return;
        try { Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--private") { UseShellExecute = false }); }
        catch { }
    }

    bool AskPin(string text)
    {
        using var f = new Form { Text = "PIN দিন", StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
            ClientSize = new Size(360, 150), BackColor = Theme.Surface, ForeColor = Theme.Text, Font = new Font("Segoe UI", 10f) };
        var l = new Label { Text = text, AutoSize = false, Size = new Size(320, 40), Location = new Point(20, 14) };
        var tb = new TextBox { UseSystemPasswordChar = true, Size = new Size(320, 28), Location = new Point(20, 56), BackColor = Theme.Field, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
        var ok = new Button { Text = "ঠিক আছে", Size = new Size(100, 32), Location = new Point(240, 100), FlatStyle = FlatStyle.Flat, BackColor = Theme.Accent, ForeColor = Color.White, DialogResult = DialogResult.OK };
        var no = new Button { Text = "বাতিল", Size = new Size(90, 32), Location = new Point(140, 100), FlatStyle = FlatStyle.Flat, BackColor = Theme.Field, ForeColor = Theme.Text, DialogResult = DialogResult.Cancel };
        ok.FlatAppearance.BorderSize = 0; no.FlatAppearance.BorderSize = 0;
        f.AcceptButton = ok; f.CancelButton = no; f.Controls.AddRange(new Control[] { l, tb, ok, no });
        if (f.ShowDialog(this) != DialogResult.OK) return false;
        if (Pin.Verify(tb.Text)) return true;
        MessageBox.Show(this, "PIN ভুল হয়েছে", "PIN", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return false;
    }

    static void NewWindow(string? url = null)
    {
        try { Process.Start(new ProcessStartInfo(Application.ExecutablePath, url == null ? "--new-window" : $"--new-window \"{url}\"") { UseShellExecute = false }); }
        catch { }
    }

    static string TabUrl(BTab t) => t.PendingUrl ?? t.View.CoreWebView2?.Source ?? "";

    void MoveTab(int from, int to)
    {
        if (from == to || from < 0 || to < 0 || from >= tabs.Count || to >= tabs.Count) return;
        var cur = Cur; var t = tabs[from];
        tabs.RemoveAt(from); strip.Items.RemoveAt(from);
        tabs.Insert(to, t); strip.Items.Insert(to, t.Item);
        strip.Selected = cur == null ? to : tabs.IndexOf(cur);
        strip.Invalidate(); SaveSession();
    }

    void TogglePin(int i)
    {
        var t = tabs[i];
        t.Item.Pinned = !t.Item.Pinned;
        int pinnedOthers = tabs.Count(x => x.Item.Pinned && x != t);
        MoveTab(i, pinnedOthers);
        strip.Invalidate();
    }

    void ToggleMute(int i)
    {
        var t = tabs[i]; var c = t.View.CoreWebView2; if (c == null) return;
        c.IsMuted = !c.IsMuted; t.Item.Muted = c.IsMuted; strip.Invalidate();
    }

    void CloseOthers(int i, bool onlyRight)
    {
        var keep = tabs[i];
        for (int j = tabs.Count - 1; j >= 0; j--)
        {
            if (tabs[j] == keep || tabs[j].Item.Pinned) continue;
            if (onlyRight && j < tabs.IndexOf(keep)) continue;
            CloseTab(j);
        }
        Select(tabs.IndexOf(keep));
    }

    void SendSettings(CoreWebView2 core)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(Store.Settings))!.AsObject();
        node["HasPin"] = Pin.Has; node["ListSize"] = Blocker.ListSize;
        core.PostWebMessageAsJson(node.ToJsonString());
    }
    ContextMenuStrip NewPopupMenu() => new() { Font = new Font("Segoe UI", 10f), ShowImageMargin = false, Renderer = new MenuRenderer(), BackColor = Theme.MenuBg, MinimumSize = new Size(S(240), 0), Padding = new Padding(0, 6, 0, 6) };
    void RefreshBookmarks() { bmBar.Visible = Store.Settings.BookmarksBar; bmBar.Invalidate(); UpdateChrome(); }
    void ShowBookmarkMenu(Bookmark b, Point loc)
    {
        var m = NewPopupMenu();
        m.Items.Add(MI("নতুন ট্যাবে খুলুন", () => _ = AddTab(b.Url)));
        m.Items.Add(MI("URL কপি করুন", () => { try { Clipboard.SetText(b.Url); } catch { } }));
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(MI("বুকমার্ক মুছুন", () => { Store.Bookmarks.Remove(b); Store.SaveBookmarks(); RefreshBookmarks(); }));
        m.Items.Add(MI("সব বুকমার্ক ম্যানেজ করুন", () => _ = AddTab(BookmarksUrl)));
        Round(m); m.Show(bmBar, loc);
    }
    void ToggleBookmarksBar() { Store.Settings.BookmarksBar = !Store.Settings.BookmarksBar; Store.SaveSettings(); RefreshBookmarks(); }

    void ShowTabMenu(int i, Point loc)
    {
        if (i < 0 || i >= tabs.Count) return;
        var t = tabs[i]; var url = TabUrl(t);
        var m = new ContextMenuStrip { Font = new Font("Segoe UI", 10f), ShowImageMargin = false, Renderer = new MenuRenderer(), BackColor = Theme.MenuBg, MinimumSize = new Size(S(290), 0), Padding = new Padding(0, 6, 0, 6) };
        ToolStripMenuItem Add(string text, Action act, string? keys = null, bool enabled = true)
        { var it = MI(text, act, keys); it.Enabled = enabled; m.Items.Add(it); return it; }
        bool othersExist = tabs.Where((x, k) => k != i && !x.Item.Pinned).Any();
        bool rightExist = tabs.Where((x, k) => k > i && !x.Item.Pinned).Any();
        Add("ডানদিকে নতুন ট্যাব", () => _ = NewTab(i + 1));
        Add("ট্যাবটি নতুন উইন্ডোতে সরান", () => { NewWindow(url.StartsWith("https://islamic.home") ? null : url); CloseTab(tabs.IndexOf(t)); }, null, tabs.Count > 1);
        m.Items.Add(new ToolStripSeparator());
        Add("রিলোড", () => { Select(tabs.IndexOf(t)); t.View.Reload(); }, "Ctrl+R");
        Add("ডুপ্লিকেট", () => _ = AddTab(url.Length > 0 ? url : HomeUrl, t.Item.Title, false, i + 1), null, url.Length > 0);
        Add(t.Item.Pinned ? "আনপিন করুন" : "পিন করুন", () => TogglePin(tabs.IndexOf(t)));
        Add(t.Item.Muted ? "ট্যাবের সাউন্ড চালু করুন" : "ট্যাব মিউট করুন", () => ToggleMute(tabs.IndexOf(t)), null, t.View.CoreWebView2 != null);
        m.Items.Add(new ToolStripSeparator());
        Add("বন্ধ করুন", () => CloseTab(tabs.IndexOf(t)), "Ctrl+W");
        Add("অন্য ট্যাব বন্ধ করুন", () => CloseOthers(tabs.IndexOf(t), false), null, othersExist);
        Add("ডানদিকের ট্যাব বন্ধ করুন", () => CloseOthers(tabs.IndexOf(t), true), null, rightExist);
        Round(m);
        m.Show(strip, loc);
    }

    // ---------- session restore ----------
    readonly Stack<string> closedTabs = new();
    bool restoring;

    void SaveSession()
    {
        if (restoring || Program.Secondary) return;
        var list = new List<SavedTab>();
        int sel = 0;
        for (int i = 0; i < tabs.Count; i++)
        {
            var t = tabs[i];
            var url = t.PendingUrl ?? t.View.CoreWebView2?.Source;
            if (string.IsNullOrEmpty(url) || url.StartsWith("about:") || url.StartsWith("data:")) continue;
            if (i == strip.Selected) sel = list.Count;
            list.Add(new SavedTab(url, t.Item.Title, t.Item.Pinned));
        }
        Store.SaveSession(new Session { Tabs = list, Selected = sel });
    }

    async Task RestoreOrHome()
    {
        if (Program.Secondary) { await AddTab(Program.StartUrl ?? (Program.Private ? HomeUrl + "?private=1" : HomeUrl)); return; }
        var ses = Store.Settings.RestoreTabs ? Store.LoadSession() : new Session();
        var real = ses.Tabs.Where(t => !t.Url.StartsWith("https://islamic.home/home.html")).ToList();
        if (ses.Tabs.Count == 0 || real.Count == 0) { await AddTab(HomeUrl); return; }
        restoring = true;
        try
        {
            for (int i = 0; i < ses.Tabs.Count; i++)
            {
                await AddTab(ses.Tabs[i].Url, ses.Tabs[i].Title, lazy: true);
                tabs[^1].Item.Pinned = ses.Tabs[i].Pinned;
            }
        }
        finally { restoring = false; }
        Select(Math.Clamp(ses.Selected, 0, tabs.Count - 1));
    }

    // ---------- updates ----------
    void ShowAbout()
    {
        using var f = new Form { Text = "সম্পর্কে", StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
            ClientSize = new Size(380, 210), BackColor = Theme.Surface, ForeColor = Theme.Text, Font = new Font("Segoe UI", 10f) };
        var title = new Label { Text = "🕌 Islamic Browser", Font = new Font("Segoe UI", 15f, FontStyle.Bold), AutoSize = true, Location = new Point(20, 16) };
        var ver = new Label { Text = $"ভার্সন {Application.ProductVersion.Split('+')[0]}\nহালকা ও নিরাপদ ইসলামিক ব্রাউজার।", AutoSize = true, Location = new Point(22, 56) };
        var status = new Label { Text = Updater.Ready ? $"✓ নতুন ভার্সন {Updater.ReadyVersion} প্রস্তুত" : "", AutoSize = false, Size = new Size(340, 24), Location = new Point(22, 106), ForeColor = Theme.Accent };
        var btn = new Button { Text = Updater.Ready ? "রিস্টার্ট করে আপডেট করুন" : "আপডেট খুঁজুন", Size = new Size(200, 34), Location = new Point(20, 150), FlatStyle = FlatStyle.Flat, BackColor = Theme.Accent, ForeColor = Color.White, Cursor = Cursors.Hand };
        btn.FlatAppearance.BorderSize = 0;
        var close = new Button { Text = "বন্ধ", Size = new Size(90, 34), Location = new Point(270, 150), FlatStyle = FlatStyle.Flat, BackColor = Theme.Field, ForeColor = Theme.Text, DialogResult = DialogResult.Cancel };
        close.FlatAppearance.BorderSize = 0;
        btn.Click += async (_, _) =>
        {
            if (Updater.Ready) { Updater.ApplyAndRestart(); return; }
            btn.Enabled = false; status.ForeColor = Theme.Text; status.Text = "খোঁজা হচ্ছে...";
            var (st, v) = await Updater.CheckForAboutAsync();
            btn.Enabled = true;
            switch (st)
            {
                case "ready": status.ForeColor = Theme.Accent; status.Text = $"✓ নতুন ভার্সন {v} ডাউনলোড হয়েছে"; btn.Text = "রিস্টার্ট করে আপডেট করুন"; updateFound = true; break;
                case "latest": status.ForeColor = Theme.Text; status.Text = "✓ আপনি সর্বশেষ ভার্সন ব্যবহার করছেন"; break;
                case "dev": status.ForeColor = Theme.Text; status.Text = "ইনস্টল করা ভার্সনে আপডেট কাজ করে"; break;
                default: status.ForeColor = Color.IndianRed; status.Text = "খোঁজা যায়নি — ইন্টারনেট দেখুন"; break;
            }
        };
        f.CancelButton = close;
        f.Controls.AddRange(new Control[] { title, ver, status, btn, close });
        f.ShowDialog(this);
    }

    System.Windows.Forms.Timer? updTimer;
    bool updateFound;
    async Task CheckUpdate()
    {
        if (updTimer == null)    // keep checking while the browser stays open (every hour)
        {
            updTimer = new System.Windows.Forms.Timer { Interval = 60 * 60 * 1000 };
            updTimer.Tick += (_, _) => { if (!updateFound) _ = CheckUpdate(); };
            updTimer.Start();
        }
        var v = await Updater.CheckAsync();
        if (v == null) return;
        updateFound = true;
        updateChip.Text = $"⬆ আপডেট {v} — রিস্টার্ট";
        updateChip.Visible = true;
        updateChip.Click += (_, _) => Updater.ApplyAndRestart();
        LayoutToolbar();
        tray.ShowBalloonTip(8000, "Islamic Browser আপডেট", $"ভার্সন {v} ডাউনলোড হয়েছে।", ToolTipIcon.Info);
    }

    // ---------- prayer ----------
    async Task RefreshPrayers()
    {
        try { prayers = await PrayerService.LoadAsync(Store.Settings.Method, Store.Settings.CityName, Store.Settings.CityLat, Store.Settings.CityLon); Tick(); LayoutToolbar(); }
        catch { prayers = null; prayerChip.Visible = false; }
    }

    void Tick()
    {
        if (prayers == null) return;
        var now = DateTime.Now;
        if (now.Hour == 0 && now.Minute < 1) _ = RefreshPrayers();
        string? next = null; TimeSpan nextT = default;
        foreach (var n in PrayerService.Names)
        {
            var t = prayers.Times[n];
            if (t > now.TimeOfDay) { next = n; nextT = t; break; }
            var key = now.ToString("yyyyMMdd") + n;
            if (Store.Settings.Azan && now.TimeOfDay - t < TimeSpan.FromMinutes(1) && lastAlert != key)
            {
                lastAlert = key;
                SystemSounds.Asterisk.Play();
                tray.ShowBalloonTip(10000, "আযানের সময় হয়েছে", $"{PrayerService.Bn[n]} নামাজের ওয়াক্ত ({prayers.City})", ToolTipIcon.Info);
            }
        }
        if (next == null) { next = "Fajr"; nextT = prayers.Times["Fajr"] + TimeSpan.FromDays(1); }
        var left = nextT - now.TimeOfDay;
        prayerChip.Text = $"{PrayerService.Bn[next]} {DateTime.Today.Add(nextT):h:mm tt} · {(int)left.TotalHours}ঘ {left.Minutes}মি বাকি";
        prayerChip.Fill = Theme.Field; prayerChip.Fore = Theme.Accent;
        LayoutToolbar();
    }
}

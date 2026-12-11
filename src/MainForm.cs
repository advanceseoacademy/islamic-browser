using System.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace IslamicBrowser;

class BTab
{
    public TabItem Item = new();
    public WebView2 View = null!;
    public bool Loading;
}

class MainForm : Form
{
    const string HomeUrl = "https://islamic.home/home.html";
    readonly List<BTab> tabs = new();
    readonly TabStrip strip = new() { Dock = DockStyle.Top };
    readonly Panel toolbar = new() { Dock = DockStyle.Top, BackColor = Theme.Surface };
    readonly ProgressLine progress = new() { Dock = DockStyle.Top };
    readonly Panel content = new() { Dock = DockStyle.Fill, BackColor = Color.White };
    readonly IconButton back = new("\uE72B"), fwd = new("\uE72A"), reload = new("\uE72C"), home = new("\uE80F"), menuBtn = new("\uE712");
    readonly AddressBox address = new();
    readonly Chip prayerChip = new() { Visible = false, Cursor = Cursors.Hand };
    readonly Chip updateChip = new() { Visible = false, Fill = Theme.Gold, Fore = Theme.Green, Cursor = Cursors.Hand };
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
        Text = "Islamic Browser v" + (System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "");
        Size = new Size(1280, 820);
        MinimumSize = new Size(640, 420);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Green;
        Icon = AppIcon;
        KeyPreview = true;

        strip.Height = S(40);
        toolbar.Height = S(48);
        Controls.Add(content); Controls.Add(progress); Controls.Add(toolbar); Controls.Add(strip);
        foreach (Control c in new Control[] { back, fwd, reload, home, address, prayerChip, updateChip, menuBtn }) toolbar.Controls.Add(c);
        toolbar.Resize += (_, _) => LayoutToolbar();
        LayoutToolbar();
        back.Enabled = fwd.Enabled = false;

        back.Click += (_, _) => Cur?.View.GoBack();
        fwd.Click += (_, _) => Cur?.View.GoForward();
        reload.Click += (_, _) => { if (Cur is { Loading: true }) Cur.View.CoreWebView2.Stop(); else Cur?.View.Reload(); };
        home.Click += (_, _) => Navigate(HomeUrl);
        address.Input.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Navigate(address.Input.Text); Cur?.View.Focus(); } };

        strip.NewTabRequested += async () => await AddTab(HomeUrl);
        strip.SelectedChanged += Select;
        strip.CloseRequested += CloseTab;

        BuildMenu();
        menuBtn.Click += (_, _) => menu.Show(menuBtn, new Point(menuBtn.Width - menu.Width, menuBtn.Height + S(4)), ToolStripDropDownDirection.BelowLeft);

        KeyDown += async (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.T) await AddTab(HomeUrl);
            else if (e.Control && e.KeyCode == Keys.W) CloseTab(strip.Selected);
            else if (e.Control && e.KeyCode == Keys.L) { address.Input.Focus(); }
            else if (e.Control && e.KeyCode == Keys.Tab && tabs.Count > 1)
                Select((strip.Selected + (e.Shift ? tabs.Count - 1 : 1)) % tabs.Count);
            else if (e.KeyCode == Keys.F5 || (e.Control && e.KeyCode == Keys.R)) Cur?.View.Reload();
            else if (e.Alt && e.KeyCode == Keys.Left) Cur?.View.GoBack();
            else if (e.Alt && e.KeyCode == Keys.Right) Cur?.View.GoForward();
        };
        FormClosed += (_, _) => { tray.Dispose(); Updater.ApplyOnExit(); };

        Load += async (_, _) =>
        {
            var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IslamicBrowser", "WebView2");
            env = await CoreWebView2Environment.CreateAsync(null, data);
            await AddTab(HomeUrl);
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
        int right = menuBtn.Left - S(6);
        if (updateChip.Visible) { updateChip.Fit(); updateChip.Location = new Point(right - updateChip.Width, S(9)); right = updateChip.Left - S(6); }
        bool showPrayer = prayers != null && toolbar.Width > S(900);
        prayerChip.Visible = showPrayer;
        if (showPrayer) { prayerChip.Fit(); prayerChip.Location = new Point(right - prayerChip.Width, S(9)); right = prayerChip.Left - S(8); }
        address.SetBounds(x + S(6), S(7), Math.Max(S(120), right - x - S(6)), S(34));
    }

    void BuildMenu()
    {
        ToolStripMenuItem Item(string t, EventHandler h) { var i = new ToolStripMenuItem(t); i.Click += h; return i; }
        menu.Items.Add(Item("নতুন ট্যাব\tCtrl+T", async (_, _) => await AddTab(HomeUrl)));
        menu.Items.Add(Item("হোম পেজ", (_, _) => Navigate(HomeUrl)));
        var blk = new ToolStripMenuItem("হারাম কনটেন্ট ব্লকার") { Checked = true, CheckOnClick = true };
        blk.CheckedChanged += (_, _) => Blocker.Enabled = blk.Checked;
        menu.Items.Add(blk);
        menu.Items.Add(Item("নামাজের সময় রিফ্রেশ", async (_, _) => await RefreshPrayers()));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Item("ডেভেলপার টুলস", (_, _) => Cur?.View.CoreWebView2?.OpenDevToolsWindow()));
        menu.Items.Add(Item("বন্ধ করুন", (_, _) => Close()));
    }

    // ---------- tabs ----------
    void Select(int i)
    {
        if (i < 0 || i >= tabs.Count) return;
        strip.Selected = i;
        for (int k = 0; k < tabs.Count; k++) tabs[k].View.Visible = k == i;
        strip.Invalidate();
        UpdateChrome();
    }

    void UpdateChrome()
    {
        var t = Cur; if (t == null) return;
        var src = t.View.Source?.ToString() ?? "";
        bool isHome = src.StartsWith("https://islamic.home") || src == "";
        address.Input.Text = isHome ? "" : src;
        address.Secure = isHome || src.StartsWith("https://");
        address.Invalidate();
        var core = t.View.CoreWebView2;
        back.Enabled = core?.CanGoBack ?? false;
        fwd.Enabled = core?.CanGoForward ?? false;
        reload.Text = t.Loading ? "\uE711" : "\uE72C";
        progress.Busy = t.Loading;
        var title = t.Item.Title;
        if (!Text.StartsWith("Islamic Browser")) return;
    }

    async Task AddTab(string url)
    {
        if (env == null) return;
        var tab = new BTab();
        tab.View = new WebView2 { Dock = DockStyle.Fill, Visible = false };
        content.Controls.Add(tab.View);
        tabs.Add(tab); strip.Items.Add(tab.Item);
        Select(tabs.Count - 1);
        await tab.View.EnsureCoreWebView2Async(env);
        var core = tab.View.CoreWebView2;

        core.SetVirtualHostNameToFolderMapping("islamic.home", AppContext.BaseDirectory, CoreWebView2HostResourceAccessKind.Allow);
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
            else if (Blocker.IsAd(host))
                e.Response = core.Environment.CreateWebResourceResponse(new MemoryStream(), 204, "No Content", "");
        };
        core.NavigationStarting += (_, _) => { tab.Loading = true; if (Cur == tab) UpdateChrome(); };
        core.NavigationCompleted += (_, _) => { tab.Loading = false; if (Cur == tab) UpdateChrome(); };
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
        core.NewWindowRequested += async (_, e) => { e.Handled = true; await AddTab(e.Uri); };
        core.Navigate(url);
    }

    void CloseTab(int i)
    {
        if (i < 0 || i >= tabs.Count) return;
        var t = tabs[i];
        tabs.RemoveAt(i); strip.Items.RemoveAt(i);
        content.Controls.Remove(t.View); t.View.Dispose();
        if (tabs.Count == 0) { Close(); return; }
        Select(Math.Min(i, tabs.Count - 1));
    }

    void Navigate(string input)
    {
        input = input.Trim();
        if (input.Length == 0 || Cur?.View.CoreWebView2 == null) return;
        string url;
        if (Uri.TryCreate(input, UriKind.Absolute, out var u) && (u.Scheme == "http" || u.Scheme == "https")) url = input;
        else if (!input.Contains(' ') && input.Contains('.')) url = "https://" + input;
        else url = "https://duckduckgo.com/?q=" + Uri.EscapeDataString(input);
        Cur.View.CoreWebView2.Navigate(url);
    }

    // ---------- updates ----------
    async Task CheckUpdate()
    {
        var v = await Updater.CheckAsync();
        if (v == null) return;
        updateChip.Text = $"⬆ আপডেট {v} — রিস্টার্ট";
        updateChip.Visible = true;
        updateChip.Click += (_, _) => Updater.ApplyAndRestart();
        LayoutToolbar();
        tray.ShowBalloonTip(8000, "Islamic Browser আপডেট", $"ভার্সন {v} ডাউনলোড হয়েছে।", ToolTipIcon.Info);
    }

    // ---------- prayer ----------
    async Task RefreshPrayers()
    {
        try { prayers = await PrayerService.LoadAsync(); Tick(); LayoutToolbar(); }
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
            if (now.TimeOfDay - t < TimeSpan.FromMinutes(1) && lastAlert != key)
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

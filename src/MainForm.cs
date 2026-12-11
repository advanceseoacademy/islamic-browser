using System.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace IslamicBrowser;

class MainForm : Form
{
    const string HomeUrl = "https://islamic.home/home.html";
    readonly TabControl tabs = new() { Dock = DockStyle.Fill, Padding = new Point(16, 4) };
    readonly ToolStrip bar = new() { GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(4) };
    readonly ToolStripTextBox address = new() { AutoSize = false, Width = 700 };
    readonly StatusStrip status = new();
    readonly ToolStripStatusLabel prayerLabel = new("নামাজের সময় লোড হচ্ছে...");
    readonly NotifyIcon tray = new() { Icon = SystemIcons.Application, Visible = true, Text = "Islamic Browser" };
    readonly System.Windows.Forms.Timer clock = new() { Interval = 20000 };
    CoreWebView2Environment? env;
    PrayerTimes? prayers;
    string lastAlert = "";

    WebView2? Current => tabs.SelectedTab?.Controls.OfType<WebView2>().FirstOrDefault();

    public MainForm()
    {
        Text = "Islamic Browser v" + (System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "");
        Size = new Size(1200, 780);
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;

        ToolStripButton Btn(string t, EventHandler h) { var b = new ToolStripButton(t) { DisplayStyle = ToolStripItemDisplayStyle.Text }; b.Click += h; return b; }
        bar.Items.Add(Btn("◀", (_, _) => Current?.GoBack()));
        bar.Items.Add(Btn("▶", (_, _) => Current?.GoForward()));
        bar.Items.Add(Btn("⟳", (_, _) => Current?.Reload()));
        bar.Items.Add(Btn("🕌", (_, _) => Navigate(HomeUrl)));
        bar.Items.Add(address);
        bar.Items.Add(Btn("＋", async (_, _) => await AddTab(HomeUrl)));
        address.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Navigate(address.Text); } };
        bar.Resize += (_, _) => address.Width = Math.Max(200, bar.Width - 230);

        status.Items.Add(prayerLabel);
        Controls.Add(tabs); Controls.Add(status); Controls.Add(bar);

        KeyDown += async (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.T) await AddTab(HomeUrl);
            else if (e.Control && e.KeyCode == Keys.W) CloseTab(tabs.SelectedTab);
            else if (e.Control && e.KeyCode == Keys.L) { address.Focus(); address.SelectAll(); }
            else if (e.KeyCode == Keys.F5) Current?.Reload();
        };
        tabs.MouseUp += (_, e) =>
        {
            if (e.Button != MouseButtons.Middle) return;
            for (int i = 0; i < tabs.TabCount; i++)
                if (tabs.GetTabRect(i).Contains(e.Location)) CloseTab(tabs.TabPages[i]);
        };
        tabs.SelectedIndexChanged += (_, _) => { if (Current?.Source != null) address.Text = Current.Source.ToString(); };
        tray.BalloonTipClicked += (_, _) => { };
        FormClosed += (_, _) => tray.Dispose();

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

    async Task CheckUpdate()
    {
        var v = await Updater.CheckAsync();
        if (v == null) return;
        var link = new ToolStripStatusLabel($"⬆ নতুন ভার্সন {v} প্রস্তুত — রিস্টার্ট করতে ক্লিক করুন")
        { IsLink = true, Alignment = ToolStripItemAlignment.Right };
        link.Click += (_, _) => Updater.ApplyAndRestart();
        status.Items.Add(link);
        tray.ShowBalloonTip(8000, "Islamic Browser আপডেট", $"ভার্সন {v} ডাউনলোড হয়েছে।", ToolTipIcon.Info);
    }

    void Navigate(string input)
    {
        input = input.Trim();
        if (input.Length == 0 || Current?.CoreWebView2 == null) return;
        string url;
        if (Uri.TryCreate(input, UriKind.Absolute, out var u) && (u.Scheme == "http" || u.Scheme == "https")) url = input;
        else if (!input.Contains(' ') && input.Contains('.')) url = "https://" + input;
        else url = "https://duckduckgo.com/?q=" + Uri.EscapeDataString(input);
        Current.CoreWebView2.Navigate(url);
    }

    async Task AddTab(string url)
    {
        if (env == null) return;
        var page = new TabPage("New tab");
        var wv = new WebView2 { Dock = DockStyle.Fill };
        page.Controls.Add(wv);
        tabs.TabPages.Add(page);
        tabs.SelectedTab = page;
        await wv.EnsureCoreWebView2Async(env);
        var core = wv.CoreWebView2;

        var home = Path.Combine(AppContext.BaseDirectory);
        core.SetVirtualHostNameToFolderMapping("islamic.home", home, CoreWebView2HostResourceAccessKind.Allow);
        core.Settings.AreDevToolsEnabled = true;
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, e) =>
        {
            if (!Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var u)) return;
            var host = u.Host;
            if (host == "islamic.home") return;
            bool doc = e.ResourceContext == CoreWebView2WebResourceContext.Document;
            if (Blocker.IsHaram(host))
            {
                var body = doc ? Blocker.BlockedPage : "";
                var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(body));
                e.Response = core.Environment.CreateWebResourceResponse(stream, 403, "Blocked", "Content-Type: text/html; charset=utf-8");
            }
            else if (Blocker.IsAd(host))
                e.Response = core.Environment.CreateWebResourceResponse(new MemoryStream(), 204, "No Content", "");
        };
        core.DocumentTitleChanged += (_, _) =>
        {
            var t = core.DocumentTitle;
            page.Text = t.Length > 22 ? t[..22] + "…" : t;
        };
        core.SourceChanged += (_, _) => { if (tabs.SelectedTab == page) address.Text = core.Source; };
        core.NewWindowRequested += async (_, e) =>
        {
            e.Handled = true;
            await AddTab(e.Uri);
        };
        core.Navigate(url);
    }

    void CloseTab(TabPage? page)
    {
        if (page == null) return;
        page.Controls.OfType<WebView2>().FirstOrDefault()?.Dispose();
        tabs.TabPages.Remove(page);
        if (tabs.TabCount == 0) Close();
    }

    async Task RefreshPrayers()
    {
        try { prayers = await PrayerService.LoadAsync(); Tick(); }
        catch { prayerLabel.Text = "নামাজের সময় লোড করা যায়নি (ইন্টারনেট চেক করুন)"; }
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
            // alert within the prayer minute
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
        prayerLabel.Text = $"📍 {prayers.City}  |  পরবর্তী: {PrayerService.Bn[next]} {DateTime.Today.Add(nextT):hh:mm tt}  (আর {(int)left.TotalHours} ঘণ্টা {left.Minutes} মিনিট)";
    }
}

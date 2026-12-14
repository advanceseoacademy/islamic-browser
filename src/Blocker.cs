using System.Text.RegularExpressions;

namespace IslamicBrowser;

/// Haram-content protection: big domain list (~83k adult + gambling sites), keyword rules, forced Safe Search,
/// blocked searches and proxy / VPN / anonymizer sites. Everything is gated by the single "Blocker" switch.
static class Blocker
{
    // hand-picked extras that must always be blocked, even if the downloaded list is missing
    static readonly string[] BlockedDomains =
    {
        "pornhub.com","xvideos.com","xnxx.com","xhamster.com","redtube.com","youporn.com","brazzers.com",
        "onlyfans.com","chaturbate.com","stripchat.com","livejasmin.com","spankbang.com","eporner.com",
        "redgifs.com","nhentai.net","rule34.xxx","motherless.com","tnaflix.com","fansly.com","cam4.com","bongacams.com",
        "bet365.com","1xbet.com","betway.com","pokerstars.com","888casino.com","stake.com","melbet.com","parimatch.com",
    };
    static readonly string[] AdDomains =
    {
        "doubleclick.net","googlesyndication.com","googleadservices.com","adservice.google.com",
        "adnxs.com","taboola.com","outbrain.com","popads.net","propellerads.com","exoclick.com","juicyads.com",
    };
    // web proxies, VPN / anonymizer sites and cache/translate tricks that can be used to slip past the filter
    static readonly string[] ProxyDomains =
    {
        "proxysite.com","hide.me","hidemyass.com","hidester.com","kproxy.com","croxyproxy.com","proxyium.com","4everproxy.com",
        "filterbypass.me","unblock-websites.com","vpnbook.com","whoer.net","anonymouse.org","youtubeunblocked.live","proxfree.com",
        "nordvpn.com","expressvpn.com","protonvpn.com","surfshark.com","cyberghostvpn.com","windscribe.com","tunnelbear.com",
        "hotspotshield.com","privateinternetaccess.com","psiphon.ca","torproject.org","ultrasurf.us","freegate-download.com",
        "translate.goog","translate.googleusercontent.com","webcache.googleusercontent.com",
    };
    static readonly string[] HostKeywords = { "porn", "xxx", "sexcam", "hentai", "casino", "betting", "nudes" };

    // search-engine hosts (and the query parameters that carry the typed text) that are checked for adult keywords
    static readonly Regex SearchHost = new(@"(^|\.)(google\.[a-z.]+|bing\.com|duckduckgo\.com|yahoo\.com|yandex\.[a-z]+|brave\.com|ecosia\.org|startpage\.com|qwant\.com|ask\.com|youtube\.com|baidu\.com)$", RegexOptions.IgnoreCase);
    static readonly string[] QueryParams = { "q", "query", "p", "text", "search_query", "wd", "k" };
    static readonly Regex BadQuery = new(
        @"(?<![\p{L}\p{N}])(porn\w*|xxx+|nsfw|nudes?|naked|hentai|erotic\w*|milf|blowjob|handjob|bdsm|fetish|incest|onlyfans|camgirls?|cam girls?|escorts?|call girls?|boobs|pussy|dick pic|rape videos?|" +
        @"sex (video|videos|vedio|tape|story|stories|chat|cam|cams|photo|photos|pic|pics|image|images|tube|movie|movies|scandal|clip|clips|film|films|site|sites)|" +
        @"(video|videos|tape|chat|cam|story|stories|photo|photos|pics?|movie|movies|clip|clips) sex|" +
        @"sexy (video|videos|girl|girls|photo|photos|pic|pics|bhabi|bhabhi)|adult (video|videos|movie|movies|content|site|sites)|desi sex|bhabhi sex|chudai\w*|" +
        @"পর্ন\p{L}*|সেক্স\p{L}*|নগ্ন\p{L}*|ন্যাংটা|নেংটা|ন্যুড|চটি|যৌন (ভিডিও|গল্প|ছবি)|হট ভিডিও|খারাপ ভিডিও|চোদা\p{L}*|চুদা\p{L}*|মাগি)(?![\p{L}\p{N}])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static bool Enabled = true;
    public static HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase);
    static HashSet<string> listed = new(StringComparer.OrdinalIgnoreCase);
    public static int ListSize => listed.Count;

    // ---------- list loading / refreshing ----------
    static string CachePath => Path.Combine(Store.Dir, "blocklist.txt");

    public static void Load()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in new[] { Path.Combine(AppContext.BaseDirectory, "blocklist.txt"), CachePath })
        {
            try { if (File.Exists(path)) foreach (var l in File.ReadLines(path)) { var d = l.Trim(); if (d.Length > 2 && d[0] != '#') set.Add(d.ToLowerInvariant()); } }
            catch { }
        }
        listed = set;
    }

    /// Once a week fetches the newest open-source lists (StevenBlack/hosts: adult + gambling) in the background.
    public static async Task RefreshAsync()
    {
        try
        {
            if (File.Exists(CachePath) && DateTime.UtcNow - File.GetLastWriteTimeUtc(CachePath) < TimeSpan.FromDays(7)) return;
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(40) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("IslamicBrowser/1.5");
            var set = new HashSet<string>();
            foreach (var u in new[] {
                "https://raw.githubusercontent.com/StevenBlack/hosts/master/alternates/porn-only/hosts",
                "https://raw.githubusercontent.com/StevenBlack/hosts/master/alternates/gambling-only/hosts" })
                foreach (var line in (await http.GetStringAsync(u)).Split('\n'))
                {
                    var t = line.Split('#')[0].Trim(); if (t.Length == 0) continue;
                    var p = t.Split(' ', '\t', StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length >= 2 && (p[0] == "0.0.0.0" || p[0] == "127.0.0.1") && p[1].Contains('.')) set.Add(p[1].ToLowerInvariant());
                }
            if (set.Count < 50000) return;                       // looks broken - keep what we have
            Directory.CreateDirectory(Store.Dir);
            File.WriteAllLines(CachePath, set.OrderBy(x => x));
            Load();
        }
        catch { /* offline: keep the bundled list */ }
    }

    // ---------- checks ----------
    static bool Match(string host, string[] list) =>
        list.Any(d => host == d || host.EndsWith("." + d, StringComparison.OrdinalIgnoreCase));

    static bool InList(string host)
    {
        // a.b.example.com -> also test b.example.com, example.com
        var h = host.ToLowerInvariant();
        while (true)
        {
            if (listed.Contains(h)) return true;
            int i = h.IndexOf('.'); if (i < 0 || h.IndexOf('.', i + 1) < 0) return false;
            h = h[(i + 1)..];
        }
    }

    public static bool IsHaram(string host)
    {
        if (!Enabled || Allowed.Contains(host)) return false;
        return Match(host, BlockedDomains) || InList(host) || Match(host, ProxyDomains)
            || HostKeywords.Any(k => host.Contains(k, StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsAd(string host) => Enabled && Match(host, AdDomains);

    /// A web search for adult material (Google / Bing / YouTube / ... with an adult keyword in the query).
    public static bool IsBadSearch(Uri u)
    {
        if (!Enabled || !SearchHost.IsMatch(u.Host)) return false;
        foreach (var kv in u.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int i = kv.IndexOf('='); if (i <= 0) continue;
            if (!QueryParams.Contains(kv[..i], StringComparer.OrdinalIgnoreCase)) continue;
            string v; try { v = Uri.UnescapeDataString(kv[(i + 1)..].Replace('+', ' ')); } catch { continue; }
            if (BadQuery.IsMatch(v)) return true;
        }
        return false;
    }

    /// If this is a search on Google / Bing / DuckDuckGo / Yahoo without Safe Search, returns the same URL with it forced on.
    public static string? SafeSearchUrl(Uri u)
    {
        if (!Enabled) return null;
        string h = u.Host.ToLowerInvariant(), p = u.AbsolutePath;
        (string key, string val)? rule = null;
        if (Regex.IsMatch(h, @"(^|\.)google\.[a-z.]+$") && (p == "/search" || p.StartsWith("/imgres"))) rule = ("safe", "active");
        else if (h.EndsWith("bing.com") && p.Contains("/search")) rule = ("adlt", "strict");
        else if (h.EndsWith("duckduckgo.com") && (p == "/" || p == "/html" || p == "/html/") && u.Query.Contains("q=")) rule = ("kp", "1");
        else if (h.EndsWith("search.yahoo.com") && p.Contains("/search")) rule = ("vm", "r");
        if (rule == null) return null;
        var (key, val) = rule.Value;
        var parts = u.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries).ToList();
        int idx = parts.FindIndex(x => x.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase));
        if (idx >= 0) { if (parts[idx].Substring(key.Length + 1) == val) return null; parts[idx] = key + "=" + val; }
        else parts.Add(key + "=" + val);
        return new UriBuilder(u) { Query = string.Join("&", parts) }.Uri.AbsoluteUri;
    }

    public static bool NeedsYouTubeRestrict(string host) =>
        Enabled && (host.EndsWith("youtube.com") || host.EndsWith("youtube-nocookie.com") || host == "youtubei.googleapis.com");

    public const string BlockedPage = """
<!doctype html><meta charset=utf-8><title>Blocked</title>
<body style="font-family:Segoe UI,sans-serif;background:#0b3d2e;color:#fff;text-align:center;padding-top:15vh">
<h1>🚫 এই সাইটটি ব্লক করা হয়েছে</h1>
<p style="font-size:20px">أعوذ بالله من الشيطان الرجيم</p>
<p>Islamic Browser এই সাইটটিকে অনুচিত কনটেন্ট হিসেবে চিহ্নিত করেছে। আল্লাহ আমাদের হেফাজত করুন।</p>
</body>
""";

    public const string BlockedSearchPage = """
<!doctype html><meta charset=utf-8><title>Blocked</title>
<body style="font-family:Segoe UI,sans-serif;background:#0b3d2e;color:#fff;text-align:center;padding-top:15vh">
<h1>🚫 এই সার্চটি ব্লক করা হয়েছে</h1>
<p style="font-size:20px">قُل لِّلْمُؤْمِنِينَ يَغُضُّوا مِنْ أَبْصَارِهِمْ</p>
<p>মুমিনদের বলুন, তারা যেন তাদের দৃষ্টি নত রাখে। (সূরা নূর ২৪:৩০)</p>
</body>
""";
}

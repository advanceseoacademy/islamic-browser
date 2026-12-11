namespace IslamicBrowser;

/// Simple host/keyword based filter for haram content and ads.
static class Blocker
{
    static readonly string[] BlockedDomains =
    {
        "pornhub.com","xvideos.com","xnxx.com","xhamster.com","redtube.com","youporn.com","brazzers.com",
        "onlyfans.com","chaturbate.com","stripchat.com","livejasmin.com","spankbang.com","eporner.com",
        "bet365.com","1xbet.com","betway.com","pokerstars.com","888casino.com","stake.com","melbet.com","parimatch.com",
    };
    static readonly string[] AdDomains =
    {
        "doubleclick.net","googlesyndication.com","googleadservices.com","adservice.google.com",
        "adnxs.com","taboola.com","outbrain.com","popads.net","propellerads.com","exoclick.com","juicyads.com",
    };
    static readonly string[] HostKeywords = { "porn", "xxx", "sexcam", "hentai", "casino", "betting", "nudes" };

    public static bool Enabled = true;
    public static HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase);

    static bool Match(string host, string[] list) =>
        list.Any(d => host == d || host.EndsWith("." + d, StringComparison.OrdinalIgnoreCase));

    public static bool IsHaram(string host)
    {
        if (!Enabled || Allowed.Contains(host)) return false;
        return Match(host, BlockedDomains) || HostKeywords.Any(k => host.Contains(k, StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsAd(string host) => Enabled && Match(host, AdDomains);

    public const string BlockedPage = """
<!doctype html><meta charset=utf-8><title>Blocked</title>
<body style="font-family:Segoe UI,sans-serif;background:#0b3d2e;color:#fff;text-align:center;padding-top:15vh">
<h1>🚫 এই সাইটটি ব্লক করা হয়েছে</h1>
<p style="font-size:20px">أعوذ بالله من الشيطان الرجيم</p>
<p>Islamic Browser এই সাইটটিকে অনুচিত কনটেন্ট হিসেবে চিহ্নিত করেছে। আল্লাহ আমাদের হেফাজত করুন।</p>
</body>
""";
}

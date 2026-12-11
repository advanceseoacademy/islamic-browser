using System.Text.Json;

namespace IslamicBrowser;

/// Kind: 'T' typed text, 'S' search phrase, 'H' history page, 'B' bookmark
record Sugg(string Text, string Url, char Kind);

static class Suggest
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(3) };

    /// Extracts the search phrase from a Google/Bing/DuckDuckGo results URL.
    public static string? SearchTerm(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return null;
        var h = u.Host;
        bool known = (h.Contains("google.") && u.AbsolutePath == "/search") || (h.Contains("bing.com") && u.AbsolutePath == "/search")
                     || (h.Contains("duckduckgo.com") && (u.AbsolutePath == "/" || u.AbsolutePath == ""));
        if (!known) return null;
        var q = System.Web.HttpUtility.ParseQueryString(u.Query)["q"];
        return string.IsNullOrWhiteSpace(q) ? null : q.Trim();
    }

    static string Norm(string url)
    {
        var s = url.Trim().ToLowerInvariant();
        foreach (var p in new[] { "https://", "http://" }) if (s.StartsWith(p)) s = s[p.Length..];
        if (s.StartsWith("www.")) s = s[4..];
        return s.TrimEnd('/');
    }

    /// Instant suggestions from the user's own data: matching sites and earlier searches.
    public static (List<Sugg> sites, List<Sugg> searches) Local(string q)
    {
        var t = q.Trim();
        var sites = new List<Sugg>(); var searches = new List<Sugg>();
        if (t.Length == 0) return (sites, searches);

        // earlier searches, newest first
        foreach (var term in Enumerable.Reverse(Store.History).Select(h => SearchTerm(h.Url)).Where(x => x != null).Select(x => x!)
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (term.StartsWith(t, StringComparison.OrdinalIgnoreCase) && !term.Equals(t, StringComparison.OrdinalIgnoreCase))
                searches.Add(new Sugg(term, "", 'S'));
            if (searches.Count >= 3) break;
        }

        // sites: bookmarks first, then most visited / most recent history pages
        var seen = new HashSet<string>();
        // short queries only match the START of the address or of a word in the title; longer ones match anywhere
        bool Match(string title, string url)
        {
            var n = Norm(url);
            if (t.Length >= 3) return n.Contains(t, StringComparison.OrdinalIgnoreCase) || title.Contains(t, StringComparison.OrdinalIgnoreCase);
            return n.StartsWith(t, StringComparison.OrdinalIgnoreCase)
                   || title.Split(' ', '-', '|', '·').Any(w => w.StartsWith(t, StringComparison.OrdinalIgnoreCase));
        }
        foreach (var b in Store.Bookmarks)
            if (Match(b.Title, b.Url) && seen.Add(Norm(b.Url))) sites.Add(new Sugg(b.Title.Length > 0 ? b.Title : b.Url, b.Url, 'B'));
        var hist = Store.History.Where(h => SearchTerm(h.Url) == null && Match(h.Title, h.Url))
            .GroupBy(h => Norm(h.Url))
            .Select(g => (g.Last(), n: g.Count(), starts: g.Key.StartsWith(t.ToLowerInvariant()) ? 1 : 0))
            .OrderByDescending(x => x.starts).ThenByDescending(x => x.n).ThenByDescending(x => x.Item1.Time);
        foreach (var (h, _, _) in hist)
        {
            if (sites.Count >= 3) break;
            if (seen.Add(Norm(h.Url))) sites.Add(new Sugg(h.Title.Length > 0 ? h.Title : h.Url, h.Url, 'H'));
        }
        return (sites.Take(3).ToList(), searches);
    }

    /// Live suggestions from the selected search engine (OpenSearch JSON format).
    public static async Task<List<string>> Remote(string q, CancellationToken ct)
    {
        var res = new List<string>();
        if (!Store.Settings.SearchSuggest || q.Trim().Length == 0) return res;
        var e = Uri.EscapeDataString(q);
        var url = Store.Settings.SearchEngine switch
        {
            "bing" => "https://api.bing.com/osjson.aspx?query=" + e,
            "duckduckgo" => "https://duckduckgo.com/ac/?type=list&q=" + e,
            _ => "https://suggestqueries.google.com/complete/search?client=firefox&q=" + e,
        };
        try
        {
            var json = await Http.GetStringAsync(url, ct);
            using var d = JsonDocument.Parse(json);
            foreach (var s in d.RootElement[1].EnumerateArray()) { var v = s.GetString(); if (!string.IsNullOrWhiteSpace(v)) res.Add(v!); }
        }
        catch { }
        return res;
    }

    /// Typed text first, then sites, earlier searches and live suggestions (max 8 rows).
    public static List<Sugg> Combine(string q, List<Sugg> sites, List<Sugg> searches, List<string> remote)
    {
        var list = new List<Sugg>();
        var t = q.Trim(); if (t.Length == 0) return list;
        list.Add(new Sugg(t, "", 'T'));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { t };
        foreach (var s in searches.Take(2)) if (seen.Add(s.Text)) list.Add(s);
        foreach (var s in sites.Take(2)) list.Add(s);
        foreach (var r in remote) { if (list.Count >= 8) break; if (seen.Add(r)) list.Add(new Sugg(r, "", 'S')); }
        foreach (var s in sites.Skip(2)) if (list.Count < 8) list.Add(s);
        foreach (var s in searches.Skip(2)) if (list.Count < 8 && seen.Add(s.Text)) list.Add(s);
        return list;
    }
}

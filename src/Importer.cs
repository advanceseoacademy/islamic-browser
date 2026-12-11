using System.Text;
using System.Text.RegularExpressions;

namespace IslamicBrowser;

// Imports data exported from Chrome / Edge / Firefox (passwords CSV, bookmarks HTML).
static class Importer
{
    // RFC4180-ish CSV parser (quoted fields, embedded commas/newlines, "" escape).
    public static List<List<string>> ParseCsv(string text)
    {
        var rows = new List<List<string>>(); var row = new List<string>(); var f = new StringBuilder(); bool q = false;
        if (text.Length > 0 && text[0] == '\uFEFF') text = text[1..];
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (q)
            {
                if (c == '"') { if (i + 1 < text.Length && text[i + 1] == '"') { f.Append('"'); i++; } else q = false; }
                else f.Append(c);
            }
            else if (c == '"') q = true;
            else if (c == ',') { row.Add(f.ToString()); f.Clear(); }
            else if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(f.ToString()); f.Clear();
                if (row.Count > 1 || row[0].Length > 0) rows.Add(row);
                row = new List<string>();
            }
            else f.Append(c);
        }
        if (f.Length > 0 || row.Count > 0) { row.Add(f.ToString()); rows.Add(row); }
        return rows;
    }

    // Returns (imported, skipped).
    public static (int ok, int skipped) Passwords(string path)
    {
        var rows = ParseCsv(File.ReadAllText(path, Encoding.UTF8));
        if (rows.Count < 2) return (0, 0);
        var h = rows[0].Select(x => x.Trim().ToLowerInvariant()).ToList();
        int iu = h.IndexOf("url"); if (iu < 0) iu = h.IndexOf("origin"); if (iu < 0) iu = h.IndexOf("name");
        int iun = h.IndexOf("username"); int ip = h.IndexOf("password");
        if (iu < 0 || ip < 0) return (0, rows.Count - 1);
        int ok = 0, skip = 0;
        foreach (var r in rows.Skip(1))
        {
            string G(int i) => i >= 0 && i < r.Count ? r[i] : "";
            var origin = Vault.OriginOf(G(iu).Trim()); var pass = G(ip);
            if (origin.Length == 0 || pass.Length == 0 || !origin.StartsWith("http")) { skip++; continue; }
            Vault.Upsert(origin, G(iun), pass); ok++;
        }
        return (ok, skip);
    }

    public static int Bookmarks(string path)
    {
        var html = File.ReadAllText(path, Encoding.UTF8); int n = 0;
        foreach (Match m in Regex.Matches(html, "<A[^>]*?HREF=\"([^\"]+)\"[^>]*>(.*?)</A>", RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            var url = System.Net.WebUtility.HtmlDecode(m.Groups[1].Value);
            if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) continue;
            if (Store.Bookmarks.Any(b => b.Url == url)) continue;
            Store.Bookmarks.Add(new Bookmark(System.Net.WebUtility.HtmlDecode(Regex.Replace(m.Groups[2].Value, "<.*?>", "")), url)); n++;
        }
        if (n > 0) Store.SaveBookmarks();
        return n;
    }
}

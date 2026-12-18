using System.Text.Json;

namespace IslamicBrowser;

record Bookmark(string Title, string Url);
record HistoryItem(string Title, string Url, DateTime Time);
record SavedTab(string Url, string Title, bool Pinned = false);
class Session { public List<SavedTab> Tabs { get; set; } = new(); public int Selected { get; set; } }

class AppSettings
{
    public string SearchEngine { get; set; } = "google";
    public bool Blocker { get; set; } = true;
    public bool Azan { get; set; } = true;
    public bool Chip { get; set; } = true;
    public int Method { get; set; } = 1;
    public string Theme { get; set; } = "auto";
    public bool SavePasswords { get; set; } = true;
    public bool AutoFill { get; set; } = true;
    public bool RestoreTabs { get; set; } = true;
    public bool SearchSuggest { get; set; } = true;
    public bool BookmarksBar { get; set; } = true;
    public bool PrivatePin { get; set; } = true;    // PIN required to open a private window (when a PIN is set)
    public string CityName { get; set; } = "";     // manual location override (empty = detect from IP)
    public double CityLat { get; set; }
    public double CityLon { get; set; }
}

/// Small JSON-file persistence for settings, bookmarks and history.
static class Store
{
    static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    // Personal data lives OUTSIDE the Velopack install folder (%LOCALAPPDATA%\IslamicBrowser), because reinstalling
    // with Setup.exe wipes that whole folder.
    // IB_DATA_ROOT lets automated tests run on a throw-away profile
    static readonly string? Override = Environment.GetEnvironmentVariable("IB_DATA_ROOT");
    public static readonly string Root = Override ?? Path.Combine(Local, "IslamicBrowserData");
    public static readonly string Dir = Path.Combine(Root, "UserData");
    public static readonly string WebViewDir = Path.Combine(Root, "WebView2");

    /// One-time move of profile data from the old location inside the install folder.
    public static void MigrateLegacy()
    {
        if (Override != null) return;
        try
        {
            var old = Path.Combine(Local, "IslamicBrowser");
            Directory.CreateDirectory(Root);
            foreach (var name in new[] { "UserData", "WebView2" })
            {
                var from = Path.Combine(old, name); var to = Path.Combine(Root, name);
                if (Directory.Exists(from) && !Directory.Exists(to)) Directory.Move(from, to);
            }
        }
        catch { }
    }
    public static AppSettings Settings = new();
    public static List<Bookmark> Bookmarks = new();
    public static List<HistoryItem> History = new();

    static T Read<T>(string name, T fallback)
    {
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(Dir, name))) ?? fallback; }
        catch { return fallback; }
    }
    static void Write(string name, object o)
    {
        try { Directory.CreateDirectory(Dir); File.WriteAllText(Path.Combine(Dir, name), JsonSerializer.Serialize(o)); }
        catch { }
    }

    public static void Load()
    {
        Settings = Read("settings.json", new AppSettings());
        Bookmarks = Read("bookmarks.json", new List<Bookmark>());
        History = Read("history.json", new List<HistoryItem>());
    }
    public static Session LoadSession() => Read("session.json", new Session());
    public static void SaveSession(Session s) => Write("session.json", s);
    public static void SaveSettings() => Write("settings.json", Settings);
    public static void SaveBookmarks() => Write("bookmarks.json", Bookmarks);
    public static void SaveHistory()
    {
        if (History.Count > 500) History.RemoveRange(0, History.Count - 500);
        Write("history.json", History);
    }

    public static string SearchUrl(string q)
    {
        var e = Uri.EscapeDataString(q);
        return Settings.SearchEngine switch
        {
            "duckduckgo" => "https://duckduckgo.com/?q=" + e,
            "bing" => "https://www.bing.com/search?q=" + e,
            _ => "https://www.google.com/search?q=" + e,
        };
    }
}

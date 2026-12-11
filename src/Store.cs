using System.Text.Json;

namespace IslamicBrowser;

record Bookmark(string Title, string Url);
record HistoryItem(string Title, string Url, DateTime Time);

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
}

/// Small JSON-file persistence for settings, bookmarks and history.
static class Store
{
    public static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IslamicBrowser", "UserData");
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

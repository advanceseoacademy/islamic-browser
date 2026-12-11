using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace IslamicBrowser;

record Cred(string Origin, string Username, string Password, DateTime Updated);

/// Password vault encrypted with Windows DPAPI (tied to the current Windows user account).
static class Vault
{
    class Data { public List<Cred> Items { get; set; } = new(); public List<string> Never { get; set; } = new(); }
    static Data data = new();
    static string FilePath => Path.Combine(Store.Dir, "vault.dat");

    public static void Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            var raw = ProtectedData.Unprotect(File.ReadAllBytes(FilePath), null, DataProtectionScope.CurrentUser);
            data = JsonSerializer.Deserialize<Data>(Encoding.UTF8.GetString(raw)) ?? new Data();
        }
        catch { data = new Data(); }
    }

    static void Save()
    {
        try
        {
            Directory.CreateDirectory(Store.Dir);
            var raw = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(data));
            File.WriteAllBytes(FilePath, ProtectedData.Protect(raw, null, DataProtectionScope.CurrentUser));
        }
        catch { }
    }

    public static string OriginOf(string url)
    {
        if (!url.Contains("://")) url = "https://" + url;
        return Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.GetLeftPart(UriPartial.Authority).ToLowerInvariant() : "";
    }

    public static IEnumerable<Cred> All() => data.Items.OrderBy(c => c.Origin).ThenBy(c => c.Username);
    public static Cred? Best(string origin) => data.Items.Where(c => c.Origin == origin).OrderByDescending(c => c.Updated).FirstOrDefault();
    public static Cred? Find(string origin, string user) => data.Items.FirstOrDefault(c => c.Origin == origin && c.Username == user);
    public static bool IsNever(string origin) => data.Never.Contains(origin);
    public static void SetNever(string origin) { if (!data.Never.Contains(origin)) { data.Never.Add(origin); Save(); } }

    public static void Upsert(string origin, string user, string pass)
    {
        data.Items.RemoveAll(c => c.Origin == origin && c.Username == user);
        data.Items.Add(new Cred(origin, user, pass, DateTime.Now));
        Save();
    }
    public static void Delete(string origin, string user) { data.Items.RemoveAll(c => c.Origin == origin && c.Username == user); Save(); }
}

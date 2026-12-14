using System.IO.Compression;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace IslamicBrowser;

record StoreExt(string Id, string Name, string Desc, string Icon, string Cat);

/// Hand-picked extension store: one-click install of vetted Chrome Web Store extensions (downloaded as .crx, unpacked, loaded into WebView2).
/// VPN / proxy / adult-related extensions are deliberately not offered.
static class ExtStore
{
    public static readonly StoreExt[] Catalog =
    {
        new("eimadpbcbfnmbkopoojfekhnkhdbieeh", "Dark Reader", "যেকোনো ওয়েবসাইটকে ডার্ক মোডে দেখায় — রাতে পড়তে আরামদায়ক", "🌙", "চোখের আরাম ও পড়া"),
        new("ddkjiahejlhfcafbddmgiahcphecmpfh", "uBlock Origin Lite", "শক্তিশালী বিজ্ঞাপন ব্লকার — বিজ্ঞাপন ও ট্র্যাকার আটকায়", "🛡️", "গোপনীয়তা ও নিরাপত্তা"),
        new("pkehgijcmpdhfbdbbnkijodmdjhbjlgp", "Privacy Badger", "আপনাকে অনুসরণকারী অদৃশ্য ট্র্যাকার নিজে নিজে ব্লক করে", "🦡", "গোপনীয়তা ও নিরাপত্তা"),
        new("fihnjjcciajhdojfnbdddfaoknhalnja", "I don't care about cookies", "বিরক্তিকর কুকি-পপআপ নিজে থেকে বন্ধ করে দেয়", "🍪", "গোপনীয়তা ও নিরাপত্তা"),
        new("nngceckbapebfimnlniiiahkandclblb", "Bitwarden", "বিনামূল্যের পাসওয়ার্ড ম্যানেজার — সব ডিভাইসে পাসওয়ার্ড নিরাপদ", "🔐", "গোপনীয়তা ও নিরাপত্তা"),
        new("mnjggcdmjocbbbhaepdhchncahnbgone", "SponsorBlock", "ইউটিউব ভিডিওর প্রচারমূলক অংশ নিজে থেকে স্কিপ করে", "⏭️", "ইউটিউব ও ভিডিও"),
        new("ponfpcnoihfmfllpaingbgckeeldkhle", "Enhancer for YouTube", "ইউটিউবের জন্য বাড়তি কন্ট্রোল — স্পিড, ভলিউম, থিয়েটার মোড", "▶️", "ইউটিউব ও ভিডিও"),
        new("nffaoalbilbmmfgbnbgppjihopabppdk", "Video Speed Controller", "যেকোনো ভিডিওর স্পিড কীবোর্ড দিয়ে কমান-বাড়ান", "⏩", "ইউটিউব ও ভিডিও"),
        new("aapbdbdomjkkjkaonfhkkikfgjllcleb", "Google Translate", "সিলেক্ট করা লেখা বা পুরো পেজ অনুবাদ করুন", "🌐", "ভাষা ও লেখা"),
        new("mgijmajocgfcbeboacabfgobmjgjcoja", "Google Dictionary", "যেকোনো শব্দে ডাবল-ক্লিক করলেই অর্থ দেখায়", "📖", "ভাষা ও লেখা"),
        new("oldceeleldhonbafppcapldpdifcinji", "LanguageTool", "ইংরেজি ও অন্যান্য ভাষার বানান ও ব্যাকরণ ঠিক করে", "✍️", "ভাষা ও লেখা"),
        new("kbfnbcaeplbcioakkpcpgfkobkghlhen", "Grammarly", "ইংরেজি লেখার বানান, ব্যাকরণ ও স্টাইল সহায়ক", "✅", "ভাষা ও লেখা"),
        new("emffkefkbkpkgpdeeooapgaicgmcbolj", "Wikiwand", "উইকিপিডিয়াকে সুন্দর ও পড়ার উপযোগী চেহারায় দেখায়", "📚", "ভাষা ও লেখা"),
        new("chphlpgkkbolifaimnlloiipkdnihall", "OneTab", "অনেক ট্যাব এক ক্লিকে একটি লিস্টে রাখে — মেমোরি বাঁচায়", "🗂️", "প্রোডাক্টিভিটি"),
        new("edacconmaakjimmfgnblocblbcdcpbko", "Session Buddy", "খোলা ট্যাবগুলো সেভ করে রাখে, পরে আবার খুলুন", "💾", "প্রোডাক্টিভিটি"),
        new("laookkfknpbbblfpciffpaejjkokdgca", "Momentum", "প্রতিটি নতুন ট্যাবে সুন্দর ছবি, আজকের লক্ষ্য ও করণীয়", "🌅", "প্রোডাক্টিভিটি"),
        new("jldhpllghnbhlbpcmnajkpdmadaolakh", "Todoist", "করণীয় কাজের তালিকা — ব্রাউজার থেকেই যোগ করুন", "☑️", "প্রোডাক্টিভিটি"),
    };

    static readonly HttpClient Http = MakeHttp();
    static HttpClient MakeHttp() { var h = new HttpClient { Timeout = TimeSpan.FromMinutes(3) }; h.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/142.0.0.0 Safari/537.36"); return h; }

    static string FolderFor(string id) => Path.Combine(Store.Root, "Extensions", id);
    static string MapFile => Path.Combine(Store.Dir, "store-extensions.json");
    static Dictionary<string, string> LoadMap()
    {
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(MapFile)) ?? new(); } catch { return new(); }
    }
    static void SaveMap(Dictionary<string, string> m) { Directory.CreateDirectory(Store.Dir); File.WriteAllText(MapFile, JsonSerializer.Serialize(m)); }

    public static async Task<object> ListAsync(CoreWebView2Profile profile)
    {
        var map = LoadMap();
        var live = (await profile.GetBrowserExtensionsAsync()).Select(x => x.Id).ToHashSet();
        return Catalog.Select(c => new { id = c.Id, name = c.Name, desc = c.Desc, icon = c.Icon, cat = c.Cat, installed = map.TryGetValue(c.Id, out var wid) && live.Contains(wid) }).ToList();
    }

    /// Returns null on success, otherwise a Bengali error text.
    public static async Task<string?> InstallAsync(CoreWebView2Profile profile, string id)
    {
        if (!Catalog.Any(c => c.Id == id)) return "এই এক্সটেনশনটি স্টোরে নেই।";
        try
        {
            var url = $"https://clients2.google.com/service/update2/crx?response=redirect&prodversion=142.0.7444.60&acceptformat=crx2,crx3&x=id%3D{id}%26uc";
            var data = await Http.GetByteArrayAsync(url);
            if (data.Length < 16 || data[0] != 'C' || data[1] != 'r' || data[2] != '2' || data[3] != '4') return "ডাউনলোড করা ফাইলটি সঠিক এক্সটেনশন নয়।";
            int ver = BitConverter.ToInt32(data, 4), off = ver == 3 ? 12 + BitConverter.ToInt32(data, 8) : 16 + BitConverter.ToInt32(data, 8) + BitConverter.ToInt32(data, 12);
            if (off <= 0 || off >= data.Length) return "এক্সটেনশন ফাইলটি নষ্ট।";

            var dir = FolderFor(id);
            var map0 = LoadMap();
            if (map0.TryGetValue(id, out var oldId))      // reinstall / update: remove the old copy first
            {
                var old = (await profile.GetBrowserExtensionsAsync()).FirstOrDefault(x => x.Id == oldId);
                if (old != null) await old.RemoveAsync();
            }
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            using (var zip = new ZipArchive(new MemoryStream(data, off, data.Length - off), ZipArchiveMode.Read))
            {
                var root = Path.GetFullPath(dir) + Path.DirectorySeparatorChar;
                foreach (var e in zip.Entries)
                {
                    if (e.FullName.EndsWith('/') || e.FullName.StartsWith("_metadata/")) continue;
                    var target = Path.GetFullPath(Path.Combine(dir, e.FullName));
                    if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;      // zip-slip guard
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    e.ExtractToFile(target, true);
                }
            }
            if (!File.Exists(Path.Combine(dir, "manifest.json"))) return "এক্সটেনশনে manifest.json পাওয়া যায়নি।";
            var ext = await profile.AddBrowserExtensionAsync(dir);
            var map = LoadMap(); map[id] = ext.Id; SaveMap(map);
            return null;
        }
        catch (HttpRequestException) { return "ডাউনলোড করা যায়নি — ইন্টারনেট সংযোগ দেখুন।"; }
        catch (TaskCanceledException) { return "ডাউনলোডে বেশি সময় লাগছে, আবার চেষ্টা করুন।"; }
        catch (Exception ex) { return "এক্সটেনশন যোগ করা যায়নি: " + ex.Message; }
    }

    public static async Task RemoveAsync(CoreWebView2Profile profile, string id)
    {
        var map = LoadMap();
        if (map.TryGetValue(id, out var wid))
        {
            var ext = (await profile.GetBrowserExtensionsAsync()).FirstOrDefault(x => x.Id == wid);
            if (ext != null) await ext.RemoveAsync();
            map.Remove(id); SaveMap(map);
        }
        try { if (Directory.Exists(FolderFor(id))) Directory.Delete(FolderFor(id), true); } catch { }
    }
}

using System.Text.Json;

namespace IslamicBrowser;

record PrayerTimes(string City, Dictionary<string, TimeSpan> Times);

static class PrayerService
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    public static readonly string[] Names = { "Fajr", "Dhuhr", "Asr", "Maghrib", "Isha" };
    public static readonly Dictionary<string, string> Bn = new()
    { ["Fajr"] = "ফজর", ["Dhuhr"] = "যোহর", ["Asr"] = "আসর", ["Maghrib"] = "মাগরিব", ["Isha"] = "এশা" };

    public static async Task<PrayerTimes> LoadAsync(int method = 1)
    {
        double lat = 23.8103, lon = 90.4125; string city = "Dhaka";
        try
        {
            using var d = JsonDocument.Parse(await Http.GetStringAsync("https://ipapi.co/json/"));
            lat = d.RootElement.GetProperty("latitude").GetDouble();
            lon = d.RootElement.GetProperty("longitude").GetDouble();
            city = d.RootElement.GetProperty("city").GetString() ?? city;
        }
        catch { /* fall back to Dhaka */ }

        var url = FormattableString.Invariant(
            $"https://api.aladhan.com/v1/timings?latitude={lat}&longitude={lon}&method={method}&school=1");
        using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
        var t = doc.RootElement.GetProperty("data").GetProperty("timings");
        var map = new Dictionary<string, TimeSpan>();
        foreach (var n in Names)
            map[n] = TimeSpan.Parse(t.GetProperty(n).GetString()![..5]);
        return new PrayerTimes(city, map);
    }
}

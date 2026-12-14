using System.Text.Json;

namespace IslamicBrowser;

record PrayerTimes(string City, Dictionary<string, TimeSpan> Times);

static class PrayerService
{
    static readonly HttpClient Http = CreateHttp();
    static HttpClient CreateHttp() { var h = new HttpClient { Timeout = TimeSpan.FromSeconds(10) }; h.DefaultRequestHeaders.UserAgent.ParseAdd("IslamicBrowser/1.5"); return h; }
    public static readonly string[] Names = { "Fajr", "Dhuhr", "Asr", "Maghrib", "Isha" };
    public static readonly Dictionary<string, string> Bn = new()
    { ["Fajr"] = "ফজর", ["Dhuhr"] = "যোহর", ["Asr"] = "আসর", ["Maghrib"] = "মাগরিব", ["Isha"] = "এশা" };

    static bool Num(JsonElement r, string name, out double v)
    {
        v = 0;
        if (!r.TryGetProperty(name, out var e)) return false;
        return e.ValueKind == JsonValueKind.Number ? e.TryGetDouble(out v)
            : e.ValueKind == JsonValueKind.String && double.TryParse(e.GetString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v);
    }

    public static async Task<PrayerTimes> LoadAsync(int method = 1, string? cityName = null, double cityLat = 0, double cityLon = 0)
    {
        double lat = 23.8103, lon = 90.4125; string city = "Dhaka";
        // several free IP-geolocation services; ipapi.co is last because it often answers non-browser clients with a Cloudflare challenge
        bool manual = !string.IsNullOrEmpty(cityName) && (cityLat != 0 || cityLon != 0);
        if (manual) { lat = cityLat; lon = cityLon; city = cityName!; }
        else foreach (var u in new[] { "https://ipwho.is/", "https://get.geojs.io/v1/ip/geo.json", "https://ipapi.co/json/" })
        {
            try
            {
                using var d = JsonDocument.Parse(await Http.GetStringAsync(u));
                var r = d.RootElement;
                if (r.TryGetProperty("success", out var ok) && ok.ValueKind == JsonValueKind.False) continue;
                if (!Num(r, "latitude", out var la) || !Num(r, "longitude", out var lo) || (la == 0 && lo == 0)) continue;
                lat = la; lon = lo;
                if (r.TryGetProperty("city", out var c) && c.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(c.GetString())) city = c.GetString()!;
                break;
            }
            catch { /* try the next service; fall back to Dhaka */ }
        }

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

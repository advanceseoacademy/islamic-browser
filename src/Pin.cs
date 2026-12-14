using System.Security.Cryptography;
using System.Text.Json;

namespace IslamicBrowser;

/// Optional PIN that protects the blocker switch. Only a salted PBKDF2 hash is stored (never the PIN).
static class Pin
{
    record PinData(string Salt, string Hash);
    static string PathName => Path.Combine(Store.Dir, "pin.json");
    static PinData? data;
    static bool loaded;

    static PinData? Data
    {
        get
        {
            if (!loaded) { loaded = true; try { data = JsonSerializer.Deserialize<PinData>(File.ReadAllText(PathName)); } catch { data = null; } }
            return data;
        }
    }
    public static bool Has => Data != null;
    static string Hash(string pin, byte[] salt) => Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(pin, salt, 150000, HashAlgorithmName.SHA256, 32));

    public static bool Verify(string? pin)
    {
        var d = Data; if (d == null) return true;
        if (string.IsNullOrEmpty(pin)) return false;
        return CryptographicOperations.FixedTimeEquals(Convert.FromBase64String(Hash(pin, Convert.FromBase64String(d.Salt))), Convert.FromBase64String(d.Hash));
    }
    public static bool Set(string pin)
    {
        if (pin.Length < 4 || pin.Length > 32) return false;
        var salt = RandomNumberGenerator.GetBytes(16);
        data = new PinData(Convert.ToBase64String(salt), Hash(pin, salt)); loaded = true;
        Directory.CreateDirectory(Store.Dir); File.WriteAllText(PathName, JsonSerializer.Serialize(data));
        return true;
    }
    public static void Clear() { data = null; loaded = true; try { File.Delete(PathName); } catch { } }
}

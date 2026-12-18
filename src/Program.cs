using Velopack;

namespace IslamicBrowser;

static class Program
{
    public static bool Private;       // private window: temp profile, no history/session/password saving
    public static bool Secondary;     // extra window: does not restore/save the tab session
    public static string? StartUrl;

    [STAThread]
    static void Main(string[] args)
    {
        // Must run first: handles install/update/uninstall hooks (shortcuts etc.)
        VelopackApp.Build().Run();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--private") { Private = Secondary = true; }
            if (args[i] == "--new-window") { Secondary = true; if (i + 1 < args.Length && !args[i + 1].StartsWith("--")) StartUrl = args[i + 1]; }
        }
        Store.MigrateLegacy();
        Store.Load();
        Vault.Load();
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

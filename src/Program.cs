using Velopack;

namespace IslamicBrowser;

static class Program
{
    [STAThread]
    static void Main()
    {
        // Must run first: handles install/update/uninstall hooks (shortcuts etc.)
        VelopackApp.Build().Run();
        Store.Load();
        Vault.Load();
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

using Velopack;

namespace PriceHelper.App;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // While installing or updating, the installer starts the app for a moment; this then ends it before any window opens.
        VelopackApp.Build().SetAutoApplyOnStartup(false).Run();
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}

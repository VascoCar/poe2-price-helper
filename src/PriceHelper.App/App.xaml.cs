using System.Windows;

namespace PriceHelper.App;

internal sealed partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        only = new Mutex(true, "Poe2PriceHelper", out bool first);
        if (!first)
        {
            MessageBox.Show("PoE2 price helper is already running. Look for it in the taskbar.");
            Shutdown();
            return;
        }
        AppDomain.CurrentDomain.UnhandledException += (_, x) => PriceHelper.App.MainWindow.Log("stopped: " + x.ExceptionObject);
        DispatcherUnhandledException += (_, x) => PriceHelper.App.MainWindow.Log("stopped: " + x.Exception);
        PriceHelper.App.Windows.RunAtFullSpeed();
#pragma warning disable WPF0001 // the dark look of WPF is still marked as a preview
        ThemeMode = ThemeMode.Dark;
#pragma warning restore WPF0001
        new PriceHelper.App.MainWindow().Show();
    }

    private Mutex? only; // held until the app ends
}

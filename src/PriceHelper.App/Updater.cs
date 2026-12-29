using System.Reflection;
using PriceHelper.Core.Updates;
using Velopack;
using Velopack.Sources;

namespace PriceHelper.App;

/// <summary>Fetches a new version of the app and puts it in place after the app has closed.</summary>
internal sealed class Updater
{
    private static readonly string Version = Assembly.GetExecutingAssembly().GetName().Version!.ToString(3);
    private readonly UpdateManager? manager;
    private VelopackAsset? next;
    private bool busy;

    public Updater()
    {
        // The copy from a zip was not installed, so there is nothing to update.
        if (UpdatePlace.Read(AppContext.BaseDirectory) is { } place && Manager(place) is { IsInstalled: true } installed)
            manager = installed;
        next = manager?.UpdatePendingRestart;
    }

    // Without any login: a public page can be read by everyone, and the app holds no key.
    private static UpdateManager Manager(string place) =>
        place.StartsWith("https://github.com/", StringComparison.Ordinal) ? new(new GithubSource(place, null, prerelease: false)) : new(place);

    public string Looking => manager is null ? "" : Standing("Looking for a new version...");

    public bool Ready => next is not null;

    /// <summary>Looks for a newer version, downloads it, and says how things stand.</summary>
    public async Task<string> FetchAsync()
    {
        if (manager is null)
            return $"Version {Version}. This copy does not update itself.";
        if (busy)
            return Looking;
        busy = true;
        try
        {
            if (await manager.CheckForUpdatesAsync() is { } found)
            {
                await manager.DownloadUpdatesAsync(found);
                next = found.TargetFullRelease;
                MainWindow.Log($"update: {Version} to {next.Version} is ready");
            }
            return Standing($"This is the newest version, checked at {DateTime.Now:HH:mm}.");
        }
        catch (Exception e) // no connection, or the place is not there: the app works on as it is
        {
            MainWindow.Log("update: " + e.Message);
            return Standing("Could not look for a new version. Try again in a while.");
        }
        finally
        {
            busy = false;
        }
    }

    public void InstallAfterExit(bool restart)
    {
        if (next is null)
            return;
        try
        {
            manager!.WaitExitThenApplyUpdates(next, silent: true, restart: restart);
        }
        catch (Exception e)
        {
            MainWindow.Log("update: " + e.Message);
        }
    }

    private string Standing(string otherwise) =>
        $"Version {Version}. " + (next is null ? otherwise : $"Version {next.Version} is ready and will be installed when you quit the app.");
}

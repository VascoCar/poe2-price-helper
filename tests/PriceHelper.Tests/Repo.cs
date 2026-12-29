namespace PriceHelper.Tests;

internal static class Repo
{
    public static readonly string Root = Find();
    public static string Data => Path.Combine(Root, "data");
    public static string Fixtures => Path.Combine(Root, "tests", "fixtures");

    private static string Find()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Directory.Build.props")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}

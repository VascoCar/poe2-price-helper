namespace PriceHelper.Core.Updates;

/// <summary>Where new versions of the app are. The file updates.txt is put beside the app when the installer is made.</summary>
public static class UpdatePlace
{
    /// <summary>A secure web address or a folder on this PC; null when there is none, or none that is safe to use.</summary>
    public static string? Read(string folder)
    {
        var file = Path.Combine(folder, "updates.txt");
        var place = File.Exists(file) ? File.ReadAllText(file).Trim() : "";
        return place.StartsWith("https://", StringComparison.Ordinal) || Path.IsPathFullyQualified(place) ? place : null;
    }
}

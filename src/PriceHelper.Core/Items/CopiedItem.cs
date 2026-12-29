using System.Globalization;
using System.Text.RegularExpressions;

namespace PriceHelper.Core.Items;

/// <summary>What the game itself puts on the clipboard when the player presses Ctrl+C over an item (English client).</summary>
/// <param name="Name">The name to look up. For an unidentified unique, null: the game does not tell it.</param>
/// <param name="Base">The base type; null when the text does not say it apart from the name (magic items).</param>
/// <param name="Text">All of it, as copied.</param>
public sealed partial record CopiedItem(string Class, string Rarity, string? Name, string? Base, int Count, bool Corrupted, string Text)
{
    /// <summary>What to call it on the screen.</summary>
    public string Title => Name ?? $"Unidentified {Base}";

    public static CopiedItem? Parse(string? text)
    {
        var lines = (text ?? "").Split('\n').Select(l => l.Trim()).ToArray();
        if (lines.Length < 3 || !lines[0].StartsWith("Item Class: ") || !lines[1].StartsWith("Rarity: "))
            return null;
        var names = lines.Skip(2).TakeWhile(l => !l.StartsWith("---")).Where(l => l.Length > 0).Select(Plain).ToArray();
        if (names.Length == 0)
            return null;
        string rarity = lines[1]["Rarity: ".Length..];
        var (name, type) = (rarity, names.Length) switch
        {
            ("Unique", 1) => (null, names[0]),
            ("Magic", _) when !lines.Contains("Unidentified") => (names[0], null),
            (_, 1) => (names[0], names[0]),
            _ => ((string?)names[0], (string?)names[1]),
        };
        var stack = lines.Select(l => StackSize().Match(l)).FirstOrDefault(m => m.Success);
        // Thousands are parted by "," "." or a space, depending on the PC's region.
        int count = stack is not null && int.TryParse(NotDigit().Replace(stack.Groups[1].Value, ""), NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n > 0 ? n : 1;
        return new(lines[0]["Item Class: ".Length..], rarity, name, type, count, lines.Contains("Corrupted"), text!);
    }

    // "Superior" only says that the item has quality.
    private static string Plain(string name) => name.StartsWith("Superior ") ? name["Superior ".Length..] : name;

    [GeneratedRegex(@"^Stack Size: ([^/]+)/")] private static partial Regex StackSize();
    [GeneratedRegex(@"\D")] private static partial Regex NotDigit();
}

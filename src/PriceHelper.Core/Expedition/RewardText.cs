namespace PriceHelper.Core.Expedition;

/// <summary>Splits a reward line ("10x Exalted Orb") into count and name. After RuneHelper's LootParser, English only.</summary>
public static class RewardText
{
    private const int MaximumDigits = 3;

    public static (int Quantity, string Name) Parse(string line)
    {
        line = line.Trim();
        int at = 0;
        var digits = "";
        while (at < line.Length && digits.Length < MaximumDigits && Digit(line[at]) is { } digit)
        {
            digits += digit;
            at++;
        }
        bool times = at < line.Length && line[at] is 'x' or 'X' or '×';
        if (digits.Length > 0 && times && int.TryParse(digits, out int count) && count > 0)
            return (count, line[(at + 1)..].Trim());
        return (1, line);
    }

    // The letters the reader confuses with digits: "lx" is 1x, "IOx" is 10x.
    private static char? Digit(char read) =>
        read switch
        {
            >= '0' and <= '9' => read,
            'i' or 'I' or 'l' or '|' or '!' => '1',
            'O' or 'o' => '0',
            'S' => '5',
            _ => null,
        };
}

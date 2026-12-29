using System.Globalization;

namespace PriceHelper.Core.Exchange;

/// <summary>The numbers of a market ratio, such as "1 : 4", "158.5 : 1" or "1 : 1,250".</summary>
public static class RatioText
{
    /// <summary>
    /// What a written number can mean. "1.250" is 1250 or 1.25, depending on the PC's region, so both are given.
    /// </summary>
    public static decimal[] Meanings(string number)
    {
        int last = number.LastIndexOfAny(['.', ',']);
        if (last < 0)
            return [Value(number)];
        int before = number[..last].Count(char.IsDigit);
        var digits = number.Replace(".", "").Replace(",", "");
        decimal whole = Value(digits), parted = Value(digits[..before] + "." + number[(last + 1)..]);
        bool canBeWhole = number.Length - last - 1 == 3 && number[0] != '0', canBeParted = number.IndexOfAny(['.', ',']) == last || number[number.IndexOfAny(['.', ','])] != number[last];
        return [.. new[] { (canBeWhole, whole), (canBeParted, parted) }.Where(m => m.Item1).Select(m => m.Item2)];
    }

    private static decimal Value(string digits) => decimal.Parse(digits, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
}

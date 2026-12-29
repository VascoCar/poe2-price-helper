namespace PriceHelper.Core.Expedition;

/// <summary>Finds the known item a read name stands for, allowing small misreads.</summary>
public sealed class NameMatcher(IEnumerable<string> names)
{
    // Share of letters that must agree (RuneHelper uses the same 82 %).
    private const double MinimumSimilarity = .82;

    private readonly (string Name, string Key, string Numbers)[] known =
        names.Distinct().Select(n => (n, Key(n), Numbers(n))).ToArray();

    /// <summary>The known name, or null when nothing is close enough or two names are equally close.</summary>
    public string? Find(string read)
    {
        var key = Key(read);
        if (key.Length == 0)
            return null;
        var numbers = Numbers(read);
        string? best = null;
        double bestScore = 0;
        bool tied = false;
        foreach (var (name, other, otherNumbers) in known)
        {
            // Another number is another item: level 12 must not get the price of level 13.
            if (numbers != otherNumbers)
                continue;
            int longest = Math.Max(key.Length, other.Length);
            if (longest == 0 || Math.Abs(key.Length - other.Length) > longest * (1 - MinimumSimilarity))
                continue;
            double score = 1 - Distance(key, other) / (double)longest;
            if (score > bestScore)
                (best, bestScore, tied) = (name, score, false);
            else if (score == bestScore)
                tied = true;
        }
        return bestScore >= MinimumSimilarity && !tied ? best : null;
    }

    private static string Key(string name) => new(name.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    private static string Numbers(string name) => string.Join(' ', System.Text.RegularExpressions.Regex.Matches(name, "\\d+"));

    private static int Distance(string a, string b)
    {
        var previous = Enumerable.Range(0, b.Length + 1).ToArray();
        var current = new int[b.Length + 1];
        for (int i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (int j = 1; j <= b.Length; j++)
                current[j] = Math.Min(Math.Min(current[j - 1], previous[j]) + 1, previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (previous, current) = (current, previous);
        }
        return previous[b.Length];
    }
}

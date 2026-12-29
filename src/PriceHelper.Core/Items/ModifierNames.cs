using System.Globalization;
using System.Text.RegularExpressions;

namespace PriceHelper.Core.Items;

/// <summary>One prefix or suffix line of an item.</summary>
/// <param name="Side">"Prefix" or "Suffix"; null when the text does not say it (only the long copy, Ctrl+Alt+C, does).</param>
/// <param name="Ids">What the trade site calls it; any of them will do. Empty when the wording is not known.</param>
/// <param name="Value">The number the trade site compares; null when there is none. Negative for "reduced" and the like.</param>
/// <param name="Better">1 when more is better, -1 when less is, 0 when neither.</param>
/// <param name="Inverted">The trade site counts it with the other sign.</param>
public sealed record Modifier(string Text, string? Side, IReadOnlyList<string> Ids, double? Value, int Better, bool Inverted);

/// <summary>Knows the game's wordings of prefixes and suffixes, from the packed list in data/modifiers.tsv.</summary>
public sealed partial class ModifierNames
{
    private sealed record Wording(double? Fixed, bool Negative, bool Inverted, int Better, string[] Explicit, string[] Fractured, string[] Desecrated);

    private readonly ILookup<string, Wording> wordings;

    public ModifierNames(string dataDirectory) =>
        wordings = File.ReadLines(Path.Combine(dataDirectory, "modifiers.tsv")).Select(l => l.Split('\t')).ToLookup(f => f[0].Replace("\\n", "\n").Replace("+#", "#").Trim(), // a sign goes with its number
             f => new Wording(
            f[1].Length > 0 ? double.Parse(f[1], CultureInfo.InvariantCulture) : null, f[2].Contains('n'), f[2].Contains('i'), int.Parse(f[3], CultureInfo.InvariantCulture),
            Ids("explicit", f[4]), Ids("fractured", f[5]), Ids("desecrated", f[6])));

    internal IEnumerable<string> Wordings => wordings.Select(w => w.Key);

    private static string[] Ids(string kind, string packed) => [.. packed.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(i => $"{kind}.{i}")];

    /// <summary>The prefixes and suffixes, in the item's own order. Two that raise the same number are added up, as the trade site does.</summary>
    public IReadOnlyList<Modifier> Read(CopiedItem item)
    {
        var parts = new List<List<string>> { new() };
        foreach (var line in item.Text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0))
            if (line.StartsWith("---"))
                parts.Add([]);
            else
                parts[^1].Add(line);
        int level = parts.FindIndex(p => p.Any(l => l.StartsWith("Item Level: ")));
        if (level < 0)
            return [];
        var after = parts.Skip(level + 1).ToArray();
        var found = after.Any(p => p[0..Math.Min(1, p.Count)].Any(IsHead))
            ? after.SelectMany(Headed).ToList()
            // Without heads, the modifiers are the part with the most lines we know.
            : after.Select(p => Known(p, null, "")).Where(p => p.Any(m => m.Ids.Count > 0)).MaxBy(p => p.Count(m => m.Ids.Count > 0)) ?? [];
        return Sum(found);
    }

    private static bool IsHead(string line) => line.StartsWith('{') && line.EndsWith('}');

    private IEnumerable<Modifier> Headed(List<string> part)
    {
        for (int at = 0; at < part.Count;)
        {
            var head = part[at++];
            var lines = part.Skip(at).TakeWhile(l => !IsHead(l)).ToList();
            at += lines.Count;
            var words = head.Split('"', '—')[0];
            string? side = !IsHead(head) ? null : words.Contains("Prefix Modifier") ? "Prefix" : words.Contains("Suffix Modifier") ? "Suffix" : null;
            if (side is null)
                continue; // implicit, rune and the like
            foreach (var modifier in Known(lines, side, words.Contains("Fractured") ? "fractured" : words.Contains("Desecrated") ? "desecrated" : ""))
                yield return modifier;
        }
    }

    private List<Modifier> Known(List<string> lines, string? side, string kind)
    {
        var read = new List<(string Text, string Kind)>();
        bool reminder = false;
        foreach (var line in lines)
        {
            reminder |= line.StartsWith('(');
            if (reminder)
            {
                reminder = !line.EndsWith(')');
                continue;
            }
            var tag = Tag().Match(line);
            if (tag.Success && tag.Groups[1].Value is not ("fractured" or "desecrated" or "crafted"))
                continue;
            var text = tag.Success ? line[..tag.Index] : line;
            if (text.EndsWith(" — Unscalable Value"))
                text = text[..^" — Unscalable Value".Length];
            read.Add((Range().Replace(text, ""), tag.Success ? tag.Groups[1].Value : kind));
        }
        var all = new List<Modifier>();
        for (int start = 0; start < read.Count; start++)
        {
            Modifier? found = null;
            int end = start;
            // Some wordings go over several lines.
            for (; found is null && end < read.Count; end++)
                found = Find(string.Join('\n', read.Skip(start).Take(end - start + 1).Select(l => l.Text)), side, read[start].Kind);
            all.Add(found ?? new(read[start].Text, side, [], null, 1, false));
            if (found is not null)
                start = end - 1;
        }
        return all;
    }

    private Modifier? Find(string text, string? side, string kind)
    {
        var numbers = Number().Matches(text);
        if (numbers.Count > 6)
            return null;
        // Some numbers belong to the wording itself ("if you have 3 ..."): first take all as rolls, then fewer and fewer.
        foreach (int own in Enumerable.Range(0, 1 << numbers.Count).OrderBy(n => System.Numerics.BitOperations.PopCount((uint)n)))
        {
            int at = 0;
            var fits = wordings[Number().Replace(text, m => (own >> at++ & 1) == 1 ? m.Value : "#")].Select(w => (Wording: w, Ids: IdsFor(w, kind))).Where(w => w.Ids.Length > 0).ToArray();
            if (fits.Length == 0)
                continue;
            var wording = fits[0].Wording;
            var rolls = numbers.Where((_, i) => (own >> i & 1) == 0).Select(m => double.Parse(m.Value.Replace(",", ""), CultureInfo.InvariantCulture)).ToArray();
            // "Adds 5 to 82" is compared by its middle.
            double? value = rolls.Length switch { 0 => wording.Fixed, 2 or 4 => rolls.Average(), _ => rolls[0] };
            return new(text, side, [.. fits.SelectMany(f => f.Ids).Distinct()], rolls.Length > 0 && wording.Negative ? -value : value, wording.Better, wording.Inverted);
        }
        return null;
    }

    // A similar item can have it as an ordinary modifier too.
    private static string[] IdsFor(Wording w, string kind) => kind switch
    {
        "fractured" => [.. w.Explicit, .. w.Fractured],
        "desecrated" => [.. w.Explicit, .. w.Desecrated],
        _ => w.Explicit.Length > 0 ? w.Explicit : [.. w.Fractured, .. w.Desecrated],
    };

    private static List<Modifier> Sum(IEnumerable<Modifier> all)
    {
        var summed = new List<Modifier>();
        foreach (var next in all)
        {
            int same = next.Value is null || next.Ids.Count == 0 ? -1 : summed.FindIndex(m => m.Value is not null && m.Ids.SequenceEqual(next.Ids));
            if (same < 0)
            {
                summed.Add(next);
                continue;
            }
            var first = summed[same];
            double value = first.Value!.Value + next.Value!.Value;
            var text = Number().Count(first.Text) == 1 && Math.Sign(value) == Math.Sign(first.Value.Value)
                ? Number().Replace(first.Text, m => (m.Value[0] is '+' ? "+" : "") + Math.Round(Math.Abs(value), 2).ToString(CultureInfo.InvariantCulture))
                : first.Text + " and " + next.Text;
            summed[same] = first with { Text = text, Value = value, Side = first.Side == next.Side ? first.Side : null };
        }
        return summed;
    }

    [GeneratedRegex(@" \(([a-z ]+)\)$")] private static partial Regex Tag();
    // The long text gives the possible rolls right behind the number: 173(170-179)%.
    [GeneratedRegex(@"(?<=\S)\([^()]*\)")] private static partial Regex Range();
    [GeneratedRegex(@"(?<!\d)[+-]?\d+(?:,\d{3})*(?:\.\d+)?")] private static partial Regex Number();
}

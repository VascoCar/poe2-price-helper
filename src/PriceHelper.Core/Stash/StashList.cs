using System.Text.Json;
using PriceHelper.Core.Prices;

namespace PriceHelper.Core.Stash;

/// <summary>How many of one item the player had when it was last read.</summary>
public sealed record StashItem(string League, string Name, int Count, DateTimeOffset At);

/// <param name="Price">What one is worth; null without a price.</param>
public sealed record StashLine(StashItem Item, Price? Price)
{
    public decimal Divine => (Price?.Divine ?? 0) * Item.Count;

    public Trust Trust => Price?.Trust ?? Trust.Unchecked;
}

/// <summary>What the player has, put together from the lists read so far. Kept on this PC only.</summary>
public sealed class StashList
{
    private readonly string file;
    private readonly List<StashItem> items;

    public StashList(string file)
    {
        this.file = file;
        try
        {
            items = File.Exists(file) ? JsonSerializer.Deserialize<List<StashItem>>(File.ReadAllText(file)) ?? [] : [];
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            items = []; // damaged: start again
        }
    }

    /// <summary>
    /// Takes over what was read with certainty. The game shows how many there are in all, so a new number takes the place
    /// of the old one: reading the same part of the list twice counts nothing twice.
    /// </summary>
    public void Take(string league, IEnumerable<OwnedItem> read, DateTimeOffset now)
    {
        foreach (var one in read)
            if (one is { Name: { } name, Count: { } count })
            {
                items.RemoveAll(i => i.League == league && i.Name == name);
                items.Add(new(league, name, count, now));
            }
        Save();
    }

    public void Remove(string league, string name)
    {
        items.RemoveAll(i => i.League == league && i.Name == name);
        Save();
    }

    public void Clear(string league)
    {
        items.RemoveAll(i => i.League == league);
        Save();
    }

    /// <summary>
    /// What has a price first, then what has none, then money; the most valuable first in each.
    /// </summary>
    public IReadOnlyList<StashLine> Of(string league, PriceBook prices) =>
        [.. items.Where(i => i.League == league).Select(i => new StashLine(i, prices.Find(i.Name))).OrderBy(l => l.Trust switch { Trust.Confirmed or Trust.Estimate => 0, Trust.Unchecked => 1, _ => 2 }).ThenByDescending(l => l.Divine).ThenBy(l => l.Item.Name)];

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, JsonSerializer.Serialize(items));
    }
}

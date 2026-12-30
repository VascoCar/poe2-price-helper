using System.Globalization;
using System.Text.Json;
using PriceHelper.Core.Items;
using PriceHelper.Core.Prices;

namespace PriceHelper.Core.Farms;

/// <summary>One finished run. Money is counted in Divine Orbs, at the prices of that moment.</summary>
/// <param name="Unpriced">Loot without a price, so the real profit was higher.</param>
public sealed record FarmRun(string League, string Farm, DateTimeOffset Started, int Seconds, decimal Cost, decimal Loot, int Unpriced)
{
    public decimal Profit => Loot - Cost;
}

public sealed record FarmResult(int Runs, decimal PerRun, decimal PerHour);

/// <summary>The player's own finished runs. Kept on this PC only.</summary>
public sealed class FarmLog
{
    private readonly string file;
    private readonly List<FarmRun> runs;

    public FarmLog(string file)
    {
        this.file = file;
        try
        {
            runs = File.Exists(file) ? JsonSerializer.Deserialize<List<FarmRun>>(File.ReadAllText(file)) ?? [] : [];
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            runs = []; // damaged: start again
        }
    }

    /// <summary>The latest first.</summary>
    public IEnumerable<FarmRun> Runs(string league, string farm) => runs.AsEnumerable().Reverse().Where(r => r.League == league && r.Farm == farm);

    public FarmResult? Of(string league, string farm)
    {
        var all = Runs(league, farm).ToArray();
        decimal profit = all.Sum(r => r.Profit);
        return all.Length == 0 ? null : new(all.Length, profit / all.Length, profit * 3600 / Math.Max(1, all.Sum(r => r.Seconds)));
    }

    public void Add(FarmRun run)
    {
        runs.Add(run);
        Save();
    }

    public void Remove(FarmRun run)
    {
        runs.RemoveAt(runs.LastIndexOf(run));
        Save();
    }

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, JsonSerializer.Serialize(runs));
    }

    /// <summary>An amount as the player types it, with a point or a comma; null when it is not one.</summary>
    public static decimal? Amount(string text) =>
        decimal.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) ? amount : null;
}

/// <summary>One thing found in the run.</summary>
public sealed class Loot(CopiedItem item, decimal? each)
{
    public CopiedItem Item { get; } = item;

    public int Count { get; private set; } = item.Count;

    /// <summary>What one is worth in Divine Orbs; null until poe.ninja or the player says it.</summary>
    public decimal? Each { get; set; } = each;

    public void Change(int by) => Count = Math.Max(0, Count + by);
}

/// <summary>The run going on now. Whatever the player copies counts as loot.</summary>
public sealed class CurrentRun(string farm, decimal cost, DateTimeOffset started)
{
    private readonly List<Loot> loot = [];

    public string Farm => farm;

    public DateTimeOffset Started => started;

    /// <summary>The latest first.</summary>
    public IReadOnlyList<Loot> Loot => loot;

    public decimal Divine => loot.Sum(l => l.Count * (l.Each ?? 0));

    public int Unpriced => loot.Where(l => l.Each is null).Sum(l => l.Count);

    public void Add(CopiedItem item, PriceBook prices)
    {
        // Copying a thing twice must not count it twice. A stack that has grown takes the place of the smaller one.
        bool stack = item.Rarity == "Currency";
        if (loot.Find(l => stack ? l.Item.Rarity == "Currency" && l.Item.Name == item.Name : l.Item == item) is { } before)
        {
            if (!stack)
                return;
            loot.Remove(before);
        }
        loot.Insert(0, new(item, ItemCheck.Of(item, prices) is { Price: not null, Found: { } found } ? found.Divine : null));
    }

    public FarmRun Finish(string league, DateTimeOffset now) => new(league, farm, started, (int)(now - started).TotalSeconds, cost, Divine, Unpriced);
}

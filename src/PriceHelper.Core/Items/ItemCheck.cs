using System.Text.Json;
using PriceHelper.Core.Prices;

namespace PriceHelper.Core.Items;

/// <param name="Price">The price of the whole stack, or null when poe.ninja has none.</param>
/// <param name="Notes">Short lines under the price.</param>
/// <param name="Found">The price of one, with its week and trades.</param>
public sealed record ItemCheck(string Title, string? Price, IReadOnlyList<string> Notes, Prices.Price? Found = null, int Count = 1)
{
    public static ItemCheck Of(CopiedItem item, PriceBook prices)
    {
        if (item.Name is null)
        {
            var possible = prices.UniquesOn(item.Base!);
            return new(item.Title, null, possible.Count == 0 ? ["poe.ninja has no unique on this base"] : ["It can be:", .. possible.Take(5).Select(p => $"{p.Name}: {prices.Text(p.Price, 1)}")]);
        }
        bool unique = item.Rarity == "Unique", plain = item.Rarity is "Normal" or "Magic" or "Rare" && item.Class != "Tablet";
        // A rare can carry the name of something else by chance, so gear is never looked up by name.
        var found = unique ? prices.FindUnique(item.Name, item.Base, item.Corrupted)
            : item.Class == "Tablet" ? prices.FindTablet(item.Base ?? item.Name, item.Rarity)
            : plain ? null : prices.Find(item.Name);
        if (found is null)
            return new(item.Title, null, [plain ? $"{item.Rarity} gear has no average price, every piece is different" : "poe.ninja has no price for it in this league"]);
        var notes = new List<string>();
        if (item.Count > 1 && found.Trust != Trust.Unchecked)
            notes.Add($"{item.Count} x {prices.Text(found, 1)}");
        if (unique && item.Corrupted && !prices.HasCorrupted(item.Name, item.Base))
            notes.Add("Price of one that is not corrupted");
        if (unique)
            notes.Add("Rolls can change the price");
        notes.AddRange(Background(item.Name, found, prices));
        return new(item.Title, prices.Known(found, item.Count), notes, found, item.Count);
    }

    /// <summary>Where a price comes from, and what to know before trusting it.</summary>
    public static IEnumerable<string> Background(string name, Prices.Price price, PriceBook prices)
    {
        if (price.SoldAt is { } at)
            yield return $"Sell price you saw in the game at {at.LocalDateTime:HH:mm}" + (prices.Average(name) is { Thin: false } average ? $". poe.ninja's average: {prices.Text(average, 1)}" : "");
        if (price.BuyDivine is { } buy)
            yield return "Costs " + prices.Amount(buy) + " to buy in the game";
        if (price is { Usual: { } usual, SoldAt: null })
            yield return (price.Thin ? "Few trades" : "Today's price jumps") + $", so this is the middle of the week: {prices.Amount(usual.Low)} to {prices.Amount(usual.High)}, spikes left out";
        if (price.Trust != Trust.Unchecked)
            yield break;
        yield return price.OnSale is null ? "No sure price: too few trades, and they do not agree" : "No sure price: too few on sale";
        if (price.OnSale is null)
            yield return "For the real price, put it under \"I Have\" on the Currency Exchange and press the reward key";
    }

    /// <summary>The official trade site's own page for such an item, to open in the player's browser.</summary>
    public static Uri TradePage(CopiedItem? item, string league, PriceBook? prices)
    {
        // A magic item's base is hidden inside its name.
        var type = item?.Base ?? (item?.Name is { } name ? prices?.BaseIn(name) : null);
        if (type is null)
            return TradePage(league, null);
        var query = new Dictionary<string, object> { ["status"] = new { option = "available" }, ["type"] = type, ["stats"] = new[] { new { type = "and", filters = Array.Empty<object>() } } };
        if (item!.Rarity == "Unique" && item.Name is not null)
            query["name"] = item.Name;
        return TradePage(league, query);
    }

    /// <summary>The cheapest come first.</summary>
    internal static Uri TradePage(string league, Dictionary<string, object>? query) =>
        new("https://www.pathofexile.com/trade2/search/poe2/" + Uri.EscapeDataString(league)
            + (query is null ? "" : "?q=" + Uri.EscapeDataString(JsonSerializer.Serialize(new { query, sort = new { price = "asc" } }))));
}

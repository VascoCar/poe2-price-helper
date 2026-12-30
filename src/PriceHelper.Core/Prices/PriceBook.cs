using System.Globalization;
using System.Text.Json.Nodes;

namespace PriceHelper.Core.Prices;

/// <summary>How far a price can be trusted.</summary>
public enum Trust
{
    /// <summary>The player saw this sell price in the game within the hour.</summary>
    Confirmed,
    /// <summary>From many trades or offers, or from few trades that agree over the week; shown with "~".</summary>
    Estimate,
    /// <summary>Few trades or offers and no steady week. Such an average has been nine times too high, so it is never shown as a price.</summary>
    Unchecked,
    /// <summary>What prices are counted in.</summary>
    Money,
}

/// <param name="Thin">Few offers or trades, so the price can mislead.</param>
/// <param name="OnSale">Offers of a unique.</param>
/// <param name="Traded">Pieces of an exchange item traded lately.</param>
/// <param name="Week">Change in percent since a week ago, day by day; days without a price are left out.</param>
public sealed record Price(decimal Divine, bool Thin, int? OnSale = null, decimal? Traded = null, IReadOnlyList<decimal>? Week = null)
{
    /// <summary>When the player saw this sell price in the game; null for poe.ninja's average.</summary>
    public DateTimeOffset? SoldAt { get; init; }

    /// <summary>What one costs to buy, in divine, when the player looked it up in the game.</summary>
    public decimal? BuyDivine { get; init; }

    public bool IsMoney { get; init; }

    /// <summary>What the item usually cost this week, spikes left out, when the price was made from that; else null.</summary>
    public Usual? Usual { get; init; }

    public Trust Trust => IsMoney ? Trust.Money : SoldAt is not null ? Trust.Confirmed : Thin && Usual is null ? Trust.Unchecked : Trust.Estimate;

    /// <summary>Hardly anyone buys it now, so it is never marked as the best, however high the price. Chosen, not measured.</summary>
    public bool HardToSell => SoldAt is null && !IsMoney && Traded < 5;

    public decimal? Change => Week is { Count: > 1 } ? Week[^1] : null;
}

/// <summary>The lowest and highest day of a week, in divine, without the days that jumped away from the others.</summary>
public sealed record Usual(decimal Low, decimal High)
{
    // Measured on rarely traded Hardcore items (2026-12-30), telling the seventh day from the six before: 347 of 414 get a price, typically
    // 1.3 times off, and more than twice too high for 5 % of them.
    private const decimal Jump = 1.5m;
    private const int Agreeing = 4;

    public decimal Middle => (Low + High) / 2;

    public bool Holds(decimal price) => price >= Low / Jump && price <= High * Jump;

    /// <param name="today">The price of the last day.</param>
    /// <param name="week">Change in percent since the start of the week, day by day, today last.</param>
    /// <returns>null when too few days agree.</returns>
    public static Usual? Of(decimal today, IReadOnlyList<decimal> week)
    {
        if (week.Count < Agreeing || week[^1] <= -100)
            return null;
        decimal start = today / (1 + week[^1] / 100);
        var days = week.Select(change => start * (1 + change / 100)).Where(d => d > 0).Order().ToArray();
        if (days.Length < Agreeing)
            return null;
        decimal middle = days[(days.Length - 1) / 2];
        var near = days.Where(d => d >= middle / Jump && d <= middle * Jump).ToArray();
        return near.Length >= Agreeing ? new(near[0], near[^1]) : null;
    }
}

/// <summary>One line of the price list.</summary>
public sealed record Listed(string Name, string Category, Price Price);

/// <summary>Prices by English item name, from poe.ninja's PoE2 economy answers.</summary>
public sealed class PriceBook
{
    // Below this many offers of a unique a price is thin. Chosen, not measured.
    private const int FewListings = 5;

    // An exchange item is thin below this value traded, in divine. Measured on 521 Hardcore items (2026-12-29): the
    // average of an item typically moves 20 to 40 % from one day to the next below 10 div, 14 % from 10 to 50, 8 % above.
    private const decimal LittleTraded = 10, FewTraded = 10;

    private readonly Dictionary<string, Listed> prices = new(StringComparer.OrdinalIgnoreCase);

    private sealed record Unique(string Name, string Base, string? Variant, bool Corrupted, Price Price);

    private readonly List<Unique> uniques = [];
    private readonly List<string> exchangeNames = [];

    public int Count => prices.Count;
    public decimal ExaltedPerDivine { get; private set; }
    public decimal ChaosPerDivine { get; private set; }

    /// <summary>What one divine is worth, such as "1 div = 160 ex = 23 c".</summary>
    public string Rate => $"1 div = {Number(ExaltedPerDivine)} ex" + (ChaosPerDivine > 0 ? $" = {Number(ChaosPerDivine)} c" : "");

    public Price? Find(string name) => prices.GetValueOrDefault(name) is { } listed ? Seen(listed).Price : seen.GetValueOrDefault(name);

    /// <summary>poe.ninja's own figure, whatever the player saw in the game.</summary>
    public Price? Average(string name) => prices.GetValueOrDefault(name)?.Price;

    private readonly Dictionary<string, Price> seen = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What the player saw on the Currency Exchange goes before poe.ninja's average.</summary>
    public void Use(IEnumerable<Exchange.SeenPrice> looks)
    {
        seen.Clear();
        foreach (var item in looks.GroupBy(l => l.Item))
        {
            var average = Average(item.Key);
            decimal? InDivine(Exchange.SeenPrice? look) => look is not null && Average(look.Money) is { } money ? look.Amount * money.Divine : null;
            var (sold, bought) = (item.FirstOrDefault(l => l.Selling), item.FirstOrDefault(l => !l.Selling));
            var (sell, buy) = (InDivine(sold), InDivine(bought));
            if (sell is { } value)
                seen[item.Key] = new Price(value, false, null, average?.Traded, average?.Week) { SoldAt = sold!.At, BuyDivine = buy };
            else if (average is not null && buy is not null)
                seen[item.Key] = average with { BuyDivine = buy };
        }
    }

    private Listed Seen(Listed listed) => seen.TryGetValue(listed.Name, out var price) ? listed with { Price = price } : listed;

    /// <summary>Everything poe.ninja lists, dearest first; what has too few trades for a price comes last.</summary>
    public IEnumerable<Listed> All => prices.Values.Select(Seen).OrderBy(p => p.Price.Trust == Trust.Unchecked).ThenByDescending(p => p.Price.Divine);

    /// <summary>Everything traded on the Currency Exchange, by name.</summary>
    public IEnumerable<string> ExchangeNames => exchangeNames;

    /// <summary>The same unique on the same base, corrupted or not; else the usual one of that name.</summary>
    public Price? FindUnique(string name, string? type, bool corrupted) =>
        (uniques.Find(u => Same(u, name, type) && u.Corrupted == corrupted) ?? uniques.Find(u => Same(u, name, type)))?.Price ?? Find(name);

    public bool HasCorrupted(string name, string? type) => uniques.Exists(u => Same(u, name, type) && u.Corrupted);

    public Price? FindTablet(string type, string rarity) => uniques.Find(u => u.Name == type && u.Variant == rarity)?.Price;

    /// <summary>Uniques an unidentified one on this base can turn out to be, dearest first.</summary>
    public IReadOnlyList<(string Name, Price Price)> UniquesOn(string type) =>
        uniques.Where(u => u.Base == type && u.Name != type && !u.Corrupted).Select(u => (u.Name, u.Price)).DistinctBy(u => u.Name).OrderByDescending(u => u.Price.Divine).ToArray();

    /// <summary>The base type inside a magic item's name, as far as poe.ninja's uniques tell the bases.</summary>
    public string? BaseIn(string name) =>
        uniques.Select(u => u.Base).Where(b => $" {name} ".Contains($" {b} ")).MaxBy(b => b.Length);

    /// <summary>Items whose name holds every word typed; names that begin with the text come first, then the dearest.</summary>
    public IReadOnlyList<Listed> Search(string text, int most)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return words.Length == 0 ? [] : prices
            .Where(p => words.All(w => p.Key.Contains(w, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(p => p.Key.StartsWith(text.Trim(), StringComparison.OrdinalIgnoreCase))
            .ThenBy(p => Seen(p.Value).Price.Trust == Trust.Unchecked)
            .ThenByDescending(p => Seen(p.Value).Price.Divine)
            .Take(most).Select(p => Seen(p.Value)).ToArray();
    }

    private static bool Same(Unique unique, string name, string? type) => unique.Name == name && (type is null || unique.Base == type);

    /// <summary>The first exchange answer added sets the exalted rate, so add "Currency" first.</summary>
    public void AddExchange(string json, string category = "")
    {
        if (Lines(json) is not { } answer)
            return;
        var names = answer.Root["items"]!.AsArray().ToDictionary(i => i!["id"]!.GetValue<string>(), i => i!["name"]!.GetValue<string>());
        foreach (var line in answer.Lines)
        {
            var id = line!["id"]!.GetValue<string>();
            if (names.TryGetValue(id, out var name) && line["primaryValue"] is { } value)
            {
                exchangeNames.Add(name);
                decimal each = value.GetValue<decimal>();
                decimal? worth = line["volumePrimaryValue"]?.GetValue<decimal>();
                decimal? traded = each > 0 ? worth / each : null;
                decimal today = id == "divine" ? 1 : each * answer.ToDivine;
                bool thin = traded < FewTraded || worth * answer.ToDivine < LittleTraded, money = Exchange.SeenPrices.Monies.Contains(name);
                // Many trades make today's average good. With few, or on a day that jumps, the week's usual price counts.
                var usual = !money && Week(line) is { } week && EndsToday(line) ? Usual.Of(today, week) : null;
                if (!thin && usual?.Holds(today) == true)
                    usual = null;
                prices.TryAdd(name, new(name, category, new(usual?.Middle ?? today, thin, null, traded, Week(line)) { IsMoney = money, Usual = usual }));
            }
        }
    }

    /// <summary>Uniques: the plain, uncorrupted version with the most offers counts.</summary>
    public void AddUniques(string json, string category = "")
    {
        if (Lines(json) is not { } answer)
            return;
        foreach (var line in answer.Lines)
            if (line!["primaryValue"] is { } value && line["baseType"]?.GetValue<string>() is { } type)
                uniques.Add(new(line["name"]!.GetValue<string>(), type, line["variant"]?.GetValue<string>(), line["corrupted"]?.GetValue<bool>() == true,
                    Priced(line, value)));
        var plain = answer.Lines
            .Select(l => l!)
            .Where(l => l["corrupted"]?.GetValue<bool>() != true && l["primaryValue"] is not null && l["baseType"]?.GetValue<string>() is { } b && !b.StartsWith("Runemastered ") && !b.StartsWith("Runeforged "))
            .GroupBy(l => l["name"]!.GetValue<string>());
        foreach (var variants in plain)
        {
            var best = variants.MaxBy(Listings)!;
            prices.TryAdd(variants.Key, new(variants.Key, category, Priced(best, best["primaryValue"]!)));
        }

        Price Priced(JsonNode line, JsonNode value) => new(value.GetValue<decimal>() * answer.ToDivine, Listings(line) < FewListings, Listings(line), null, Week(line));

        static int Listings(JsonNode line) => line["listingCount"]?.GetValue<int>() ?? 0;
    }

    /// <summary>The value of a stack by name, "?" when nothing is known of it.</summary>
    public string Label(string name, int count) => Find(name) is { } price ? Text(price, count) : "?";

    /// <summary>The value of a stack, with "~" when it is an estimate. Too few trades: says so and gives no number.</summary>
    public string Text(Price price, int count) =>
        price.Trust == Trust.Unchecked ? price.OnSale is null ? "few trades" : "few on sale"
        : (price.Trust == Trust.Estimate ? "~" : "") + Amount(price.Divine * count);

    /// <summary>The same, or null when there is no price to trust.</summary>
    public string? Known(Price price, int count) => price.Trust == Trust.Unchecked ? null : Text(price, count);

    /// <summary>An amount: divine from 1 divine on, exalted below.</summary>
    public string Amount(decimal divine) => divine >= 1 ? Number(divine) + " div" : Few(divine * ExaltedPerDivine) + " ex";

    /// <summary>The same value in Chaos Orbs, shown smaller beside every price; null without a rate or a price to trust.</summary>
    public string? ChaosText(Price price, int count) => ChaosPerDivine > 0 && price.Trust != Trust.Unchecked ? Few(price.Divine * count * ChaosPerDivine) + " c" : null;

    public string? ChaosLabel(string name, int count) => Find(name) is { } price ? ChaosText(price, count) : null;

    private static string Few(decimal value) => value > 0 && value < .01m ? "<0.01" : Number(value);

    /// <summary>What stands beside the price on the card: chaos, and exalted too when the price is in divine.</summary>
    public string? OtherText(Price price, int count)
    {
        if (price.Trust == Trust.Unchecked)
            return null;
        decimal total = price.Divine * count;
        var exalted = total >= 1 ? Few(total * ExaltedPerDivine) + " ex" : null;
        var both = string.Join(" · ", new[] { exalted, ChaosText(price, count) }.OfType<string>());
        return both.Length > 0 ? both : null;
    }

    // Spelled "sparkline" for exchange items and "sparkLine" for uniques.
    private static decimal[]? Week(JsonNode line) =>
        (line["sparkline"] ?? line["sparkLine"])?["data"] is JsonArray days ? days.OfType<JsonNode>().Select(d => d.GetValue<decimal>()).ToArray() : null;

    private static bool EndsToday(JsonNode line) => line["sparkline"]?["data"] is JsonArray { Count: > 0 } days && days[^1] is not null;

    private static string Number(decimal value) => value.ToString(value >= 100 ? "0" : value >= 1 ? "0.#" : value >= .1m ? "0.##" : "0.###", CultureInfo.InvariantCulture);

    // null: poe.ninja has nothing for this category, which is an answer and not an error.
    private (JsonNode Root, JsonArray Lines, decimal ToDivine)? Lines(string json)
    {
        var root = JsonNode.Parse(json)!;
        if (root["lines"] is not JsonArray { Count: > 0 } lines)
            return null;
        // Values are in the primary currency; rates[x] is how much x one primary unit buys.
        decimal Rate(string id) => id == root["core"]!["primary"]!.GetValue<string>() ? 1 : root["core"]!["rates"]?[id]?.GetValue<decimal>() ?? 0;
        decimal divine = Rate("divine"), exalted = Rate("exalted");
        if (divine <= 0 || exalted <= 0)
            throw new InvalidDataException("poe.ninja gave prices without an exchange rate.");
        if (ExaltedPerDivine == 0)
            (ExaltedPerDivine, ChaosPerDivine) = (exalted / divine, Rate("chaos") / divine);
        return (root, lines, divine);
    }
}

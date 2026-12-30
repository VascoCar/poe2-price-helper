using System.Text.Json;
using PriceHelper.Core.Prices;

namespace PriceHelper.Core.Exchange;

/// <param name="Amount">What one piece brings (or costs), counted in Money.</param>
public sealed record SeenPrice(string League, string Item, bool Selling, decimal Amount, string Money, DateTimeOffset At);

/// <summary>The real prices the player looked up on the Currency Exchange. Kept on this PC only.</summary>
public sealed class SeenPrices
{
    /// <summary>Prices of rarely traded items double within hours, so an older one is no longer called checked.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);

    // What prices are counted in. What these cost in each other moves little and poe.ninja knows it well.
    public static readonly string[] Monies = ["Exalted Orb", "Chaos Orb", "Divine Orb"];

    // A reading further off than this from poe.ninja is taken for a misreading. Below 10, because a
    // decimal point that was not seen makes a price ten times too high or too low.
    private const decimal Believable = 8;

    private readonly string file;
    private readonly List<SeenPrice> prices;

    public SeenPrices(string file)
    {
        this.file = file;
        try
        {
            prices = File.Exists(file) ? JsonSerializer.Deserialize<List<SeenPrice>>(File.ReadAllText(file)) ?? [] : [];
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            prices = []; // damaged: start again
        }
    }

    public IEnumerable<SeenPrice> Of(string league, DateTimeOffset now) => prices.Where(p => p.League == league && now - p.At < Lifetime);

    public void Add(SeenPrice price)
    {
        prices.RemoveAll(p => p.League == price.League && p.Item == price.Item && p.Selling == price.Selling || price.At - p.At >= Lifetime);
        prices.Add(price);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, JsonSerializer.Serialize(prices));
    }

    /// <summary>The price an offer shows, or null unless exactly one side is money and the numbers can be right.</summary>
    public static SeenPrice? From(ExchangeOffer offer, PriceBook book, string league, DateTimeOffset now)
    {
        // The item given away is sold; the item asked for is bought.
        bool selling = Monies.Contains(offer.WantItem);
        if (selling == Monies.Contains(offer.HaveItem))
            return null;
        var (item, money) = selling ? (offer.HaveItem, offer.WantItem) : (offer.WantItem, offer.HaveItem);
        if (book.Average(money) is not { Divine: > 0 } worth)
            return null;
        var amounts = from w in RatioText.Meanings(offer.Want) from h in RatioText.Meanings(offer.Have) where w > 0 && h > 0 select selling ? w / h : h / w;
        var average = book.Average(item);
        var usual = average?.Divine;
        var meant = amounts.Distinct().ToArray();
        var possible = meant.Where(a => usual is not > 0 || a * worth.Divine < usual * Believable && a * worth.Divine > usual / Believable).ToArray();
        // An average of a few trades can itself be far off, so it cannot overrule a ratio that was read twice.
        if (possible.Length == 0 && meant.Length == 1 && average is { Thin: true } && offer.Twice)
            possible = meant;
        return possible.Length == 1 ? new(league, item, selling, possible[0], money, now) : null;
    }
}

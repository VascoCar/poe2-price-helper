using OpenCvSharp;
using PriceHelper.Core.Exchange;
using PriceHelper.Core.Expedition;
using PriceHelper.Core.Prices;
using PriceHelper.Core.Ritual;
using PriceHelper.Core.Stash;

namespace PriceHelper.Core;

/// <summary>One price to draw; X and Y are the label's centre, in pixels of the picture.</summary>
/// <param name="Text">The value of the whole stack, or "?" when the reward or its price is not certain.</param>
/// <param name="Best">The most valuable reward in the window.</param>
/// <param name="Chaos">The same value in Chaos Orbs, drawn smaller; null when there is none.</param>
public sealed record ScreenLabel(int X, int Y, string Text, bool Best, string? Chaos = null);

/// <summary>Turns one picture of the game into price labels, whichever of the two windows is open.</summary>
public sealed class ScreenReader(string dataDirectory) : IDisposable
{
    private const double ReferenceHeight = 1440;

    // Beyond this shape the game leaves black bars at the sides (measured by poe2pricer).
    private const double WidestAspect = 2.4;

    // Where the Expedition list stands on a screen 1440 px high, with mouse and with controller,
    // a little larger than the list itself (positions measured by poe2pricer).
    private static readonly Rect[] ListAreas = [new(50, 170, 715, 755), new(50, 325, 715, 785)];
    private const int LabelRightOfList = 65;

    private readonly RitualReader ritual = new(dataDirectory);
    private readonly ExpeditionReader expedition = new(dataDirectory);
    private readonly ExchangeReader exchange = new(dataDirectory, Catalog.Names(dataDirectory));
    private readonly OwnedReader owned = new(dataDirectory, Catalog.Names(dataDirectory).ToArray());

    /// <summary>What the player has, as far as the Currency Exchange's list shows it; empty when that list is not open.</summary>
    public IReadOnlyList<OwnedItem> ReadOwned(Mat screen, PriceBook prices) => owned.Read(screen, prices.ExchangeNames);

    /// <summary>A price is confirmed only by the game itself.</summary>
    public static Trust TrustIn(string name, Price? price) =>
        SeenPrices.Monies.Contains(name) ? Trust.Money : price is null || price.Thin ? Trust.Unchecked : price.SoldAt is not null ? Trust.Confirmed : Trust.Estimate;

    /// <summary>
    /// The value of each stack in the list, at the right end of its box. Estimates begin with "~"; a stack whose price
    /// must be looked up in the game first gets a "?".
    /// </summary>
    public static IReadOnlyList<ScreenLabel> Labels(IReadOnlyList<OwnedItem> items, PriceBook prices)
    {
        var values = items.Select(item => item is { Name: { } name, Count: { } count } && prices.Find(name) is { } price ? (Trust: TrustIn(name, price), Price: price, Count: count) : (Trust: Trust.Unchecked, Price: new Price(0, true), Count: 0)).ToArray();
        decimal best = values.Where(v => v.Trust == Trust.Confirmed).Select(v => v.Price.Divine * v.Count).DefaultIfEmpty(0).Max();
        return items.Zip(values, (item, value) =>
        {
            var (x, y) = (item.Place.Right - (int)(item.Place.Height * .7), item.Place.Y + item.Place.Height / 2);
            if (value.Trust == Trust.Unchecked)
                return new ScreenLabel(x, y, "?", false);
            var text = prices.Text(value.Price with { Thin = value.Trust == Trust.Estimate }, value.Count);
            return new ScreenLabel(x, y, text, value.Trust == Trust.Confirmed && value.Price.Divine * value.Count == best, prices.ChaosText(value.Price, value.Count));
        }).ToArray();
    }

    /// <summary>The offer on the Currency Exchange; asked when no reward window was found.</summary>
    public ExchangeOffer? ReadExchange(Mat screen, PriceBook? prices = null) => exchange.Read(screen, prices?.ExchangeNames ?? []);

    /// <summary>One read of a made-up picture, so that the first real one does not wait for .NET to get ready.</summary>
    public void WarmUp()
    {
        using var noise = new Mat(1080, 1920, MatType.CV_8UC3);
        Cv2.Randu(noise, Scalar.All(0), Scalar.All(255));
        var prices = new PriceBook();
        Read(noise, prices);
        ReadExchange(noise);
        // Noise falls into countless pieces, which takes long; one box is enough here.
        using var box = new Mat(1080, 1920, MatType.CV_8UC3, new Scalar(90, 90, 90));
        Cv2.Rectangle(box, new Rect(400, 300, 215, 39), new Scalar(40, 40, 40), -1);
        ReadOwned(box, prices);
        Ritual(noise, new RitualGrid(500, 200, 52), prices);
    }

    public IReadOnlyList<ScreenLabel> Read(Mat screen, PriceBook prices)
    {
        var found = ritual.Locate(screen) is { } grid ? Ritual(screen, grid, prices) : Expedition(screen, prices);
        decimal best = found.Select(f => f.Value).DefaultIfEmpty(0).Max();
        return found.Select(f => new ScreenLabel(f.X, f.Y, f.Text, f.Value > 0 && f.Value == best, f.Chaos)).ToArray();
    }

    private List<(int X, int Y, string Text, string? Chaos, decimal Value)> Ritual(Mat screen, RitualGrid grid, PriceBook prices) =>
        ritual.Read(screen, grid)
            .Select(r => (
                (int)(grid.X + (r.Column + r.Columns / 2.0) * grid.Cell),
                (int)(grid.Y + (r.Row + r.Rows - .2) * grid.Cell),
                r.Unsure ? "?" : prices.Label(r.Name, 1),
                r.Unsure ? null : prices.ChaosLabel(r.Name, 1),
                r.Unsure ? 0 : prices.Find(r.Name)?.Divine ?? 0))
            .ToList();

    private List<(int X, int Y, string Text, string? Chaos, decimal Value)> Expedition(Mat screen, PriceBook prices)
    {
        double scale = screen.Rows / ReferenceHeight;
        double bar = Math.Max(0, (screen.Cols - screen.Rows * WidestAspect) / 2);
        IReadOnlyList<RewardLine> rows = [];
        var area = new Rect();
        foreach (var list in ListAreas)
        {
            var at = new Rect((int)(bar + list.X * scale), (int)(list.Y * scale), (int)(list.Width * scale), (int)(list.Height * scale)).Intersect(new Rect(0, 0, screen.Cols, screen.Rows));
            if (at.Width <= 0 || at.Height <= 0)
                continue;
            using var part = new Mat(screen, at);
            var read = expedition.Read(part);
            if (read.Count(r => r.Name is not null) > rows.Count(r => r.Name is not null))
                (rows, area) = (read, at);
        }
        int x = area.Right + (int)(LabelRightOfList * scale / 2);
        return rows
            .Select(r => (
                x,
                area.Y + (r.Top + r.Bottom) / 2,
                r.Name is null ? "?" : prices.Label(r.Name, r.Quantity),
                r.Name is null ? null : prices.ChaosLabel(r.Name, r.Quantity),
                r.Name is null ? 0 : (prices.Find(r.Name)?.Divine ?? 0) * r.Quantity))
            .ToList();
    }

    public void Dispose()
    {
        ritual.Dispose();
        exchange.Dispose();
        owned.Dispose();
    }
}

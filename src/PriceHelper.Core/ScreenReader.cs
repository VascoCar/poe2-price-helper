using OpenCvSharp;
using PriceHelper.Core.Exchange;
using PriceHelper.Core.Expedition;
using PriceHelper.Core.Prices;
using PriceHelper.Core.Ritual;
using PriceHelper.Core.Stash;

namespace PriceHelper.Core;

/// <summary>One price to draw; X and Y are the label's centre, in pixels of the picture.</summary>
/// <param name="Text">The value of the whole stack, "?" when the reward is not certain, or words when it has no price to trust.</param>
/// <param name="Best">The most valuable reward in the window.</param>
/// <param name="Priced">The text is a price.</param>
/// <param name="Chaos">The same value in Chaos Orbs, drawn smaller; null when there is none.</param>
public sealed record ScreenLabel(int X, int Y, string Text, bool Best, string? Chaos = null, bool Priced = true);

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

    /// <summary>The value of each stack in the list, at the right end of its box.</summary>
    public static IReadOnlyList<ScreenLabel> Labels(IReadOnlyList<OwnedItem> items, PriceBook prices) =>
        Labels(items.Select(i => (i.Place.Right - (int)(i.Place.Height * .7), i.Place.Y + i.Place.Height / 2, i.Count is null ? null : i.Name, i.Count ?? 0)), prices);

    // The best is the dearest that has a price: what few trade cannot win on an average that may be far too high.
    private static IReadOnlyList<ScreenLabel> Labels(IEnumerable<(int X, int Y, string? Name, int Count)> found, PriceBook prices)
    {
        var all = found.Select(f => (f.X, f.Y, f.Name, f.Count, Price: f.Name is null ? null : prices.Find(f.Name))).ToArray();
        decimal Value(Price? price, int count) => price is null || price.Trust == Trust.Unchecked || price.HardToSell ? 0 : price.Divine * count;
        decimal best = all.Select(f => Value(f.Price, f.Count)).DefaultIfEmpty(0).Max();
        return all.Select(f => new ScreenLabel(f.X, f.Y, f.Name is null ? "?" : f.Price is null ? "no trades" : prices.Text(f.Price, f.Count), best > 0 && Value(f.Price, f.Count) == best,
            f.Price is null ? null : prices.ChaosText(f.Price, f.Count), f.Price is not null && f.Price.Trust != Trust.Unchecked)).ToArray();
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
        _ = Ritual(noise, new RitualGrid(500, 200, 52)).Count();
    }

    public IReadOnlyList<ScreenLabel> Read(Mat screen, PriceBook prices) =>
        Labels(ritual.Locate(screen) is { } grid ? Ritual(screen, grid) : Expedition(screen), prices);

    private IEnumerable<(int X, int Y, string? Name, int Count)> Ritual(Mat screen, RitualGrid grid) =>
        ritual.Read(screen, grid).Select(r => (
            (int)(grid.X + (r.Column + r.Columns / 2.0) * grid.Cell),
            (int)(grid.Y + (r.Row + r.Rows - .2) * grid.Cell),
            r.Unsure ? null : r.Name, 1));

    private IEnumerable<(int X, int Y, string? Name, int Count)> Expedition(Mat screen)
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
        return rows.Select(r => (x, area.Y + (r.Top + r.Bottom) / 2, r.Name, r.Quantity));
    }

    public void Dispose()
    {
        ritual.Dispose();
        exchange.Dispose();
        owned.Dispose();
    }
}

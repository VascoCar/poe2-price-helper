// Checks reading and prices on saved pictures, without the game:
//   dotnet run --project src/PriceHelper.Cli -- <league or "-"> <data folder> <cache folder> <picture>...
using OpenCvSharp;
using PriceHelper.Core.Expedition;
using PriceHelper.Core.Prices;
using PriceHelper.Core.Ritual;

// After a change to the item catalogue: dotnet run --project src/PriceHelper.Cli -- pack <data folder>
if (args is ["pack", var data])
{
    RitualReader.Pack(data);
    return 0;
}
if (args.Length < 4)
{
    Console.Error.WriteLine("Usage: PriceHelper.Cli <league or \"-\"> <data folder> <cache folder> <picture>...");
    return 2;
}
using var source = new NinjaSource(args[2]);
var league = NinjaSource.PickLeague(await source.LeaguesAsync(default), args[0]);
var (book, checkedAt, _) = await source.LoadAsync(league, null, default);
Console.WriteLine($"{league}: {book.Count} prices, checked {checkedAt:yyyy-MM-dd HH:mm} UTC, 1 div = {book.ExaltedPerDivine:0.#} ex");

using var screens = new PriceHelper.Core.ScreenReader(args[1]);
using var ritual = new RitualReader(args[1]);
var expedition = new ExpeditionReader(args[1]);
foreach (var file in args[3..])
{
    using var picture = Cv2.ImRead(file);
    if (picture.Empty())
    {
        Console.Error.WriteLine($"{file}: not a picture");
        return 1;
    }
    Console.WriteLine($"\n{file}");
    if (screens.ReadExchange(picture, book) is { } offer)
    {
        Console.WriteLine($"  {offer} {PriceHelper.Core.Exchange.SeenPrices.From(offer, book, league, DateTimeOffset.Now)}");
        continue;
    }
    var owned = screens.ReadOwned(picture, book);
    foreach (var item in owned)
        Console.WriteLine($"  {(item is { Name: { } name, Count: { } count } ? book.Label(name, count) : "?"),10}  {item.Count?.ToString() ?? "?"}x {item.Name ?? "?"}");
    if (owned.Count > 0)
        continue;
    if (ritual.Locate(picture) is { } grid)
        foreach (var r in ritual.Read(picture, grid))
            Console.WriteLine($"  {(r.Unsure ? "?" : book.Label(r.Name, 1)),10}  {(r.Unsure ? "unsure" : r.Name)}");
    else
        foreach (var r in expedition.Read(picture))
            Console.WriteLine($"  {(r.Name is null ? "?" : book.Label(r.Name, r.Quantity)),10}  {r.Quantity}x {r.ReadName}");
}
return 0;
